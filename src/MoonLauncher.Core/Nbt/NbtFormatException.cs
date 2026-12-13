using System;

namespace MoonLauncher.Core.Nbt
{
    public sealed class NbtFormatException : FormatException
    {
        public NbtFormatException(string message)
            : base(message)
        {
        }

        public NbtFormatException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
