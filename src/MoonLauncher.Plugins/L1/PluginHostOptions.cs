using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Settings;

namespace MoonLauncher.Plugins.L1
{
    public sealed class PluginHostOptions
    {
        public static string RuntimeCacheDirectory
        {
            get { return Path.Combine(AppPaths.ConfigDir, "plugin-runtime"); }
        }

        public static string ResolveSelfHostExecutable()
        {
            try
            {
                Process current = Process.GetCurrentProcess();
                ProcessModule module = current == null ? null : current.MainModule;
                string fileName = module == null ? null : module.FileName;
                if (!string.IsNullOrEmpty(fileName) && File.Exists(fileName))
                {
                    string name = Path.GetFileNameWithoutExtension(fileName);
                    if (!string.Equals(name, "dotnet", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(name, "testhost", StringComparison.OrdinalIgnoreCase))
                    {
                        return fileName;
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        public static string ResolveDefaultHostPath(Settings settings = null)
        {
            string overridden = Environment.GetEnvironmentVariable("MOONLAUNCHER_PLUGIN_HOST");
            if (!string.IsNullOrEmpty(overridden) && File.Exists(overridden))
            {
                return overridden;
            }

            if (settings != null)
            {
                string configured = settings.GetString("plugins.l1HostPath", string.Empty);
                if (!string.IsNullOrEmpty(configured) && File.Exists(configured))
                {
                    return configured;
                }
            }

            string selfHost = ResolveSelfHostExecutable();
            if (!string.IsNullOrEmpty(selfHost))
            {
                return selfHost;
            }

            string local = Path.Combine(AppContext.BaseDirectory, "MoonLauncher.PluginHost.dll");
            if (File.Exists(local))
            {
                return local;
            }

            string subLocal = Path.Combine(AppContext.BaseDirectory, "PluginHost", "MoonLauncher.PluginHost.dll");
            if (File.Exists(subLocal))
            {
                return subLocal;
            }

            string cached = FindCachedHost(RuntimeCacheDirectory);
            if (cached != null)
            {
                return cached;
            }

            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "MoonLauncher.sln")))
                {
                    foreach (string configuration in new[] { "Debug", "Release" })
                    {
                        string candidate = Path.Combine(directory.FullName, "src", "MoonLauncher.PluginHost", "bin", configuration, "net8.0", "MoonLauncher.PluginHost.dll");
                        if (File.Exists(candidate))
                        {
                            return candidate;
                        }
                    }
                }

                directory = directory.Parent;
            }

            throw new FileNotFoundException("MoonLauncher.PluginHost.dll was not found");
        }

        private static string FindCachedHost(string root)
        {
            if (!Directory.Exists(root))
            {
                return null;
            }

            var candidates = new List<string>();
            foreach (string directory in Directory.GetDirectories(root))
            {
                string direct = Path.Combine(directory, "MoonLauncher.PluginHost.dll");
                if (File.Exists(direct))
                {
                    candidates.Add(direct);
                }

                foreach (string nested in Directory.GetDirectories(directory))
                {
                    string candidate = Path.Combine(nested, "MoonLauncher.PluginHost.dll");
                    if (File.Exists(candidate))
                    {
                        candidates.Add(candidate);
                    }
                }
            }

            candidates.Sort((left, right) => File.GetLastWriteTimeUtc(right).CompareTo(File.GetLastWriteTimeUtc(left)));
            return candidates.Count > 0 ? candidates[0] : null;
        }

        public PluginHostOptions(string hostPath)
        {
            if (string.IsNullOrEmpty(hostPath))
            {
                throw new ArgumentNullException("hostPath");
            }

            HostPath = hostPath;
            UseSelfHost = !string.Equals(Path.GetExtension(hostPath), ".dll", StringComparison.OrdinalIgnoreCase);
            DotnetPath = "dotnet";
            LauncherVersion = typeof(PluginHostOptions).Assembly.GetName().Version.ToString(3);
            ProtocolVersion = PluginProtocol.Version;
            HandshakeTimeout = TimeSpan.FromSeconds(10);
            LoadTimeout = TimeSpan.FromSeconds(20);
            InvokeTimeout = TimeSpan.FromSeconds(30);
            MaximumFrameBytes = Transport.LengthPrefixedFrame.DefaultMaximumBytes;
        }

        public string HostPath { get; set; }

        public bool UseSelfHost { get; set; }

        public string DotnetPath { get; set; }

        public string LauncherVersion { get; set; }

        public int ProtocolVersion { get; set; }

        public TimeSpan HandshakeTimeout { get; set; }

        public TimeSpan LoadTimeout { get; set; }

        public TimeSpan InvokeTimeout { get; set; }

        public int MaximumFrameBytes { get; set; }
    }
}
