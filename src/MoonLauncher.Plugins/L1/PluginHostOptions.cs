using System;

namespace MoonLauncher.Plugins.L1
{
    public sealed class PluginHostOptions
    {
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
