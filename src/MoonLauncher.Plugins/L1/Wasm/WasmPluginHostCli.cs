using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Updates;
using MoonLauncher.Plugins.Transport;

namespace MoonLauncher.Plugins.L1.Wasm
{
    public static class WasmPluginHostCli
    {
        public const string Flag = "--plugin-host";
        private const int ProtocolVersion = 1;
        private const int CompatibleLauncherMajor = 0;
        private const long ReverseRequestIdBase = 100000;
        private static readonly TimeSpan ReverseTimeout = TimeSpan.FromSeconds(20);

        public static bool TryRun(string[] args, out int exitCode)
        {
            exitCode = 0;
            if (args == null || args.Length == 0 || !string.Equals(args[0], Flag, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            int protocol = ProtocolVersion;
            for (int i = 1; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--protocol", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    if (!int.TryParse(args[i + 1], out protocol))
                    {
                        exitCode = 2;
                        return true;
                    }

                    i++;
                }
            }

            try
            {
                using (Stream input = Console.OpenStandardInput())
                using (Stream output = Console.OpenStandardOutput())
                {
                    var server = new Server(input, output, protocol);
                    server.RunAsync().GetAwaiter().GetResult();
                }

                exitCode = 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                exitCode = 1;
            }

            return true;
        }

        private sealed class Server
        {
            private readonly Stream _input;
            private readonly Stream _output;
            private readonly int _announcedProtocol;
            private readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);
            private readonly ConcurrentDictionary<long, TaskCompletionSource<string>> _pendingReverse =
                new ConcurrentDictionary<long, TaskCompletionSource<string>>();
            private readonly object _queueGate = new object();
            private Task _requestTail = Task.CompletedTask;
            private long _reverseNextId = ReverseRequestIdBase;
            private bool _shutdownSeen;
            private bool _handshakeDone;
            private WasmPluginRuntime _runtime;
            private string _pluginId;

            public Server(Stream input, Stream output, int announcedProtocol)
            {
                _input = input;
                _output = output;
                _announcedProtocol = announcedProtocol;
            }

            public async Task RunAsync()
            {
                try
                {
                    while (!_shutdownSeen)
                    {
                        byte[] frame;
                        try
                        {
                            frame = await LengthPrefixedFrame.ReadAsync(_input, LengthPrefixedFrame.DefaultMaximumBytes, CancellationToken.None).ConfigureAwait(false);
                        }
                        catch
                        {
                            return;
                        }

                        if (frame == null)
                        {
                            return;
                        }

                        JNode root;
                        try
                        {
                            root = JNode.Parse(new UTF8Encoding(false, true).GetString(frame));
                        }
                        catch
                        {
                            continue;
                        }

                        if (root == null || root.Type != JNodeType.Object)
                        {
                            continue;
                        }

                        if (root["method"] != null && root["method"].Type == JNodeType.String && !string.IsNullOrEmpty(root["method"].AsString()))
                        {
                            if (string.Equals(root["method"].AsString(), "plugin.shutdown", StringComparison.Ordinal))
                            {
                                _shutdownSeen = true;
                            }

                            JNode captured = root;
                            lock (_queueGate)
                            {
                                _requestTail = _requestTail.ContinueWith(
                                    _ => ProcessRequestSafeAsync(captured),
                                    CancellationToken.None,
                                    TaskContinuationOptions.None,
                                    TaskScheduler.Default).Unwrap();
                            }

                            continue;
                        }

                        if (root["id"] != null)
                        {
                            CompleteReverseResponse(root);
                        }
                    }
                }
                finally
                {
                    if (_shutdownSeen)
                    {
                        try
                        {
                            await _requestTail.ConfigureAwait(false);
                        }
                        catch
                        {
                        }
                    }

                    FailPendingReverse(new InvalidOperationException("plugin host stdio channel closed"));
                }
            }

            private async Task ProcessRequestSafeAsync(JNode request)
            {
                long id = 0;
                if (request["id"] != null && request["id"].Type == JNodeType.Number)
                {
                    id = (long)request["id"].AsNumber();
                }

                try
                {
                    string method = request["method"].AsString();
                    JNode parameters = request["params"] ?? JNode.CreateObject();
                    JNode result = Handle(method, parameters);
                    var envelope = JNode.CreateObject();
                    envelope["jsonrpc"] = JNode.CreateString("2.0");
                    envelope["id"] = JNode.CreateNumber(id);
                    envelope["result"] = result ?? JNode.CreateNull();
                    await WriteFrameAsync(envelope).ConfigureAwait(false);
                }
                catch (PluginRemoteException ex)
                {
                    await WriteErrorAsync(id, ex.Code, ex.Message).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex.Message);
                    if (id > 0)
                    {
                        await WriteErrorAsync(id, -32000, ex.Message).ConfigureAwait(false);
                    }
                }
            }

            private JNode Handle(string method, JNode parameters)
            {
                switch (method)
                {
                    case "host.handshake":
                    {
                        if (_handshakeDone)
                        {
                            throw new PluginRemoteException(-32600, "handshake must be the first request");
                        }

                        int protocol = parameters["protocol"] == null ? 0 : (int)parameters["protocol"].AsNumber();
                        string launcherVersion = parameters["launcherVersion"] == null ? string.Empty : parameters["launcherVersion"].AsString();
                        int major;
                        if (!int.TryParse(launcherVersion.Split('.')[0], out major))
                        {
                            throw new PluginRemoteException(-32602, "invalid launcher version");
                        }

                        if (protocol != ProtocolVersion || _announcedProtocol != ProtocolVersion || major != CompatibleLauncherMajor)
                        {
                            throw new PluginRemoteException(-32001, "protocol version is incompatible; upgrade MoonLauncher");
                        }

                        _handshakeDone = true;
                        var response = JNode.CreateObject();
                        response["protocol"] = JNode.CreateNumber(ProtocolVersion);
                        return response;
                    }
                    case "plugin.load":
                    {
                        if (!_handshakeDone || _runtime != null)
                        {
                            throw new PluginRemoteException(-32600, "plugin.load requires one completed handshake");
                        }

                        string assemblyPath = Path.GetFullPath(parameters["assembly"].AsString());
                        string pluginId = parameters["pluginId"].AsString();
                        string expectedSha = parameters["sha256"] == null ? null : parameters["sha256"].AsString();
                        int protocol = parameters["protocol"] == null ? ProtocolVersion : (int)parameters["protocol"].AsNumber();
                        if (protocol != ProtocolVersion)
                        {
                            throw new PluginRemoteException(-32001, "plugin protocol version is incompatible");
                        }

                        if (!File.Exists(assemblyPath) || !assemblyPath.EndsWith(".wasm", StringComparison.OrdinalIgnoreCase))
                        {
                            throw new PluginRemoteException(-32602, "wasm plugin entry file does not exist");
                        }

                        byte[] bytes = File.ReadAllBytes(assemblyPath);
                        if (!string.IsNullOrEmpty(expectedSha))
                        {
                            string actual = FeedSignature.Hex(SHA256.Create().ComputeHash(bytes));
                            if (!string.Equals(actual, expectedSha.Trim().ToLowerInvariant(), StringComparison.Ordinal))
                            {
                                throw new PluginRemoteException(-32000, "plugin wasm sha256 mismatch");
                            }
                        }

                        _pluginId = pluginId;
                        _runtime = new WasmPluginRuntime(bytes, SendReverseRequestSync);
                        JNode context = JNode.CreateObject();
                        context["pluginId"] = JNode.CreateString(pluginId);
                        context["protocol"] = JNode.CreateNumber(ProtocolVersion);
                        if (!_runtime.Initialize(context.Serialize()))
                        {
                            throw new PluginRemoteException(-32000, "wasm plugin initialization returned non-zero");
                        }

                        PushDirtyAssetsIfAny();
                        var response = JNode.CreateObject();
                        response["loaded"] = JNode.CreateBool(true);
                        return response;
                    }
                    case "plugin.invoke":
                    {
                        if (_runtime == null)
                        {
                            throw new PluginRemoteException(-32600, "plugin is not loaded");
                        }

                        string invokeMethod = parameters["method"].AsString();
                        string argumentsJson = parameters["argumentsJson"].AsString();
                        string resultJson = _runtime.InvokeJson(invokeMethod, argumentsJson);
                        PushDirtyAssetsIfAny();
                        return ParseResultNode(resultJson);
                    }
                    case "plugin.shutdown":
                    {
                        if (_runtime != null)
                        {
                            _runtime.Shutdown();
                            _runtime = null;
                        }

                        return JNode.CreateNull();
                    }
                    default:
                        throw new PluginRemoteException(-32601, "method not found");
                }
            }

            private void PushDirtyAssetsIfAny()
            {
                if (_runtime == null)
                {
                    return;
                }

                IList<WidgetNormalMapAsset> assets = _runtime.DrainDirtyAssets();
                for (int i = 0; i < assets.Count; i++)
                {
                    WidgetNormalMapAsset asset = assets[i];
                    var payload = JNode.CreateObject();
                    payload["id"] = JNode.CreateString(asset.Id);
                    payload["width"] = JNode.CreateNumber(asset.Width);
                    payload["height"] = JNode.CreateNumber(asset.Height);
                    payload["rgbaBase64"] = JNode.CreateString(Convert.ToBase64String(asset.RgbaBytes));
                    SendReverseRequestSync("host.ui.setAsset", payload.Serialize());
                }
            }

            private string SendReverseRequestSync(string method, string argumentsJson)
            {
                return SendReverseRequestAsync(method, argumentsJson).GetAwaiter().GetResult();
            }

            private async Task<string> SendReverseRequestAsync(string method, string argumentsJson)
            {
                long id = Interlocked.Increment(ref _reverseNextId);
                var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                _pendingReverse[id] = tcs;

                try
                {
                    var envelope = JNode.CreateObject();
                    envelope["jsonrpc"] = JNode.CreateString("2.0");
                    envelope["id"] = JNode.CreateNumber(id);
                    envelope["method"] = JNode.CreateString("host.request");
                    var parameters = JNode.CreateObject();
                    parameters["method"] = JNode.CreateString(method);
                    parameters["argumentsJson"] = JNode.CreateString(argumentsJson ?? "{}");
                    envelope["params"] = parameters;
                    await WriteFrameAsync(envelope).ConfigureAwait(false);

                    Task timeout = Task.Delay(ReverseTimeout);
                    Task completed = await Task.WhenAny(tcs.Task, timeout).ConfigureAwait(false);
                    if (completed != tcs.Task)
                    {
                        throw new PluginRemoteException(-32004, "host request timed out: " + method);
                    }

                    return await tcs.Task.ConfigureAwait(false);
                }
                finally
                {
                    TaskCompletionSource<string> ignored;
                    _pendingReverse.TryRemove(id, out ignored);
                }
            }

            private void CompleteReverseResponse(JNode message)
            {
                if (message["id"] == null || message["id"].Type != JNodeType.Number)
                {
                    return;
                }

                long id = (long)message["id"].AsNumber();
                TaskCompletionSource<string> completion;
                if (!_pendingReverse.TryRemove(id, out completion))
                {
                    return;
                }

                if (message["error"] != null && message["error"].Type == JNodeType.Object)
                {
                    int code = message["error"]["code"] == null ? -32000 : (int)message["error"]["code"].AsNumber();
                    string errorMessage = message["error"]["message"] == null ? "host request failed" : message["error"]["message"].AsString();
                    completion.TrySetException(new PluginRemoteException(code, errorMessage));
                    return;
                }

                JNode resultJsonNode = message["result"] == null ? null : message["result"]["resultJson"];
                completion.TrySetResult(resultJsonNode != null && resultJsonNode.Type == JNodeType.String ? resultJsonNode.AsString() : "null");
            }

            private void FailPendingReverse(Exception ex)
            {
                foreach (long key in _pendingReverse.Keys)
                {
                    TaskCompletionSource<string> completion;
                    if (_pendingReverse.TryRemove(key, out completion))
                    {
                        completion.TrySetException(ex);
                    }
                }
            }

            private Task WriteErrorAsync(long id, int code, string message)
            {
                var envelope = JNode.CreateObject();
                envelope["jsonrpc"] = JNode.CreateString("2.0");
                envelope["id"] = JNode.CreateNumber(id);
                var error = JNode.CreateObject();
                error["code"] = JNode.CreateNumber(code);
                error["message"] = JNode.CreateString(message ?? "plugin host error");
                envelope["error"] = error;
                return WriteFrameAsync(envelope);
            }

            private async Task WriteFrameAsync(JNode message)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(message.Serialize());
                await _writeLock.WaitAsync().ConfigureAwait(false);
                try
                {
                    await LengthPrefixedFrame.WriteAsync(_output, bytes, LengthPrefixedFrame.DefaultMaximumBytes, CancellationToken.None).ConfigureAwait(false);
                }
                finally
                {
                    _writeLock.Release();
                }
            }

            private static JNode ParseResultNode(string json)
            {
                try
                {
                    return JNode.Parse(string.IsNullOrEmpty(json) ? "null" : json);
                }
                catch
                {
                    return JNode.CreateString(json ?? string.Empty);
                }
            }
        }
    }
}
