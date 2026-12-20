using System;
using System.IO;

namespace MoonLauncher.Plugins.L1
{
    public sealed class PluginHostOptions
    {
        public static string ResolveDefaultHostPath()
        {
            string overridden = Environment.GetEnvironmentVariable("MOONLAUNCHER_PLUGIN_HOST");
            if (!string.IsNullOrEmpty(overridden) && File.Exists(overridden))
            {
                return overridden;
            }

            string local = Path.Combine(AppContext.BaseDirectory, "MoonLauncher.PluginHost.dll");
            if (File.Exists(local))
            {
                return local;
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

        public PluginHostOptions(string hostPath)
        {
            if (string.IsNullOrEmpty(hostPath))
            {
                throw new ArgumentNullException("hostPath");
            }

            HostPath = hostPath;
            DotnetPath = "dotnet";
            LauncherVersion = typeof(PluginHostOptions).Assembly.GetName().Version.ToString(3);
            ProtocolVersion = PluginProtocol.Version;
            HandshakeTimeout = TimeSpan.FromSeconds(10);
            LoadTimeout = TimeSpan.FromSeconds(20);
            InvokeTimeout = TimeSpan.FromSeconds(30);
            MaximumFrameBytes = Transport.LengthPrefixedFrame.DefaultMaximumBytes;
        }

        public string HostPath { get; set; }

        public string DotnetPath { get; set; }

        public string LauncherVersion { get; set; }

        public int ProtocolVersion { get; set; }

        public TimeSpan HandshakeTimeout { get; set; }

        public TimeSpan LoadTimeout { get; set; }

        public TimeSpan InvokeTimeout { get; set; }

        public int MaximumFrameBytes { get; set; }
    }
}
