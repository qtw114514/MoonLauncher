using System;
using System.Globalization;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Content
{
    public sealed class ModpackNameConflictException : InvalidOperationException
    {
        public ModpackNameConflictException(string requestedName)
            : base(string.Format(CultureInfo.CurrentCulture, L.Content.Pack.NameConflict, requestedName))
        {
            RequestedName = requestedName;
        }

        public string RequestedName { get; private set; }
    }
}
