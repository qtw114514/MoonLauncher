using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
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
            var output = new StringBuilder();
            DataReceivedEventHandler handler = (sender, args) =>
            {
                if (args.Data != null)
                {
                    lock (output)
                    {
                        output.AppendLine(args.Data);
                    }
                }
            };

            using (var process = new Process { StartInfo = startInfo })
            {
                process.OutputDataReceived += handler;
                process.ErrorDataReceived += handler;
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                await Task.Run(() => process.WaitForExit()).ConfigureAwait(false);
                if (process.ExitCode != 0)
                {
                    string details;
                    lock (output)
                    {
                        details = output.ToString();
                    }

                    Log.Warn("processor " + request.Name + " failed: " + details);
                    throw new IOException(L.Game.ProcessorFailed + " (" + request.Name + ")");
                }
            }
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
