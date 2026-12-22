using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Content
{
    // mcmod.cn 没有官方 API，简介靠解析页面 HTML。页面结构一变这里就取不到，属已知脆弱点；
    // 两步都做成 best-effort：任何失败返回 null，不抛错，UI 降级为无简介
    public sealed class McmodIntro
    {
        private const string SearchBase = "https://search.mcmod.cn/s?key=";
        private const string ClassBase = "https://www.mcmod.cn/class/";

        private readonly IHttpClient _http;

        public McmodIntro(IHttpClient http)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
        }

        // 两步：站内搜出 class id，再取条目页简介
        public async Task<McmodIntroText> FetchAsync(string name, CancellationToken cancellationToken)
        {
            string classId = await SearchClassIdAsync(name, cancellationToken).ConfigureAwait(false);
            if (classId == null)
            {
                return null;
            }

            return await FetchByClassIdAsync(classId, cancellationToken).ConfigureAwait(false);
        }

        public async Task<string> FetchChineseNameAsync(string name, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string html = await _http.GetStringAsync(SearchBase + Uri.EscapeDataString(name.Trim()), cancellationToken).ConfigureAwait(false);
                string matchedTitle;
                string classId = FindClassId(html, name, out matchedTitle);
                if (classId == null)
                {
                    return null;
                }
                return ExtractChineseTitle(matchedTitle);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                Log.Warn("mcmod chinese name failed for " + name + ": " + ex.Message);
                return null;
            }
        }

        public static string ExtractChineseTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return null;
            }

            var stripped = new StringBuilder(title.Length);
            string parenChinese = null;
            int i = 0;
            while (i < title.Length)
            {
                char c = title[i];
                if (c == '(' || c == '（')
                {
                    char closeChar = c == '(' ? ')' : '）';
                    int close = title.IndexOf(closeChar, i + 1);
                    if (close > i + 1)
                    {
                        string inner = title.Substring(i + 1, close - i - 1);
                        if (HasChinese(inner) && parenChinese == null)
                        {
                            parenChinese = inner.Trim();
                        }
                        i = close + 1;
                        continue;
                    }
                }
                stripped.Append(c);
                i++;
            }

            string candidate = CleanNameTail(stripped.ToString());
            if (HasChinese(candidate))
            {
                return candidate;
            }
            if (parenChinese != null && HasChinese(parenChinese))
            {
                return CleanNameTail(parenChinese);
            }
            return null;
        }

        private static string CleanNameTail(string value)
        {
            string text = value.Trim();
            string[] separators = { " - ", " — ", " – ", " / ", " | ", "｜" };
            foreach (string sep in separators)
            {
                int at = text.IndexOf(sep, StringComparison.Ordinal);
                if (at > 0)
                {
                    string head = text.Substring(0, at).Trim();
                    string tail = text.Substring(at + sep.Length).Trim();
                    if (HasChinese(head) && !HasChinese(tail))
                    {
                        return head.Trim(' ', '-', '—', '–', '·', '|', '/', '（', '(');
                    }
                }
            }
            return text.Trim(' ', '-', '—', '–', '·', '|', '/', '（', '(', '）', ')');
        }

        private static bool HasChinese(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }
            foreach (char c in value)
            {
                if (c >= '一' && c <= '鿿')
                {
                    return true;
                }
            }
            return false;
        }

        public async Task<string> SearchClassIdAsync(string name, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string html = await _http.GetStringAsync(SearchBase + Uri.EscapeDataString(name.Trim()), cancellationToken).ConfigureAwait(false);
                return ExtractClassId(html, name);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                Log.Warn("mcmod search failed for " + name + ": " + ex.Message);
                return null;
            }
        }

        public async Task<McmodIntroText> FetchByClassIdAsync(string classId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(classId))
            {
                return null;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string url = ClassBase + Uri.EscapeDataString(classId.Trim()) + ".html";
                string html = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
                string text = ExtractIntro(html);
                if (string.IsNullOrEmpty(text))
                {
                    return null;
                }

                return new McmodIntroText { Text = text, Url = url };
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                Log.Warn("mcmod intro failed for class " + classId + ": " + ex.Message);
                return null;
            }
        }

        // 无名称时保留首条结果；按名称查询时必须能匹配链接标题
        public static string ExtractClassId(string searchHtml)
        {
            string ignored;
            return FindClassId(searchHtml, null, out ignored);
        }

        public static string ExtractClassId(string searchHtml, string name)
        {
            string ignored;
            return FindClassId(searchHtml, name, out ignored);
        }

        private static string FindClassId(string searchHtml, string name, out string matchedTitle)
        {
            matchedTitle = null;
            if (string.IsNullOrEmpty(searchHtml))
            {
                return null;
            }

            string normalizedName = NormalizeTitle(name);
            string bestId = null;
            int bestScore = int.MaxValue;
            int bestLength = int.MaxValue;
            const string marker = "mcmod.cn/class/";
            int start = searchHtml.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            while (start >= 0)
            {
                int i = start + marker.Length;
                int digits = i;
                while (i < searchHtml.Length && char.IsDigit(searchHtml[i]))
                {
                    i++;
                }

                if (i > digits && i + 5 <= searchHtml.Length
                    && string.Compare(searchHtml, i, ".html", 0, 5, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    string id = searchHtml.Substring(digits, i - digits);
                    if (name == null)
                    {
                        return id;
                    }

                    string title = ReadAnchorTitle(searchHtml, start, i + 5);
                    string normalizedTitle = NormalizeTitle(title);
                    if (normalizedName.Length > 0 && normalizedTitle.Length > 0)
                    {
                        int score = normalizedTitle == normalizedName
                            ? 0
                            : normalizedTitle.Contains(normalizedName) ? 1 : -1;
                        if (score >= 0 && (score < bestScore || (score == bestScore && normalizedTitle.Length < bestLength)))
                        {
                            bestId = id;
                            matchedTitle = title;
                            bestScore = score;
                            bestLength = normalizedTitle.Length;
                        }
                    }
                }

                start = searchHtml.IndexOf(marker, start + marker.Length, StringComparison.OrdinalIgnoreCase);
            }

            return bestId;
        }

        private static string ReadAnchorTitle(string html, int linkAt, int linkEnd)
        {
            int open = html.LastIndexOf("<a", linkAt, StringComparison.OrdinalIgnoreCase);
            int close = html.IndexOf("</a>", linkEnd, StringComparison.OrdinalIgnoreCase);
            int titleStart = open < 0 ? -1 : html.IndexOf('>', open);
            if (titleStart < 0 || close < 0 || titleStart >= close)
            {
                return null;
            }

            return DecodeEntities(StripTags(html.Substring(titleStart + 1, close - titleStart - 1)));
        }

        private static string NormalizeTitle(string value)
        {
            if (value == null)
            {
                return string.Empty;
            }

            var result = new StringBuilder(value.Length);
            foreach (char c in value.Trim())
            {
                if (char.IsLetterOrDigit(c))
                {
                    result.Append(char.ToLowerInvariant(c));
                }
            }

            return result.ToString();
        }

        // 优先 meta description，其次 class="intro" 区块；剥离标签、解码实体
        public static string ExtractIntro(string classHtml)
        {
            if (string.IsNullOrEmpty(classHtml))
            {
                return null;
            }

            string text = ExtractMetaDescription(classHtml);
            if (string.IsNullOrEmpty(text))
            {
                string block = ExtractTagBlock(classHtml, "intro");
                if (!string.IsNullOrEmpty(block))
                {
                    text = StripTags(block);
                }
            }

            text = DecodeEntities(text);
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            // mcmod 的 description 统一后缀不是简介内容
            int cut = text.IndexOf("，我的世界MOD百科", StringComparison.Ordinal);
            if (cut >= 0)
            {
                text = text.Substring(0, cut);
            }

            text = text.Trim();
            return text.Length == 0 ? null : text;
        }

        private static string ExtractMetaDescription(string html)
        {
            const string marker = "name=\"description\"";
            int at = html.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                return null;
            }

            int contentAt = html.IndexOf("content=\"", at + marker.Length, StringComparison.OrdinalIgnoreCase);
            if (contentAt < 0)
            {
                return null;
            }

            int valueStart = contentAt + "content=\"".Length;
            int valueEnd = html.IndexOf('"', valueStart);
            if (valueEnd < 0)
            {
                return null;
            }

            return html.Substring(valueStart, valueEnd - valueStart);
        }

        private static string ExtractTagBlock(string html, string className)
        {
            string marker = "class=\"" + className + "\"";
            int at = html.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                return null;
            }

            int start = html.IndexOf('>', at + marker.Length);
            if (start < 0)
            {
                return null;
            }

            start++;

            // 按 div 开闭计数找区块结尾；区块里嵌套别的 div 也常见
            int depth = 1;
            int i = start;
            while (i < html.Length && depth > 0)
            {
                int nextOpen = html.IndexOf("<div", i, StringComparison.OrdinalIgnoreCase);
                int nextClose = html.IndexOf("</div>", i, StringComparison.OrdinalIgnoreCase);
                if (nextClose < 0)
                {
                    break;
                }

                if (nextOpen >= 0 && nextOpen < nextClose)
                {
                    depth++;
                    i = nextOpen + 4;
                }
                else
                {
                    depth--;
                    i = nextClose + 6;
                }
            }

            return html.Substring(start, Math.Max(0, i - start - (depth == 0 ? 6 : 0)));
        }

        private static string StripTags(string html)
        {
            var builder = new StringBuilder(html.Length);
            int i = 0;
            while (i < html.Length)
            {
                int open = html.IndexOf('<', i);
                if (open < 0)
                {
                    builder.Append(html, i, html.Length - i);
                    break;
                }

                builder.Append(html, i, open - i);
                int close = html.IndexOf('>', open);
                i = close < 0 ? html.Length : close + 1;
            }

            return CollapseSpaces(builder.ToString());
        }

        private static string DecodeEntities(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            return text
                .Replace("&quot;", "\"")
                .Replace("&#39;", "'")
                .Replace("&lt;", "<")
                .Replace("&gt;", ">")
                .Replace("&nbsp;", " ")
                .Replace("&amp;", "&");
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
