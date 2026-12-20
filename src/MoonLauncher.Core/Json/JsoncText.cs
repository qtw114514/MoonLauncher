using System;
using System.Text;

namespace MoonLauncher.Core.Json
{
    public static class JsoncText
    {
        public static string Normalize(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException("text");
            }

            string withoutComments = StripComments(text);
            return StripTrailingCommas(withoutComments);
        }

        private static string StripComments(string text)
        {
            var builder = new StringBuilder(text.Length);
            bool inString = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    builder.Append(c);
                    if (c == '\\' && i + 1 < text.Length)
                    {
                        builder.Append(text[++i]);
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }

                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                    builder.Append(c);
                    continue;
                }

                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    i += 2;
                    while (i < text.Length && text[i] != '\r' && text[i] != '\n')
                    {
                        i++;
                    }

                    if (i < text.Length)
                    {
                        builder.Append(text[i]);
                    }

                    continue;
                }

                if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    i += 2;
                    while (i < text.Length)
                    {
                        if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '/')
                        {
                            i++;
                            break;
                        }

                        if (text[i] == '\r' || text[i] == '\n')
                        {
                            builder.Append(text[i]);
                        }

                        i++;
                    }

                    continue;
                }

                builder.Append(c);
            }

            return builder.ToString();
        }

        private static string StripTrailingCommas(string text)
        {
            var builder = new StringBuilder(text.Length);
            bool inString = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    builder.Append(c);
                    if (c == '\\' && i + 1 < text.Length)
                    {
                        builder.Append(text[++i]);
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }

                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                    builder.Append(c);
                    continue;
                }

                if (c == ',')
                {
                    int next = i + 1;
                    while (next < text.Length && char.IsWhiteSpace(text[next]))
                    {
                        next++;
                    }

                    if (next < text.Length && (text[next] == '}' || text[next] == ']'))
                    {
                        continue;
                    }
                }

                builder.Append(c);
            }

            return builder.ToString();
        }
    }
}
