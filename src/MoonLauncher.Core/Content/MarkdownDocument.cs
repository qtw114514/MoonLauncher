using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MoonLauncher.Core.Content
{
    public enum MarkdownBlockKind
    {
        Heading,
        Paragraph,
        BulletList,
        OrderedList,
        Blockquote,
        CodeBlock,
        HorizontalRule,
        Table,
    }

    public enum MarkdownInlineKind
    {
        Text,
        Bold,
        Italic,
        BoldItalic,
        Strikethrough,
        Code,
        Link,
    }

    public sealed class MarkdownInline
    {
        public MarkdownInlineKind Kind { get; set; }
        public string Text { get; set; }
        public string Url { get; set; }
    }

    public sealed class MarkdownBlock
    {
        public MarkdownBlockKind Kind { get; set; }
        public int HeadingLevel { get; set; }
        public int OrderedStart { get; set; }
        public string Code { get; set; }
        public List<MarkdownInline> Inlines { get; set; }
        public List<List<MarkdownInline>> ListItems { get; set; }
        public List<List<List<MarkdownInline>>> TableRows { get; set; }
    }

    public sealed class MarkdownDocument
    {
        public List<MarkdownBlock> Blocks { get; private set; }

        public MarkdownDocument(List<MarkdownBlock> blocks)
        {
            Blocks = blocks ?? new List<MarkdownBlock>();
        }
    }

    public static class MarkdownParser
    {
        private static readonly Regex HtmlHiddenBlockRegex = new Regex(
            @"<(script|style)\b[^>]*>[\s\S]*?</\1>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlPreCodeRegex = new Regex(
            @"<pre\b[^>]*>\s*(?:<code\b[^>]*>)?([\s\S]*?)(?:</code>)?\s*</pre>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlHeadingRegex = new Regex(
            @"<h([1-6])\b[^>]*>([\s\S]*?)</h\1>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlLinkRegex = new Regex(
            @"<a\b[^>]*href\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))[^>]*>([\s\S]*?)</a>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlStrongRegex = new Regex(
            @"<(strong|b)\b[^>]*>([\s\S]*?)</\1>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlEmRegex = new Regex(
            @"<(em|i)\b[^>]*>([\s\S]*?)</\1>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlDelRegex = new Regex(
            @"<(del|s|strike)\b[^>]*>([\s\S]*?)</\1>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlInlineCodeRegex = new Regex(
            @"<code\b[^>]*>([\s\S]*?)</code>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlListItemRegex = new Regex(
            @"<li\b[^>]*>([\s\S]*?)</li>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlBlockquoteRegex = new Regex(
            @"<blockquote\b[^>]*>([\s\S]*?)</blockquote>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlImgAltRegex = new Regex(
            @"<img\b[^>]*alt\s*=\s*(?:""([^""]*)""|'([^']*)')[^>]*/?>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlImgRegex = new Regex(
            @"<img\b[^>]*/?>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlHrRegex = new Regex(
            @"<hr\b[^>]*/?>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlBrRegex = new Regex(
            @"<br\b[^>]*/?>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlBlockBreakRegex = new Regex(
            @"</?(?:p|div|section|article|header|footer|ul|ol|table|thead|tbody|tr|details|summary)\b[^>]*>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlCellSepRegex = new Regex(
            @"</t[dh]\s*>\s*<t[dh]\b[^>]*>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlAnyTagRegex = new Regex(
            @"</?[a-zA-Z][^>]*>",
            RegexOptions.Compiled);

        private static readonly Regex HtmlCommentRegex = new Regex(
            @"<!--[\s\S]*?-->",
            RegexOptions.Compiled);

        private static readonly Regex NumericEntityRegex = new Regex(
            @"&#(?:x([0-9a-fA-F]+)|([0-9]+));",
            RegexOptions.Compiled);

        public static MarkdownDocument Parse(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                return new MarkdownDocument(new List<MarkdownBlock>());
            }

            string normalized = source.Replace("\r\n", "\n").Replace("\r", "\n");
            normalized = NormalizeOutsideFences(normalized);
            string[] lines = normalized.Split('\n');
            var blocks = new List<MarkdownBlock>();

            int i = 0;
            while (i < lines.Length)
            {
                string line = lines[i];
                string trimmed = line.Trim();

                if (trimmed.Length == 0)
                {
                    i++;
                    continue;
                }

                string fence = MatchFenceStart(trimmed);
                if (fence != null)
                {
                    var codeBuilder = new StringBuilder();
                    i++;
                    while (i < lines.Length && !IsFenceEnd(lines[i].Trim(), fence))
                    {
                        if (codeBuilder.Length > 0)
                        {
                            codeBuilder.Append('\n');
                        }

                        codeBuilder.Append(lines[i]);
                        i++;
                    }

                    if (i < lines.Length)
                    {
                        i++;
                    }

                    blocks.Add(new MarkdownBlock
                    {
                        Kind = MarkdownBlockKind.CodeBlock,
                        Code = codeBuilder.ToString(),
                    });
                    continue;
                }

                int headingLevel;
                string headingText;
                if (TryParseAtxHeading(trimmed, out headingLevel, out headingText))
                {
                    List<MarkdownInline> inlines = ParseInlines(headingText);
                    if (inlines.Count > 0)
                    {
                        blocks.Add(new MarkdownBlock
                        {
                            Kind = MarkdownBlockKind.Heading,
                            HeadingLevel = headingLevel,
                            Inlines = inlines,
                        });
                    }

                    i++;
                    continue;
                }

                if (IsHorizontalRule(trimmed))
                {
                    blocks.Add(new MarkdownBlock { Kind = MarkdownBlockKind.HorizontalRule });
                    i++;
                    continue;
                }

                if (i + 1 < lines.Length && IsTableHeader(lines[i], lines[i + 1]))
                {
                    var rows = new List<List<List<MarkdownInline>>>();
                    rows.Add(ParseTableRow(lines[i]));
                    i += 2;
                    while (i < lines.Length && LooksLikeTableRow(lines[i]))
                    {
                        rows.Add(ParseTableRow(lines[i]));
                        i++;
                    }

                    blocks.Add(new MarkdownBlock
                    {
                        Kind = MarkdownBlockKind.Table,
                        TableRows = rows,
                    });
                    continue;
                }

                if (trimmed.StartsWith(">", StringComparison.Ordinal))
                {
                    var quoteLines = new List<string>();
                    while (i < lines.Length && lines[i].Trim().StartsWith(">", StringComparison.Ordinal))
                    {
                        string q = lines[i].Trim().Substring(1);
                        if (q.StartsWith(" ", StringComparison.Ordinal))
                        {
                            q = q.Substring(1);
                        }

                        quoteLines.Add(q);
                        i++;
                    }

                    string quoteText = JoinLines(quoteLines);
                    List<MarkdownInline> quoteInlines = ParseInlines(quoteText);
                    if (quoteInlines.Count > 0)
                    {
                        blocks.Add(new MarkdownBlock
                        {
                            Kind = MarkdownBlockKind.Blockquote,
                            Inlines = quoteInlines,
                        });
                    }

                    continue;
                }

                string bulletText;
                if (TryParseBulletItem(line, out bulletText))
                {
                    var items = new List<List<MarkdownInline>>();
                    while (i < lines.Length && TryParseBulletItem(lines[i], out bulletText))
                    {
                        List<MarkdownInline> parsed = ParseInlines(bulletText);
                        if (parsed.Count > 0)
                        {
                            items.Add(parsed);
                        }

                        i++;
                    }

                    if (items.Count > 0)
                    {
                        blocks.Add(new MarkdownBlock
                        {
                            Kind = MarkdownBlockKind.BulletList,
                            ListItems = items,
                        });
                    }

                    continue;
                }

                int orderedNumber;
                string orderedText;
                if (TryParseOrderedItem(line, out orderedNumber, out orderedText))
                {
                    int start = orderedNumber;
                    var items = new List<List<MarkdownInline>>();
                    while (i < lines.Length && TryParseOrderedItem(lines[i], out orderedNumber, out orderedText))
                    {
                        List<MarkdownInline> parsed = ParseInlines(orderedText);
                        if (parsed.Count > 0)
                        {
                            items.Add(parsed);
                        }

                        i++;
                    }

                    if (items.Count > 0)
                    {
                        blocks.Add(new MarkdownBlock
                        {
                            Kind = MarkdownBlockKind.OrderedList,
                            OrderedStart = start,
                            ListItems = items,
                        });
                    }

                    continue;
                }

                int setextLevel;
                if (i + 1 < lines.Length && IsSetextUnderline(lines[i + 1].Trim(), out setextLevel))
                {
                    List<MarkdownInline> inlines = ParseInlines(trimmed);
                    if (inlines.Count > 0)
                    {
                        blocks.Add(new MarkdownBlock
                        {
                            Kind = MarkdownBlockKind.Heading,
                            HeadingLevel = setextLevel,
                            Inlines = inlines,
                        });
                    }

                    i += 2;
                    continue;
                }

                var paragraphLines = new List<string>();
                while (i < lines.Length)
                {
                    string current = lines[i];
                    string currentTrimmed = current.Trim();
                    if (currentTrimmed.Length == 0)
                    {
                        break;
                    }

                    if (paragraphLines.Count > 0 && IsBlockStart(lines, i))
                    {
                        break;
                    }

                    paragraphLines.Add(currentTrimmed);
                    i++;
                }

                string paragraphText = JoinLines(paragraphLines);
                List<MarkdownInline> paragraphInlines = ParseInlines(paragraphText);
                if (paragraphInlines.Count > 0)
                {
                    blocks.Add(new MarkdownBlock
                    {
                        Kind = MarkdownBlockKind.Paragraph,
                        Inlines = paragraphInlines,
                    });
                }
            }

            return new MarkdownDocument(blocks);
        }

        private static string NormalizeOutsideFences(string text)
        {
            if (text.IndexOf('<') < 0 && text.IndexOf('&') < 0)
            {
                return text;
            }

            string[] lines = text.Split('\n');
            var result = new StringBuilder(text.Length);
            var buffer = new StringBuilder();
            string activeFence = null;

            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (activeFence == null)
                {
                    string fence = MatchFenceStart(trimmed);
                    if (fence != null)
                    {
                        if (buffer.Length > 0)
                        {
                            result.Append(NormalizeHtmlChunk(buffer.ToString()));
                            buffer.Clear();
                        }

                        activeFence = fence;
                        result.Append(lines[i]).Append('\n');
                    }
                    else
                    {
                        buffer.Append(lines[i]).Append('\n');
                    }
                }
                else
                {
                    result.Append(lines[i]).Append('\n');
                    if (IsFenceEnd(trimmed, activeFence))
                    {
                        activeFence = null;
                    }
                }
            }

            if (buffer.Length > 0)
            {
                result.Append(NormalizeHtmlChunk(buffer.ToString()));
            }

            return result.ToString();
        }

        private static string NormalizeHtmlChunk(string chunk)
        {
            string s = HtmlCommentRegex.Replace(chunk, string.Empty);
            s = HtmlHiddenBlockRegex.Replace(s, string.Empty);

            s = HtmlPreCodeRegex.Replace(s, m =>
            {
                string code = DecodeHtmlEntities(HtmlAnyTagRegex.Replace(m.Groups[1].Value, string.Empty));
                return "\n```\n" + code.Trim('\n') + "\n```\n";
            });

            s = HtmlHeadingRegex.Replace(s, m =>
            {
                int level = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                string inner = StripInlineHtml(m.Groups[2].Value).Trim();
                return inner.Length == 0 ? "\n" : "\n" + new string('#', level) + " " + inner + "\n\n";
            });

            s = HtmlBlockquoteRegex.Replace(s, m =>
            {
                string inner = NormalizeHtmlChunk(m.Groups[1].Value).Trim();
                if (inner.Length == 0)
                {
                    return "\n";
                }

                string[] quoteLines = inner.Split('\n');
                var sb = new StringBuilder("\n");
                for (int i = 0; i < quoteLines.Length; i++)
                {
                    if (quoteLines[i].Trim().Length > 0)
                    {
                        sb.Append("> ").Append(quoteLines[i].Trim()).Append('\n');
                    }
                }

                sb.Append('\n');
                return sb.ToString();
            });

            s = HtmlLinkRegex.Replace(s, m =>
            {
                string href = m.Groups[1].Success ? m.Groups[1].Value
                    : m.Groups[2].Success ? m.Groups[2].Value
                    : m.Groups[3].Value;
                string rawInner = m.Groups[4].Value;
                string label = HtmlAnyTagRegex.Replace(rawInner, string.Empty).Trim();
                if (label.Length == 0)
                {
                    Match imgAlt = HtmlImgAltRegex.Match(rawInner);
                    if (imgAlt.Success)
                    {
                        label = (imgAlt.Groups[1].Success ? imgAlt.Groups[1].Value : imgAlt.Groups[2].Value).Trim();
                    }
                }

                if (label.Length == 0)
                {
                    return string.Empty;
                }

                return "[" + label + "](" + href.Trim() + ")";
            });

            s = HtmlStrongRegex.Replace(s, m =>
            {
                string inner = m.Groups[2].Value.Trim();
                return inner.Length == 0 ? string.Empty : "**" + inner + "**";
            });

            s = HtmlEmRegex.Replace(s, m =>
            {
                string inner = m.Groups[2].Value.Trim();
                return inner.Length == 0 ? string.Empty : "*" + inner + "*";
            });

            s = HtmlDelRegex.Replace(s, m =>
            {
                string inner = m.Groups[2].Value.Trim();
                return inner.Length == 0 ? string.Empty : "~~" + inner + "~~";
            });

            s = HtmlInlineCodeRegex.Replace(s, m =>
            {
                string inner = m.Groups[1].Value.Trim();
                return inner.Length == 0 ? string.Empty : "`" + inner + "`";
            });

            s = HtmlListItemRegex.Replace(s, m =>
            {
                string inner = StripInlineHtml(m.Groups[1].Value).Trim();
                return inner.Length == 0 ? string.Empty : "\n- " + inner;
            });

            s = HtmlImgRegex.Replace(s, string.Empty);
            s = HtmlHrRegex.Replace(s, "\n---\n");
            s = HtmlBrRegex.Replace(s, "\n");
            s = HtmlCellSepRegex.Replace(s, " | ");
            s = HtmlBlockBreakRegex.Replace(s, "\n\n");
            s = HtmlAnyTagRegex.Replace(s, string.Empty);
            s = DecodeHtmlEntities(s);
            return s;
        }

        private static string StripInlineHtml(string text)
        {
            string s = HtmlBrRegex.Replace(text, " ");
            s = HtmlImgRegex.Replace(s, string.Empty);
            s = HtmlAnyTagRegex.Replace(s, string.Empty);
            return DecodeHtmlEntities(s);
        }

        private static string DecodeHtmlEntities(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('&') < 0)
            {
                return text;
            }

            string decoded = text
                .Replace("&nbsp;", " ")
                .Replace("&quot;", "\"")
                .Replace("&apos;", "'")
                .Replace("&#39;", "'")
                .Replace("&lt;", "<")
                .Replace("&gt;", ">")
                .Replace("&amp;", "&");

            if (decoded.IndexOf("&#", StringComparison.Ordinal) >= 0)
            {
                decoded = NumericEntityRegex.Replace(decoded, m =>
                {
                    int codePoint;
                    bool ok = m.Groups[1].Success
                        ? int.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out codePoint)
                        : int.TryParse(m.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out codePoint);
                    if (!ok || codePoint <= 0 || codePoint > 0x10FFFF || (codePoint >= 0xD800 && codePoint <= 0xDFFF))
                    {
                        return m.Value;
                    }

                    return char.ConvertFromUtf32(codePoint);
                });
            }

            return decoded;
        }

        private static bool IsBlockStart(string[] lines, int index)
        {
            string line = lines[index];
            string trimmed = line.Trim();
            if (MatchFenceStart(trimmed) != null || IsHorizontalRule(trimmed))
            {
                return true;
            }

            int level;
            string headingText;
            if (TryParseAtxHeading(trimmed, out level, out headingText))
            {
                return true;
            }

            if (trimmed.StartsWith(">", StringComparison.Ordinal))
            {
                return true;
            }

            string item;
            if (TryParseBulletItem(line, out item))
            {
                return true;
            }

            int num;
            if (TryParseOrderedItem(line, out num, out item))
            {
                return true;
            }

            if (index + 1 < lines.Length && IsTableHeader(lines[index], lines[index + 1]))
            {
                return true;
            }

            return false;
        }

        private static string MatchFenceStart(string trimmed)
        {
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                return "```";
            }

            if (trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                return "~~~";
            }

            return null;
        }

        private static bool IsFenceEnd(string trimmed, string fence)
        {
            if (!trimmed.StartsWith(fence, StringComparison.Ordinal))
            {
                return false;
            }

            char ch = fence[0];
            for (int i = 0; i < trimmed.Length; i++)
            {
                if (trimmed[i] != ch)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryParseAtxHeading(string trimmed, out int level, out string text)
        {
            level = 0;
            text = null;
            int count = 0;
            while (count < trimmed.Length && count < 6 && trimmed[count] == '#')
            {
                count++;
            }

            if (count == 0 || count >= trimmed.Length || trimmed[count] != ' ')
            {
                return false;
            }

            string body = trimmed.Substring(count + 1).Trim();
            int end = body.Length;
            while (end > 0 && body[end - 1] == '#')
            {
                end--;
            }

            if (end < body.Length && (end == 0 || body[end - 1] == ' '))
            {
                body = body.Substring(0, end).Trim();
            }

            level = count;
            text = body;
            return true;
        }

        private static bool IsSetextUnderline(string trimmed, out int level)
        {
            level = 0;
            if (trimmed.Length < 3)
            {
                return false;
            }

            char c = trimmed[0];
            if (c != '=' && c != '-')
            {
                return false;
            }

            for (int i = 1; i < trimmed.Length; i++)
            {
                if (trimmed[i] != c)
                {
                    return false;
                }
            }

            level = c == '=' ? 1 : 2;
            return true;
        }

        private static bool IsHorizontalRule(string trimmed)
        {
            if (trimmed.Length < 3)
            {
                return false;
            }

            char marker = '\0';
            int count = 0;
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (c == ' ' || c == '\t')
                {
                    continue;
                }

                if (c != '-' && c != '*' && c != '_')
                {
                    return false;
                }

                if (marker == '\0')
                {
                    marker = c;
                }
                else if (c != marker)
                {
                    return false;
                }

                count++;
            }

            return count >= 3;
        }

        private static bool TryParseBulletItem(string line, out string text)
        {
            text = null;
            int i = 0;
            while (i < line.Length && i < 4 && line[i] == ' ')
            {
                i++;
            }

            if (i + 1 >= line.Length)
            {
                return false;
            }

            char marker = line[i];
            if ((marker != '-' && marker != '*' && marker != '+') || line[i + 1] != ' ')
            {
                return false;
            }

            text = line.Substring(i + 2).Trim();
            return true;
        }

        private static bool TryParseOrderedItem(string line, out int number, out string text)
        {
            number = 0;
            text = null;
            int i = 0;
            while (i < line.Length && i < 4 && line[i] == ' ')
            {
                i++;
            }

            int start = i;
            while (i < line.Length && line[i] >= '0' && line[i] <= '9')
            {
                i++;
            }

            if (i == start || i + 1 >= line.Length || (line[i] != '.' && line[i] != ')') || line[i + 1] != ' ')
            {
                return false;
            }

            if (!int.TryParse(line.Substring(start, i - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
            {
                return false;
            }

            text = line.Substring(i + 2).Trim();
            return true;
        }

        private static bool IsTableHeader(string headerLine, string separatorLine)
        {
            if (!LooksLikeTableRow(headerLine))
            {
                return false;
            }

            string sep = separatorLine.Trim();
            if (sep.IndexOf('|') < 0 || sep.IndexOf('-') < 0)
            {
                return false;
            }

            for (int i = 0; i < sep.Length; i++)
            {
                char c = sep[i];
                if (c != '|' && c != '-' && c != ':' && c != ' ' && c != '\t')
                {
                    return false;
                }
            }

            return true;
        }

        private static bool LooksLikeTableRow(string line)
        {
            string trimmed = line.Trim();
            return trimmed.Length > 0 && trimmed.IndexOf('|') >= 0;
        }

        private static List<List<MarkdownInline>> ParseTableRow(string line)
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("|", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(1);
            }

            if (trimmed.EndsWith("|", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 1);
            }

            string[] parts = trimmed.Split('|');
            var cells = new List<List<MarkdownInline>>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                cells.Add(ParseInlines(parts[i].Trim()));
            }

            return cells;
        }

        private static string JoinLines(List<string> lines)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Length == 0)
                {
                    continue;
                }

                if (sb.Length > 0)
                {
                    sb.Append(' ');
                }

                sb.Append(lines[i]);
            }

            return sb.ToString();
        }

        public static List<MarkdownInline> ParseInlines(string text)
        {
            var result = new List<MarkdownInline>();
            if (string.IsNullOrEmpty(text))
            {
                return result;
            }

            var plain = new StringBuilder();
            int i = 0;
            int len = text.Length;

            while (i < len)
            {
                char c = text[i];

                if (c == '\\' && i + 1 < len && IsEscapable(text[i + 1]))
                {
                    plain.Append(text[i + 1]);
                    i += 2;
                    continue;
                }

                if (c == '`')
                {
                    int ticks = 1;
                    while (i + ticks < len && text[i + ticks] == '`')
                    {
                        ticks++;
                    }

                    string delimiter = new string('`', ticks);
                    int close = text.IndexOf(delimiter, i + ticks, StringComparison.Ordinal);
                    if (close > i + ticks)
                    {
                        FlushPlain(result, plain);
                        string code = text.Substring(i + ticks, close - (i + ticks)).Trim();
                        if (code.Length > 0)
                        {
                            result.Add(new MarkdownInline { Kind = MarkdownInlineKind.Code, Text = code });
                        }

                        i = close + ticks;
                        continue;
                    }
                }

                if (c == '!' && i + 1 < len && text[i + 1] == '[')
                {
                    int next;
                    string alt;
                    string imgUrl;
                    if (TryParseBracketLink(text, i + 1, out alt, out imgUrl, out next))
                    {
                        i = next;
                        continue;
                    }
                }

                if (c == '[')
                {
                    int next;
                    string label;
                    string url;
                    if (TryParseBracketLink(text, i, out label, out url, out next))
                    {
                        string displayLabel = ResolveLinkLabel(label);
                        if (displayLabel.Length > 0)
                        {
                            FlushPlain(result, plain);
                            if (IsSafeHttpUrl(url))
                            {
                                result.Add(new MarkdownInline
                                {
                                    Kind = MarkdownInlineKind.Link,
                                    Text = displayLabel,
                                    Url = url.Trim(),
                                });
                            }
                            else
                            {
                                plain.Append(displayLabel);
                            }
                        }

                        i = next;
                        continue;
                    }
                }

                if (c == '<')
                {
                    int close = text.IndexOf('>', i + 1);
                    if (close > i + 1)
                    {
                        string candidate = text.Substring(i + 1, close - i - 1).Trim();
                        if (IsSafeHttpUrl(candidate))
                        {
                            FlushPlain(result, plain);
                            result.Add(new MarkdownInline
                            {
                                Kind = MarkdownInlineKind.Link,
                                Text = candidate,
                                Url = candidate,
                            });
                            i = close + 1;
                            continue;
                        }
                    }
                }

                if ((c == '*' || c == '_') && i + 2 < len && text[i + 1] == c && text[i + 2] == c)
                {
                    string marker = new string(c, 3);
                    int close = text.IndexOf(marker, i + 3, StringComparison.Ordinal);
                    if (close > i + 3)
                    {
                        FlushPlain(result, plain);
                        result.Add(new MarkdownInline
                        {
                            Kind = MarkdownInlineKind.BoldItalic,
                            Text = text.Substring(i + 3, close - (i + 3)),
                        });
                        i = close + 3;
                        continue;
                    }
                }

                if ((c == '*' || c == '_') && i + 1 < len && text[i + 1] == c)
                {
                    string marker = new string(c, 2);
                    int close = text.IndexOf(marker, i + 2, StringComparison.Ordinal);
                    if (close > i + 2 && (c == '*' || IsUnderscoreBoundary(text, i, close + 2)))
                    {
                        FlushPlain(result, plain);
                        result.Add(new MarkdownInline
                        {
                            Kind = MarkdownInlineKind.Bold,
                            Text = text.Substring(i + 2, close - (i + 2)),
                        });
                        i = close + 2;
                        continue;
                    }
                }

                if (c == '~' && i + 1 < len && text[i + 1] == '~')
                {
                    int close = text.IndexOf("~~", i + 2, StringComparison.Ordinal);
                    if (close > i + 2)
                    {
                        FlushPlain(result, plain);
                        result.Add(new MarkdownInline
                        {
                            Kind = MarkdownInlineKind.Strikethrough,
                            Text = text.Substring(i + 2, close - (i + 2)),
                        });
                        i = close + 2;
                        continue;
                    }
                }

                if ((c == '*' || c == '_') && i + 1 < len && text[i + 1] != ' ' && text[i + 1] != c)
                {
                    int close = text.IndexOf(c, i + 1);
                    if (close > i + 1 && text[close - 1] != ' ' && (c == '*' || IsUnderscoreBoundary(text, i, close + 1)))
                    {
                        FlushPlain(result, plain);
                        result.Add(new MarkdownInline
                        {
                            Kind = MarkdownInlineKind.Italic,
                            Text = text.Substring(i + 1, close - (i + 1)),
                        });
                        i = close + 1;
                        continue;
                    }
                }

                plain.Append(c);
                i++;
            }

            FlushPlain(result, plain);
            TrimEdgeWhitespace(result);
            return result;
        }

        private static bool TryParseBracketLink(string text, int start, out string label, out string url, out int nextIndex)
        {
            label = null;
            url = null;
            nextIndex = start;

            int depth = 0;
            int closeBracket = -1;
            for (int i = start; i < text.Length; i++)
            {
                if (text[i] == '\\' && i + 1 < text.Length)
                {
                    i++;
                    continue;
                }

                if (text[i] == '[')
                {
                    depth++;
                }
                else if (text[i] == ']')
                {
                    depth--;
                    if (depth == 0)
                    {
                        closeBracket = i;
                        break;
                    }
                }
            }

            if (closeBracket < 0 || closeBracket + 1 >= text.Length || text[closeBracket + 1] != '(')
            {
                return false;
            }

            int parenDepth = 0;
            int closeParen = -1;
            for (int i = closeBracket + 1; i < text.Length; i++)
            {
                if (text[i] == '(')
                {
                    parenDepth++;
                }
                else if (text[i] == ')')
                {
                    parenDepth--;
                    if (parenDepth == 0)
                    {
                        closeParen = i;
                        break;
                    }
                }
            }

            if (closeParen < 0)
            {
                return false;
            }

            label = text.Substring(start + 1, closeBracket - start - 1);
            string rawUrl = text.Substring(closeBracket + 2, closeParen - closeBracket - 2).Trim();
            int space = rawUrl.IndexOf(' ');
            if (space > 0)
            {
                rawUrl = rawUrl.Substring(0, space);
            }

            url = rawUrl.Trim('<', '>');
            nextIndex = closeParen + 1;
            return true;
        }

        private static string ResolveLinkLabel(string rawLabel)
        {
            string trimmed = (rawLabel ?? string.Empty).Trim();
            if (trimmed.StartsWith("![", StringComparison.Ordinal))
            {
                int next;
                string alt;
                string imgUrl;
                if (TryParseBracketLink(trimmed, 1, out alt, out imgUrl, out next))
                {
                    return (alt ?? string.Empty).Trim();
                }
            }

            return trimmed.Replace("**", string.Empty).Replace("__", string.Empty).Trim();
        }

        private static bool IsSafeHttpUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return false;
            }

            Uri parsed;
            return Uri.TryCreate(url.Trim(), UriKind.Absolute, out parsed)
                && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps);
        }

        private static bool IsUnderscoreBoundary(string text, int start, int endExclusive)
        {
            bool leftOk = start == 0 || !char.IsLetterOrDigit(text[start - 1]);
            bool rightOk = endExclusive >= text.Length || !char.IsLetterOrDigit(text[endExclusive]);
            return leftOk && rightOk;
        }

        private static bool IsEscapable(char c)
        {
            return c == '\\' || c == '*' || c == '_' || c == '[' || c == ']'
                || c == '(' || c == ')' || c == '`' || c == '~' || c == '#' || c == '!' || c == '<' || c == '>';
        }

        private static void FlushPlain(List<MarkdownInline> result, StringBuilder plain)
        {
            if (plain.Length == 0)
            {
                return;
            }

            result.Add(new MarkdownInline
            {
                Kind = MarkdownInlineKind.Text,
                Text = plain.ToString(),
            });
            plain.Clear();
        }

        private static void TrimEdgeWhitespace(List<MarkdownInline> result)
        {
            while (result.Count > 0 && result[0].Kind == MarkdownInlineKind.Text)
            {
                string trimmed = result[0].Text.TrimStart();
                if (trimmed.Length == 0)
                {
                    result.RemoveAt(0);
                }
                else
                {
                    result[0].Text = trimmed;
                    break;
                }
            }

            while (result.Count > 0 && result[result.Count - 1].Kind == MarkdownInlineKind.Text)
            {
                int last = result.Count - 1;
                string trimmed = result[last].Text.TrimEnd();
                if (trimmed.Length == 0)
                {
                    result.RemoveAt(last);
                }
                else
                {
                    result[last].Text = trimmed;
                    break;
                }
            }
        }
    }
}
