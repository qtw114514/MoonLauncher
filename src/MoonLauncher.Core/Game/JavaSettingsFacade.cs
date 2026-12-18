using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Game
{
    public sealed class JavaSettingsFacade : IJavaSettingsFacade
    {
        private readonly string _javaRoot;
        private readonly JavaManager _manager;

        public JavaSettingsFacade(string javaRoot, JavaManager manager)
        {
            if (string.IsNullOrEmpty(javaRoot))
            {
                throw new ArgumentNullException("javaRoot");
            }

            _javaRoot = Path.GetFullPath(javaRoot);
            _manager = manager ?? throw new ArgumentNullException("manager");
        }

        public async Task<IList<JavaRuntimeOption>> ScanJavaAsync()
        {
            var result = new List<JavaRuntimeOption>();
            var seen = new HashSet<string>(PlatformInfo.PathComparison == StringComparison.OrdinalIgnoreCase
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal);
            if (Directory.Exists(_javaRoot))
            {
                foreach (string directory in Directory.GetDirectories(_javaRoot))
                {
                    string executable = JavaRuntime.FindExecutable(directory);
                    if (executable == null)
                    {
                        continue;
                    }

                    string version = await _manager.ProbeJavaVersionAsync(executable).ConfigureAwait(false);
                    int major = JavaRuntime.ParseMajor(version);
                    if (major > 0 && seen.Add(executable))
                    {
                        result.Add(new JavaRuntimeOption("Java " + major.ToString(), executable));
                    }
                }
            }

            IList<JavaRuntimeOption> local = await _manager.ScanLocalJavaAsync().ConfigureAwait(false);
            for (int i = 0; i < local.Count; i++)
            {
                if (seen.Add(local[i].Path))
                {
                    result.Add(local[i]);
                }
            }

            return result;
        }

        public async Task<JavaRuntimeOption> DownloadJavaAsync()
        {
            VersionInfo info = VersionInfo.ForJavaRuntime(21, "java-runtime-delta");
            string path = await _manager.ResolveAsync(info, null, CancellationToken.None, respectForcedPath: false, verifyRuntimeContent: true).ConfigureAwait(false);
            return new JavaRuntimeOption("Java 21", path);
        }
    }
}
