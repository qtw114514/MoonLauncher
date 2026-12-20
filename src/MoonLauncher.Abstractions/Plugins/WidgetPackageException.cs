using System;

namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class WidgetPackageException : FormatException
    {
        public WidgetPackageException(string code, string message)
            : base(message)
        {
            Code = code;
        }

        public WidgetPackageException(string code, string message, Exception innerException)
            : base(message, innerException)
        {
            Code = code;
        }

        public string Code { get; private set; }
    }
}
