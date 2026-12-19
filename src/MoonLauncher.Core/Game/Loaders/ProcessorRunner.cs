using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Game.Loaders
{
    internal sealed class ProcessorRequest
    {
        public VersionInfo JavaVersion { get; set; }
        public IList<string> Classpath { get; set; }
        public string MainClass { get; set; }
        public IList<string> Arguments { get; set; }
        public string WorkingDirectory { get; set; }
        public string Name { get; set; }
    }

    internal interface IProcessorRunner
    {
        Task RunAsync(LoaderInstallContext context, ProcessorRequest request);
    }

    internal sealed class JavaProcessorRunner : IProcessorRunner
    {
        public static readonly TimeSpan DefaultProcessTimeout = TimeSpan.FromMinutes(10);

        public TimeSpan ProcessTimeout { get; set; } = DefaultProcessTimeout;

        public async Task RunAsync(LoaderInstallContext context, ProcessorRequest request)
        {
            var java = new JavaManager(context.Http, context.Downloader, AppPaths.JavaDir, context.Settings, null);
            string javaPath = await java.ResolveAsync(request.JavaVersion, null, context.CancellationToken).ConfigureAwait(false);
            var arguments = new List<string> { "-cp", string.Join(Path.PathSeparator.ToString(), request.Classpath), request.MainClass };
            for (int i = 0; i < request.Arguments.Count; i++)
            {
                arguments.Add(request.Arguments[i]);
            }

            var command = new StringBuilder();
            for (int i = 0; i < arguments.Count; i++)
            {
                if (i > 0)
                {
                    command.Append(' ');
                }

                command.Append(Quote(arguments[i]));
            }

            var startInfo = new ProcessStartInfo(javaPath, command.ToString())
            {
                WorkingDirectory = request.WorkingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            await RunProcessAsync(startInfo, request.Name, context.CancellationToken, ProcessTimeout).ConfigureAwait(false);
        }

        private const int MaxCapturedOutputChars = 64 * 1024;

        internal static async Task RunProcessAsync(ProcessStartInfo startInfo, string name, CancellationToken cancellationToken, TimeSpan timeout)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var output = new StringBuilder();
            DataReceivedEventHandler handler = (sender, args) =>
            {
                if (args.Data != null)
                {
                    lock (output)
                    {
                        if (output.Length < MaxCapturedOutputChars)
                        {
                            int remaining = MaxCapturedOutputChars - output.Length;
                            if (args.Data.Length + Environment.NewLine.Length <= remaining)
                            {
                                output.AppendLine(args.Data);
                            }
                            else if (remaining > 0)
                            {
                                output.Append(args.Data, 0, Math.Min(args.Data.Length, remaining));
                            }
                        }
                    }
                }
            };

            using (var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true })
            {
                var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                process.Exited += (sender, args) => exited.TrySetResult(true);
                process.OutputDataReceived += handler;
                process.ErrorDataReceived += handler;
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                using (cancellationToken.Register(() => TryKill(process)))
                {
                    if (process.HasExited)
                    {
                        exited.TrySetResult(true);
                    }

                    Task waitTask = exited.Task;
                    if (timeout > TimeSpan.Zero)
                    {
                        Task delayTask = Task.Delay(timeout, cancellationToken);
                        Task completed = await Task.WhenAny(waitTask, delayTask).ConfigureAwait(false);
                        if (completed != waitTask)
                        {
                            TryKill(process);
                            if (cancellationToken.IsCancellationRequested)
                            {
                                throw new OperationCanceledException(cancellationToken);
                            }

                            Log.Warn("processor " + name + " timed out");
                            throw new IOException(L.Game.ProcessorFailed + " (" + name + ")");
                        }
                    }
                    else
                    {
                        await waitTask.ConfigureAwait(false);
                    }
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    TryKill(process);
                    throw new OperationCanceledException(cancellationToken);
                }

                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    string details;
                    lock (output)
                    {
                        details = output.ToString();
                    }

                    Log.Warn("processor " + name + " failed: " + details);
                    throw new IOException(L.Game.ProcessorFailed + " (" + name + ")");
                }
            }
        }

        private static void TryKill(Process process)
        {
            PlatformInfo.TerminateProcessTree(process);
        }

        private static string Quote(string argument)
        {
            if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
            {
                return argument;
            }

            var result = new StringBuilder("\"");
            int slashes = 0;
            for (int i = 0; i < argument.Length; i++)
            {
                char c = argument[i];
                if (c == '\\')
                {
                    slashes++;
                    continue;
                }

                if (c == '"')
                {
                    result.Append('\\', slashes * 2 + 1);
                    result.Append('"');
                }
                else
                {
                    result.Append('\\', slashes);
                    result.Append(c);
                }

                slashes = 0;
            }

            result.Append('\\', slashes * 2);
            result.Append('"');
            return result.ToString();
        }
    }
}
