using System.Collections.Generic;
using System.Text;

namespace MoonLauncher.Core.Content
{
    // 只够读 mods.toml 的 [[mods]] 段：注释、字符串值（含三引号）、行尾续行都不需要
    internal static class ModsTomlReader
    {
        internal static Dictionary<string, string> ReadModTable(string text)
        {
            if (text == null)
            {
                return null;
            }

            bool inMods = false;
            var values = new Dictionary<string, string>();
            foreach (string rawLine in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                if (line.StartsWith("[", System.StringComparison.Ordinal))
                {
                    inMods = line.StartsWith("[[mods]]", System.StringComparison.Ordinal)
                        || line.StartsWith("[mods]", System.StringComparison.Ordinal);
                    continue;
                }

                if (!inMods)
                {
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, eq).Trim().Trim('"', '\'');
                string value = ReadValue(line.Substring(eq + 1).TrimStart());
                if (key.Length > 0 && !values.ContainsKey(key))
                {
                    values[key] = value;
                }
            }

            return values;
        }

        private static string ReadValue(string raw)
        {
            if (raw.Length == 0)
            {
                return string.Empty;
            }

            if (raw.StartsWith("\"\"\"", System.StringComparison.Ordinal))
            {
                int end = raw.IndexOf("\"\"\"", 3, System.StringComparison.Ordinal);
                return (end < 0 ? raw.Substring(3) : raw.Substring(3, end - 3)).Trim();
            }

            if (raw[0] == '"')
            {
                var builder = new StringBuilder();
                int i = 1;
                while (i < raw.Length && raw[i] != '"')
                {
                    if (raw[i] == '\\' && i + 1 < raw.Length)
                    {
                        i++;
                    }

                    builder.Append(raw[i]);
                    i++;
                }

                return builder.ToString();
            }

            if (raw[0] == '\'')
            {
                int end = raw.IndexOf('\'', 1);
                return end < 0 ? raw.Substring(1) : raw.Substring(1, end - 1);
            }

            int comment = raw.IndexOf('#');
            return (comment < 0 ? raw : raw.Substring(0, comment)).Trim();
        }
    }
}
