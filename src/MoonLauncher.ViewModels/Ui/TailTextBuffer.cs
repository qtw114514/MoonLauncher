using System;
using System.Text;

namespace MoonLauncher.ViewModels.Ui
{
    internal sealed class TailTextBuffer
    {
        private readonly int _characterLimit;
        private readonly StringBuilder _builder;

        public TailTextBuffer(int characterLimit)
        {
            if (characterLimit < 1)
            {
                throw new ArgumentOutOfRangeException("characterLimit");
            }

            _characterLimit = characterLimit;
            _builder = new StringBuilder();
        }

        public void AppendLine(string line)
        {
            if (_builder.Length > 0)
            {
                _builder.Append(Environment.NewLine);
            }

            _builder.Append(line);
        }

        public string Snapshot()
        {
            if (_builder.Length > _characterLimit)
            {
                _builder.Remove(0, _builder.Length - _characterLimit);
            }

            return _builder.ToString();
        }

        public void Clear()
        {
            _builder.Clear();
        }
    }
}
