using System;

namespace MoonLauncher.Plugins.L1
{
    public class PluginException : Exception
    {
        public PluginException(string message)
            : base(message)
        {
        }

        public PluginException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    public sealed class PluginProtocolException : PluginException
    {
        public PluginProtocolException(string message)
            : base(message)
        {
        }

        public PluginProtocolException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    public sealed class PluginTimeoutException : PluginException
    {
        public PluginTimeoutException(string message)
            : base(message)
        {
        }
    }

    public sealed class PluginProcessCrashedException : PluginException
    {
        public PluginProcessCrashedException(string message, int? exitCode)
            : base(message)
        {
            ExitCode = exitCode;
        }

        public int? ExitCode { get; private set; }
    }

    public sealed class PluginRemoteException : PluginException
    {
        public PluginRemoteException(int code, string message)
            : base(message)
        {
            Code = code;
        }

        public int Code { get; private set; }
    }

    public sealed class PluginTrustException : PluginException
    {
        public PluginTrustException(string message)
            : base(message)
        {
        }
    }
}
