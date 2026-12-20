using System;
using System.Collections.Generic;

namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class WidgetPackageException : FormatException
    {
        public WidgetPackageException(string code, string message)
            : base(message)
        {
            Code = code;
        }

        public WidgetPackageException(string code, string message, IList<string> missingPermissions)
            : base(message)
        {
            Code = code;
            MissingPermissions = new List<string>(missingPermissions ?? new string[0]).AsReadOnly();
        }

        public WidgetPackageException(string code, string message, Exception innerException)
            : base(message, innerException)
        {
            Code = code;
        }

        public string Code { get; private set; }

        public IList<string> MissingPermissions { get; private set; }
    }
}
