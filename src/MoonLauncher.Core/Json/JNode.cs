using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MoonLauncher.Core.Json
{
    public sealed class JNode
    {
        private readonly Dictionary<string, JNode> _object;
        private readonly List<JNode> _array;
        private readonly string _string;
        private readonly double _number;
        private readonly bool _boolean;

        public JNodeType Type { get; private set; }

        private JNode(JNodeType type)
        {
            Type = type;
            _object = type == JNodeType.Object ? new Dictionary<string, JNode>() : null;
            _array = type == JNodeType.Array ? new List<JNode>() : null;
        }

        private JNode(string value)
        {
            Type = JNodeType.String;
            _string = value;
        }

        private JNode(double value)
        {
            Type = JNodeType.Number;
            _number = value;
        }

        private JNode(bool value)
        {
            Type = JNodeType.Bool;
            _boolean = value;
        }

        public static JNode CreateObject()
        {
            return new JNode(JNodeType.Object);
        }

        public static JNode CreateArray()
        {
            return new JNode(JNodeType.Array);
        }

        public static JNode CreateNull()
        {
            return new JNode(JNodeType.Null);
        }

        public static JNode CreateString(string value)
        {
            return value == null ? CreateNull() : new JNode(value);
        }

        public static JNode CreateNumber(double value)
        {
            return new JNode(value);
        }

        public static JNode CreateBool(bool value)
        {
            return new JNode(value);
        }

        public void Add(JNode item)
        {
            if (_array == null)
            {
                throw new InvalidOperationException("node is not an array");
            }

            _array.Add(item);
        }

        public bool Remove(string key)
        {
            if (_object == null)
            {
                return false;
            }

            return _object.Remove(key);
        }

        public JNode this[string key]
        {
            get
            {
                if (_object == null)
                {
                    return null;
                }

                JNode value;
                return _object.TryGetValue(key, out value) ? value : null;
            }
            set { _object[key] = value; }
        }

        public int Count
        {
            get { return _array != null ? _array.Count : (_object != null ? _object.Count : 0); }
        }

        public JNode Get(int index)
        {
            return _array[index];
        }

        public IEnumerable<KeyValuePair<string, JNode>> Properties()
        {
            return _object;
        }

        public string AsString()
        {
            return _string;
        }

        public double AsNumber()
        {
            return _number;
        }

        public bool AsBool()
        {
            return _boolean;
        }

        public static JNode Parse(string text)
        {
            var parser = new Parser(text);
            JNode node = parser.ParseValue();
            parser.SkipWhitespace();
            if (!parser.AtEnd)
            {
                parser.Fail("unexpected trailing content");
            }

            return node;
        }

        public const int MaxDepth = 64;

        public string Serialize()
        {
            var builder = new StringBuilder();
            WriteTo(builder, 0);
            return builder.ToString();
        }

        private void WriteTo(StringBuilder builder, int depth)
        {
            switch (Type)
            {
                case JNodeType.Object:
                    if (depth + 1 > MaxDepth)
                    {
                        throw new FormatException("JSON nesting depth exceeds limit");
                    }

                    builder.Append('{');
                    bool first = true;
                    foreach (var pair in _object)
                    {
                        if (!first)
                        {
                            builder.Append(',');
                        }

                        first = false;
                        WriteString(builder, pair.Key);
                        builder.Append(':');
                        pair.Value.WriteTo(builder, depth + 1);
                    }

                    builder.Append('}');
                    break;
                case JNodeType.Array:
                    if (depth + 1 > MaxDepth)
                    {
                        throw new FormatException("JSON nesting depth exceeds limit");
                    }

                    builder.Append('[');
                    for (int i = 0; i < _array.Count; i++)
                    {
                        if (i > 0)
                        {
                            builder.Append(',');
                        }

                        _array[i].WriteTo(builder, depth + 1);
                    }

                    builder.Append(']');
                    break;
                case JNodeType.String:
                    WriteString(builder, _string);
                    break;
                case JNodeType.Number:
                    builder.Append(_number.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case JNodeType.Bool:
                    builder.Append(_boolean ? "true" : "false");
                    break;
                case JNodeType.Null:
                    builder.Append("null");
                    break;
            }
        }

        private static void WriteString(StringBuilder builder, string value)
        {
            builder.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }

                        break;
                }
            }

            builder.Append('"');
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _pos;

            public Parser(string text)
            {
                if (text == null)
                {
                    throw new ArgumentNullException("text");
                }

                _text = text;
            }

            public bool AtEnd
            {
                get { return _pos >= _text.Length; }
            }

            public void SkipWhitespace()
            {
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c != ' ' && c != '\t' && c != '\r' && c != '\n')
                    {
                        break;
                    }

                    _pos++;
                }
            }

            public JNode ParseValue()
            {
                return ParseValue(0);
            }

            private JNode ParseValue(int depth)
            {
                SkipWhitespace();
                if (AtEnd)
                {
                    Fail("unexpected end of input");
                }

                char c = _text[_pos];
                switch (c)
                {
                    case '{': return ParseObject(depth + 1);
                    case '[': return ParseArray(depth + 1);
                    case '"': return new JNode(ParseString());
                    case 't': return ParseLiteral("true", new JNode(true));
                    case 'f': return ParseLiteral("false", new JNode(false));
                    case 'n': return ParseLiteral("null", new JNode(JNodeType.Null));
                    default:
                        if (c == '-' || (c >= '0' && c <= '9'))
                        {
                            return ParseNumber();
                        }

                        Fail("unexpected character '" + c + "'");
                        return null;
                }
            }

            public void Fail(string message)
            {
                throw new FormatException("JSON at offset " + _pos + ": " + message);
            }

            private JNode ParseObject(int depth)
            {
                if (depth > MaxDepth)
                {
                    Fail("nesting depth exceeds limit");
                }

                _pos++;
                var node = new JNode(JNodeType.Object);
                SkipWhitespace();
                if (TryConsume('}'))
                {
                    return node;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (AtEnd || _text[_pos] != '"')
                    {
                        Fail("expected object key");
                    }

                    string key = ParseString();
                    SkipWhitespace();
                    if (!TryConsume(':'))
                    {
                        Fail("expected ':'");
                    }

                    node[key] = ParseValue(depth);
                    SkipWhitespace();
                    if (TryConsume('}'))
                    {
                        return node;
                    }

                    if (!TryConsume(','))
                    {
                        Fail("expected ',' or '}'");
                    }
                }
            }

            private JNode ParseArray(int depth)
            {
                if (depth > MaxDepth)
                {
                    Fail("nesting depth exceeds limit");
                }

                _pos++;
                var node = new JNode(JNodeType.Array);
                SkipWhitespace();
                if (TryConsume(']'))
                {
                    return node;
                }

                while (true)
                {
                    node._array.Add(ParseValue(depth));
                    SkipWhitespace();
                    if (TryConsume(']'))
                    {
                        return node;
                    }

                    if (!TryConsume(','))
                    {
                        Fail("expected ',' or ']'");
                    }
                }
            }

            private string ParseString()
            {
                _pos++;
                var builder = new StringBuilder();
                while (true)
                {
                    if (AtEnd)
                    {
                        Fail("unterminated string");
                    }

                    char c = _text[_pos++];
                    if (c == '"')
                    {
                        return builder.ToString();
                    }

                    if (c == '\\')
                    {
                        if (AtEnd)
                        {
                            Fail("unterminated escape");
                        }

                        char escape = _text[_pos++];
                        switch (escape)
                        {
                            case '"': builder.Append('"'); break;
                            case '\\': builder.Append('\\'); break;
                            case '/': builder.Append('/'); break;
                            case 'b': builder.Append('\b'); break;
                            case 'f': builder.Append('\f'); break;
                            case 'n': builder.Append('\n'); break;
                            case 'r': builder.Append('\r'); break;
                            case 't': builder.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 > _text.Length)
                                {
                                    Fail("truncated \\u escape");
                                }

                                builder.Append((char)int.Parse(_text.Substring(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                                _pos += 4;
                                break;
                            default:
                                Fail("invalid escape '\\" + escape + "'");
                                break;
                        }
                    }
                    else
                    {
                        builder.Append(c);
                    }
                }
            }

            private JNode ParseNumber()
            {
                int start = _pos;
                if (_text[_pos] == '-')
                {
                    _pos++;
                }

                ConsumeDigits();
                if (_pos < _text.Length && _text[_pos] == '.')
                {
                    _pos++;
                    ConsumeDigits();
                }

                if (_pos < _text.Length && (_text[_pos] == 'e' || _text[_pos] == 'E'))
                {
                    _pos++;
                    if (_pos < _text.Length && (_text[_pos] == '+' || _text[_pos] == '-'))
                    {
                        _pos++;
                    }

                    ConsumeDigits();
                }

                return new JNode(double.Parse(_text.Substring(start, _pos - start), CultureInfo.InvariantCulture));
            }

            private void ConsumeDigits()
            {
                int start = _pos;
                while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                {
                    _pos++;
                }

                if (_pos == start)
                {
                    Fail("expected digit");
                }
            }

            private JNode ParseLiteral(string literal, JNode node)
            {
                if (_pos + literal.Length > _text.Length || _text.Substring(_pos, literal.Length) != literal)
                {
                    Fail("invalid literal");
                }

                _pos += literal.Length;
                return node;
            }

            private bool TryConsume(char expected)
            {
                if (_pos < _text.Length && _text[_pos] == expected)
                {
                    _pos++;
                    return true;
                }

                return false;
            }
        }
    }

    public enum JNodeType
    {
        Object,
        Array,
        String,
        Number,
        Bool,
        Null
    }
}
