using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Content
{
    // 词表来源：MC 百科公开条目与社区通用俗称，人工整理，见 zh-search-terms.json 头部说明
    public static class ZhSearch
    {
        private const string ResourceName = "MoonLauncher.Core.Content.zh-search-terms.json";

        private static readonly object Gate = new object();
        private static Dictionary<string, string> _terms;

        public static bool ContainsCjk(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            foreach (char c in text)
            {
                if (IsCjk(c))
                {
                    return true;
                }
            }

            return false;
        }

        // 无命中时返回原文，调用方按 0 结果提示用户换搜索词
        public static string Translate(string query)
        {
            return Translate(query, null);
        }

        // terms 为空则读嵌入词表；注入词表用于单测
        public static string Translate(string query, IDictionary<string, string> terms)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return query;
            }

            if (terms == null)
            {
                terms = LoadTerms();
            }

            string trimmed = query.Trim();
            string whole;
            if (terms.TryGetValue(trimmed, out whole))
            {
                return whole;
            }

            if (!ContainsCjk(trimmed))
            {
                return trimmed;
            }

            var keys = new List<KeyValuePair<string, string>>(terms);
            keys.Sort((a, b) => b.Key.Length - a.Key.Length);

            var builder = new StringBuilder();
            bool matched = false;
            int i = 0;
            while (i < trimmed.Length)
            {
                char c = trimmed[i];
                if (!IsCjk(c))
                {
                    builder.Append(c);
                    i++;
                    continue;
                }

                string replacement = null;
                int consumed = 0;
                foreach (KeyValuePair<string, string> pair in keys)
                {
                    if (string.CompareOrdinal(trimmed, i, pair.Key, 0, pair.Key.Length) == 0)
                    {
                        replacement = pair.Value;
                        consumed = pair.Key.Length;
                        break;
                    }
                }

                if (replacement == null)
                {
                    i++;
                    continue;
                }

                builder.Append(' ').Append(replacement).Append(' ');
                matched = true;
                i += consumed;
            }

            if (!matched)
            {
                return trimmed;
            }

            return CollapseSpaces(builder.ToString());
        }

        public static Dictionary<string, string> LoadTerms()
        {
            lock (Gate)
            {
                if (_terms != null)
                {
                    return _terms;
                }

                var terms = new Dictionary<string, string>(StringComparer.Ordinal);
                try
                {
                    Assembly assembly = typeof(ZhSearch).Assembly;
                    using (Stream stream = assembly.GetManifestResourceStream(ResourceName))
                    {
                        if (stream != null)
                        {
                            using (var reader = new StreamReader(stream))
                            {
                                JNode root = JNode.Parse(reader.ReadToEnd());
                                JNode list = root == null ? null : root["terms"];
                                if (list != null && list.Type == JNodeType.Object)
                                {
                                    foreach (var pair in list.Properties())
                                    {
                                        if (pair.Value != null && pair.Value.Type == JNodeType.String)
                                        {
                                            terms[pair.Key.Trim()] = pair.Value.AsString().Trim();
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("load zh search terms failed: " + ex.Message);
                }

                _terms = terms;
                return _terms;
            }
        }

        private static bool IsCjk(char c)
        {
            return (c >= '一' && c <= '鿿')
                || (c >= '㐀' && c <= '䶿')
                || (c >= '豈' && c <= '﫿')
                || (c >= '぀' && c <= 'ヿ')
                || (c >= '　' && c <= '〿')
                || (c >= '＀' && c <= '￯')
                || char.IsSurrogate(c);
        }

        private static string CollapseSpaces(string text)
        {
            var builder = new StringBuilder(text.Length);
            bool pendingSpace = false;
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c))
                {
                    pendingSpace = builder.Length > 0;
                    continue;
                }

                if (pendingSpace)
                {
                    builder.Append(' ');
                    pendingSpace = false;
                }

                builder.Append(c);
            }

            return builder.ToString();
        }
    }
}
