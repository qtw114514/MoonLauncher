using System;
using System.Collections.Generic;
using System.Text;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Plugins.Manifests
{
    internal static class ManifestJson
    {
        internal const int MaximumBytes = 1024 * 1024;

        public static JNode Parse(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException("text");
            }

            if (Encoding.UTF8.GetByteCount(text) > MaximumBytes)
            {
                throw new PluginManifestException("manifest exceeds 1 MiB");
            }

            try
            {
                string normalized = JsoncText.Normalize(text);
                new DuplicateKeyScanner(normalized).Scan();
                return JNode.Parse(normalized);
            }
            catch (PluginManifestException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new PluginManifestException("invalid manifest JSON: " + ex.Message, ex);
            }
        }

        public static JNode Object(JNode node, string path)
        {
            if (node == null || node.Type != JNodeType.Object)
            {
                throw new PluginManifestException(path + " must be an object");
            }

            return node;
        }

        public static JNode Array(JNode node, string path)
        {
            if (node == null || node.Type != JNodeType.Array)
            {
                throw new PluginManifestException(path + " must be an array");
            }

            return node;
        }

        public static void Fields(JNode node, string path, string[] required, string[] optional)
        {
            Object(node, path);
            var allowed = new HashSet<string>(StringComparer.Ordinal);
            foreach (string field in required)
            {
                allowed.Add(field);
                if (node[field] == null)
                {
                    throw new PluginManifestException(path + "." + field + " is required");
                }
            }

            foreach (string field in optional)
            {
                allowed.Add(field);
            }

            foreach (var pair in node.Properties())
            {
                if (!allowed.Contains(pair.Key))
                {
                    throw new PluginManifestException(path + " contains unknown field " + pair.Key);
                }
            }
        }

        public static string String(JNode node, string path, int maximumLength)
        {
            if (node == null || node.Type != JNodeType.String)
            {
                throw new PluginManifestException(path + " must be a string");
            }

            string value = node.AsString();
            if (value.Length == 0 || value.Length > maximumLength)
            {
                throw new PluginManifestException(path + " has an invalid length");
            }

            foreach (char c in value)
            {
                if (char.IsControl(c))
                {
                    throw new PluginManifestException(path + " contains a control character");
                }
            }

            return value;
        }

        public static int Integer(JNode node, string path)
        {
            if (node == null || node.Type != JNodeType.Number)
            {
                throw new PluginManifestException(path + " must be an integer");
            }

            double value = node.AsNumber();
            if (double.IsNaN(value) || double.IsInfinity(value) || value != Math.Floor(value)
                || value < int.MinValue || value > int.MaxValue)
            {
                throw new PluginManifestException(path + " must be an integer");
            }

            return (int)value;
        }

        private sealed class DuplicateKeyScanner
        {
            private readonly string _text;
            private int _position;

            public DuplicateKeyScanner(string text)
            {
                _text = text;
            }

            public void Scan()
            {
                ScanValue(0);
            }

            private void ScanValue(int depth)
            {
                SkipWhitespace();
                if (_position >= _text.Length)
                {
                    return;
                }

                char c = _text[_position];
                if (c == '{')
                {
                    ScanObject(depth + 1);
                }
                else if (c == '[')
                {
                    ScanArray(depth + 1);
                }
                else if (c == '"')
                {
                    ScanString();
                }
                else
                {
                    int start = _position;
                    while (_position < _text.Length && !IsLiteralDelimiter(_text[_position]))
                    {
                        _position++;
                    }

                    if (_position == start)
                    {
                        _position++;
                    }
                }
            }

            private static bool IsLiteralDelimiter(char value)
            {
                return value == ',' || value == '}' || value == ']' || char.IsWhiteSpace(value);
            }

            private void ScanObject(int depth)
            {
                if (depth > JNode.MaxDepth)
                {
                    throw new PluginManifestException("JSON nesting depth exceeds limit");
                }

                _position++;
                SkipWhitespace();
                var keys = new HashSet<string>(StringComparer.Ordinal);
                while (_position < _text.Length && _text[_position] != '}')
                {
                    if (_text[_position] != '"')
                    {
                        SkipMalformedValue();
                        if (_position < _text.Length && _text[_position] == ',')
                        {
                            _position++;
                            SkipWhitespace();
                            continue;
                        }

                        if (_position >= _text.Length || _text[_position] != '}')
                        {
                            break;
                        }
                    }

                    string key = ReadString();
                    if (!keys.Add(key))
                    {
                        throw new PluginManifestException("duplicate JSON key " + key);
                    }

                    SkipWhitespace();
                    if (_position < _text.Length && _text[_position] == ':')
                    {
                        _position++;
                    }

                    ScanValue(depth);
                    SkipWhitespace();
                    if (_position < _text.Length && _text[_position] == ',')
                    {
                        _position++;
                        SkipWhitespace();
                    }
                }

                if (_position < _text.Length)
                {
                    _position++;
                }
            }

            private void ScanArray(int depth)
            {
                if (depth > JNode.MaxDepth)
                {
                    throw new PluginManifestException("JSON nesting depth exceeds limit");
                }

                _position++;
                SkipWhitespace();
                while (_position < _text.Length && _text[_position] != ']')
                {
                    ScanValue(depth);
                    SkipWhitespace();
                    if (_position < _text.Length && _text[_position] == ',')
                    {
                        _position++;
                        SkipWhitespace();
                    }
                    else if (_position < _text.Length && _text[_position] != ']')
                    {
                        return;
                    }
                }

                if (_position < _text.Length)
                {
                    _position++;
                }
            }

            private string ReadString()
            {
                int start = _position;
                ScanString();
                return JNode.Parse(_text.Substring(start, _position - start)).AsString();
            }

            private void ScanString()
            {
                _position++;
                while (_position < _text.Length)
                {
                    char c = _text[_position++];
                    if (c == '"')
                    {
                        return;
                    }

                    if (c == '\\' && _position < _text.Length)
                    {
                        _position++;
                    }
                }
            }

            private void SkipMalformedValue()
            {
                while (_position < _text.Length)
                {
                    char c = _text[_position];
                    if (c == ',' || c == '}')
                    {
                        return;
                    }

                    _position++;
                }
            }

            private void SkipWhitespace()
            {
                while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
                {
                    _position++;
                }
            }
        }
    }
}
