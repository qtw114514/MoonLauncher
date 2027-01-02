using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;
using MoonLauncher.Plugins.Manifests;
using MoonLauncher.Plugins.Transport;

namespace MoonLauncher.Plugins.L1
{
    internal sealed class L1PluginProcess : IDisposable
    {
        private readonly L1PluginManifest _manifest;
        private readonly string _assemblyPath;
        private readonly PluginHostOptions _options;
        private readonly object _gate = new object();
        private readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim _startLock = new SemaphoreSlim(1, 1);
        private readonly Dictionary<long, TaskCompletionSource<JNode>> _pending = new Dictionary<long, TaskCompletionSource<JNode>>();
        private readonly StringBuilder _standardError = new StringBuilder();
        private Process _process;
        private Stream _inputStream;
        private Stream _outputStream;
        private AppContainerProcess _container;
        private Exception _failure;
        private long _nextId;
        private bool _started;
        private bool _loaded;
        private bool _disposed;

        public L1PluginProcess(L1PluginManifest manifest, string assemblyPath, PluginHostOptions options,
            Func<string, string, CancellationToken, Task<string>> hostRequestHandler = null)
        {
            _manifest = manifest ?? throw new ArgumentNullException("manifest");
            _assemblyPath = Path.GetFullPath(assemblyPath ?? throw new ArgumentNullException("assemblyPath"));
            _options = options ?? throw new ArgumentNullException("options");
            HostRequestHandler = hostRequestHandler;
            if (_options.MaximumFrameBytes <= 0 || _options.MaximumFrameBytes > LengthPrefixedFrame.DefaultMaximumBytes)
            {
                throw new ArgumentOutOfRangeException("options", "maximum frame size must be between 1 and 1048576 bytes");
            }
        }

        public Func<string, string, CancellationToken, Task<string>> HostRequestHandler { get; set; }

        public string PluginId
        {
            get { return _manifest.Id; }
        }

        public bool IsRunning
        {
            get
            {
                lock (_gate)
                {
                    return _process != null && !_process.HasExited && _failure == null;
                }
            }
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            await _startLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_loaded)
                {
                    return;
                }

                if (_started)
                {
                    throw Failure();
                }

                ValidateOptions();
                StartProcess();
                _started = true;
                Task readTask = ReadResponsesAsync();
                var ignored = readTask.ContinueWith(task => { var error = task.Exception; },
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);

                var handshake = JNode.CreateObject();
                handshake["protocol"] = JNode.CreateNumber(_options.ProtocolVersion);
                handshake["launcherVersion"] = JNode.CreateString(_options.LauncherVersion);
                JNode handshakeResult;
                try
                {
                    handshakeResult = await SendRequestAsync("host.handshake", handshake, _options.HandshakeTimeout, cancellationToken).ConfigureAwait(false);
                    ValidateHandshake(handshakeResult);

                    var load = JNode.CreateObject();
                    load["assembly"] = JNode.CreateString(_assemblyPath);
                    load["pluginId"] = JNode.CreateString(_manifest.Id);
                    load["protocol"] = JNode.CreateNumber(_manifest.Protocol);
                    var domains = JNode.CreateArray();
                    foreach (WidgetPermission permission in _manifest.Permissions)
                    {
                        if (permission.Type == "network")
                        {
                            domains.Add(JNode.CreateString(permission.Domain));
                        }
                    }

                    load["domains"] = domains;
                    if (!string.IsNullOrEmpty(_manifest.Sha256))
                    {
                        load["sha256"] = JNode.CreateString(_manifest.Sha256);
                    }

                    await SendRequestAsync("plugin.load", load, _options.LoadTimeout, cancellationToken).ConfigureAwait(false);
                    _loaded = true;
                }
                catch (PluginRemoteException ex)
                {
                    Stop();
                    if (ex.Code == -32001)
                    {
                        throw new PluginProtocolException("plugin host protocol is incompatible; upgrade MoonLauncher and PluginHost", ex);
                    }

                    throw;
                }
                catch
                {
                    Stop();
                    throw;
                }
            }
            finally
            {
                _startLock.Release();
            }
        }

        public async Task<string> InvokeAsync(string method, string argumentsJson, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(method))
            {
                throw new ArgumentNullException("method");
            }

            try
            {
                JNode.Parse(argumentsJson ?? "null");
            }
            catch (Exception ex)
            {
                throw new ArgumentException("argumentsJson must contain one JSON value", "argumentsJson", ex);
            }

            if (!_loaded)
            {
                throw new InvalidOperationException("plugin process has not completed loading");
            }

            var parameters = JNode.CreateObject();
            parameters["method"] = JNode.CreateString(method);
            parameters["argumentsJson"] = JNode.CreateString(argumentsJson ?? "null");
            JNode result = await SendRequestAsync("plugin.invoke", parameters, _options.InvokeTimeout, cancellationToken).ConfigureAwait(false);
            return result.Serialize();
        }

        private static readonly TimeSpan GracefulShutdownTimeout = TimeSpan.FromSeconds(2);
        private const int GracefulExitWaitMilliseconds = 2500;

        public void Stop()
        {
            Process process;
            bool shouldSendShutdown;
            lock (_gate)
            {
                process = _process;
                shouldSendShutdown = _loaded && _failure == null && process != null;
            }

            if (shouldSendShutdown)
            {
                TryGracefulShutdown(process);
            }

            if (_container != null)
            {
                if (ReadExitCodeSafe() == null)
                {
                    WindowsAppContainerLauncher.Terminate(_container);
                }

                WindowsAppContainerLauncher.ReadExitCode(_container);
            }
            else if (process != null)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }

                    process.WaitForExit(5000);
                }
                catch
                {
                }
            }

            Fail(new PluginProcessCrashedException("plugin process was stopped", ExitCode(process)));
        }

        private void TryGracefulShutdown(Process process)
        {
            try
            {
                if (process.HasExited)
                {
                    return;
                }

                Task shutdownTask = SendRequestAsync("plugin.shutdown", JNode.CreateObject(), GracefulShutdownTimeout, CancellationToken.None);
                shutdownTask.Wait(GracefulExitWaitMilliseconds);
                process.WaitForExit(GracefulExitWaitMilliseconds);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Stop();
            Process process;
            lock (_gate)
            {
                process = _process;
            }

            if (_container != null)
            {
                _container.Dispose();
            }
            else if (process != null)
            {
                process.Dispose();
            }

            _writeLock.Dispose();
            _startLock.Dispose();
        }

        private void StartProcess()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && !_options.UseSelfHost)
            {
                string privateDirectory = Path.Combine(Path.GetDirectoryName(_assemblyPath), "data");
                _container = WindowsAppContainerLauncher.Start(_manifest.Id, _manifest.Version, _options.HostPath, _assemblyPath, privateDirectory, false);
                _process = _container.Process;
                _inputStream = _container.StandardInput;
                _outputStream = _container.StandardOutput;
                Task ignored = PumpStandardErrorAsync(_container.StandardError);
                return;
            }

            bool isDll = string.Equals(Path.GetExtension(_options.HostPath), ".dll", StringComparison.OrdinalIgnoreCase);
            string arguments = _options.UseSelfHost
                ? (isDll
                    ? Quote(_options.HostPath) + " --plugin-host --protocol " + _options.ProtocolVersion
                    : "--plugin-host --protocol " + _options.ProtocolVersion)
                : (isDll
                    ? Quote(_options.HostPath) + " --protocol " + _options.ProtocolVersion
                    : "--protocol " + _options.ProtocolVersion);
            var startInfo = new ProcessStartInfo
            {
                FileName = isDll ? _options.DotnetPath : _options.HostPath,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
            };
            var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            process.ErrorDataReceived += OnErrorData;
            lock (_gate)
            {
                _process = process;
            }

            try
            {
                if (!process.Start())
                {
                    throw new PluginException("plugin host could not be started");
                }

                process.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                throw new PluginException("plugin host could not be started: " + ex.Message, ex);
            }
        }

        private async Task<JNode> SendRequestAsync(string method, JNode parameters, TimeSpan timeout, CancellationToken cancellationToken)
        {
            long id = Interlocked.Increment(ref _nextId);
            var completion = new TaskCompletionSource<JNode>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate)
            {
                if (_failure != null)
                {
                    throw Failure();
                }

                _pending.Add(id, completion);
            }

            try
            {
                await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    Process process;
                    lock (_gate)
                    {
                        process = _process;
                    }

                    await LengthPrefixedFrame.WriteAsync(_inputStream ?? process.StandardInput.BaseStream,
                        PluginProtocol.Request(id, method, parameters), _options.MaximumFrameBytes, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    _writeLock.Release();
                }
            }
            catch
            {
                lock (_gate)
                {
                    _pending.Remove(id);
                }

                throw;
            }

            Task timeoutTask = Task.Delay(timeout);
            Task cancellationTask = Task.Delay(Timeout.Infinite, cancellationToken);
            Task completed = await Task.WhenAny(completion.Task, timeoutTask, cancellationTask).ConfigureAwait(false);
            if (completed == completion.Task)
            {
                return await completion.Task.ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                Fail(new OperationCanceledException(cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
            }

            var timeoutError = new PluginTimeoutException("plugin request timed out: " + method);
            Fail(timeoutError);
            throw timeoutError;
        }

        private async Task ReadResponsesAsync()
        {
            Exception failure = null;
            try
            {
                while (true)
                {
                    byte[] frame = await LengthPrefixedFrame.ReadAsync(_outputStream ?? _process.StandardOutput.BaseStream,
                        _options.MaximumFrameBytes, CancellationToken.None).ConfigureAwait(false);
                    if (frame == null)
                    {
                        int? exitCode = ExitCode(_process);
                        throw new PluginProcessCrashedException("plugin host exited" + Diagnostics(exitCode), exitCode);
                    }

                    JNode response = PluginProtocol.Decode(frame);
                    if (response != null && response.Type == JNodeType.Object
                        && response["method"] != null && response["method"].Type == JNodeType.String
                        && !string.IsNullOrEmpty(response["method"].AsString()))
                    {
                        JNode incomingRequest = response;
                        Task reverseTask = Task.Run(() => HandleReverseRequestAsync(incomingRequest, WriteOutgoingFrameAsync));
                        var ignoredReverse = reverseTask.ContinueWith(task => { var error = task.Exception; },
                            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
                        continue;
                    }

                    long id = PluginProtocol.ResponseId(response);
                    PluginRemoteException remoteError = response["error"] == null ? null : PluginProtocol.RemoteError(response["error"]);
                    TaskCompletionSource<JNode> completion;
                    lock (_gate)
                    {
                        if (!_pending.TryGetValue(id, out completion))
                        {
                            throw new PluginProtocolException("JSON-RPC response id does not match a pending request");
                        }

                        _pending.Remove(id);
                    }

                    if (remoteError != null)
                    {
                        completion.TrySetException(remoteError);
                    }
                    else
                    {
                        completion.TrySetResult(response["result"]);
                    }
                }
            }
            catch (Exception ex)
            {
                failure = ex is PluginException ? ex : new PluginProtocolException("plugin protocol failed: " + ex.Message, ex);
            }

            Fail(failure);
        }

        private async Task WriteOutgoingFrameAsync(byte[] frame, CancellationToken cancellationToken)
        {
            await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                Process process;
                lock (_gate)
                {
                    process = _process;
                }

                await LengthPrefixedFrame.WriteAsync(_inputStream ?? process.StandardInput.BaseStream,
                    frame, _options.MaximumFrameBytes, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _writeLock.Release();
            }
        }

        internal async Task HandleReverseRequestAsync(JNode request,
            Func<byte[], CancellationToken, Task> writeFrameAsync)
        {
            if (request == null || request.Type != JNodeType.Object || request["id"] == null)
            {
                return;
            }

            JNode envelope = JNode.CreateObject();
            envelope["jsonrpc"] = JNode.CreateString("2.0");
            envelope["id"] = request["id"];
            string outerMethod = request["method"] != null && request["method"].Type == JNodeType.String
                ? request["method"].AsString() : string.Empty;
            JNode parameters = request["params"];
            string innerMethod = parameters != null && parameters["method"] != null
                && parameters["method"].Type == JNodeType.String ? parameters["method"].AsString() : string.Empty;
            string argumentsJson = parameters != null && parameters["argumentsJson"] != null
                && parameters["argumentsJson"].Type == JNodeType.String ? parameters["argumentsJson"].AsString() : "null";

            if (outerMethod != "host.request" || !MainProcessHostBridge.IsAllowedMethod(innerMethod))
            {
                SetError(envelope, -32601, "method not found");
            }
            else if (HostRequestHandler == null)
            {
                SetError(envelope, -32603, "host request handler is not available");
            }
            else
            {
                try
                {
                    string resultJson = await HostRequestHandler(innerMethod, argumentsJson, CancellationToken.None).ConfigureAwait(false);
                    var result = JNode.CreateObject();
                    result["resultJson"] = JNode.CreateString(resultJson);
                    envelope["result"] = result;
                }
                catch (Exception ex)
                {
                    SetError(envelope, -32603, ex.Message);
                }
            }

            await writeFrameAsync(PluginProtocol.Encode(envelope), CancellationToken.None).ConfigureAwait(false);
        }

        private static void SetError(JNode envelope, int code, string message)
        {
            var error = JNode.CreateObject();
            error["code"] = JNode.CreateNumber(code);
            error["message"] = JNode.CreateString(string.IsNullOrEmpty(message) ? "host request failed" : message);
            envelope["error"] = error;
        }

        private void ValidateHandshake(JNode result)
        {
            if (result == null || result.Type != JNodeType.Object || result["protocol"] == null
                || result["protocol"].Type != JNodeType.Number
                || result["protocol"].AsNumber() != PluginProtocol.Version)
            {
                throw new PluginProtocolException("plugin host returned an incompatible handshake");
            }
        }

        private void Fail(Exception error)
        {
            List<TaskCompletionSource<JNode>> pending;
            Process process;
            lock (_gate)
            {
                if (_failure != null)
                {
                    return;
                }

                _failure = error;
                pending = new List<TaskCompletionSource<JNode>>(_pending.Values);
                _pending.Clear();
                process = _process;
            }

            foreach (TaskCompletionSource<JNode> completion in pending)
            {
                completion.TrySetException(error);
            }

            if (_container != null)
            {
                if (ReadExitCodeSafe() == null)
                {
                    WindowsAppContainerLauncher.Terminate(_container);
                }
            }
            else if (process != null)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }
                }
                catch
                {
                }
            }
        }

        private int? ReadExitCodeSafe()
        {
            try
            {
                return WindowsAppContainerLauncher.ReadExitCode(_container);
            }
            catch
            {
                return null;
            }
        }

        private Exception Failure()
        {
            return _failure ?? new PluginProcessCrashedException("plugin process is not running", ExitCode(_process));
        }

        private void ValidateOptions()
        {
            if (_options.ProtocolVersion <= 0 || string.IsNullOrEmpty(_options.LauncherVersion)
                || _options.HandshakeTimeout <= TimeSpan.Zero || _options.LoadTimeout <= TimeSpan.Zero
                || _options.InvokeTimeout <= TimeSpan.Zero)
            {
                throw new ArgumentException("plugin host options are invalid", "options");
            }
        }

        private async Task PumpStandardErrorAsync(Stream stream)
        {
            try
            {
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string line;
                    while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                    {
                        AppendStandardError(line);
                    }
                }
            }
            catch
            {
            }
        }

        private void OnErrorData(object sender, DataReceivedEventArgs args)
        {
            AppendStandardError(args.Data);
        }

        private void AppendStandardError(string line)
        {
            if (line == null)
            {
                return;
            }

            lock (_standardError)
            {
                if (_standardError.Length > 16384)
                {
                    _standardError.Remove(0, _standardError.Length - 8192);
                }

                _standardError.AppendLine(line);
            }
        }

        private string Diagnostics(int? exitCode)
        {
            string error;
            lock (_standardError)
            {
                error = _standardError.ToString().Trim();
            }

            if (error.Length > 2048)
            {
                error = error.Substring(error.Length - 2048);
            }

            return " (exit " + (exitCode.HasValue ? exitCode.Value.ToString() : "unknown") + ")"
                + (error.Length == 0 ? string.Empty : ": " + error);
        }

        private int? ExitCode(Process process)
        {
            if (_container != null)
            {
                return WindowsAppContainerLauncher.ReadExitCode(_container);
            }

            try
            {
                if (process == null)
                {
                    return null;
                }

                if (!process.HasExited)
                {
                    process.WaitForExit(1000);
                }

                return process.HasExited ? (int?)process.ExitCode : null;
            }
            catch
            {
                return null;
            }
        }

        private static string Quote(string value)
        {
            var builder = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\')
                {
                    slashes++;
                    continue;
                }

                if (c == '"')
                {
                    builder.Append('\\', slashes * 2 + 1);
                    builder.Append('"');
                }
                else
                {
                    builder.Append('\\', slashes);
                    builder.Append(c);
                }

                slashes = 0;
            }

            builder.Append('\\', slashes * 2);
            builder.Append('"');
            return builder.ToString();
        }
    }
}
