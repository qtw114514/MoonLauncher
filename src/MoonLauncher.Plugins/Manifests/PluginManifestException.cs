using System;

namespace MoonLauncher.Plugins.Manifests
{
    public sealed class PluginManifestException : FormatException
    {
        public PluginManifestException(string message)
            : base(message)
        {
        }

        public PluginManifestException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
