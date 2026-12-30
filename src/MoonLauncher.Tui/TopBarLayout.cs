using System;
using System.Collections.Generic;

namespace MoonLauncher.Tui
{
    internal sealed class TopBarTabSlot
    {
        public int X { get; set; }

        public int Width { get; set; }

        public bool Visible { get; set; }
    }

    internal sealed class TopBarLayout
    {
        public const int SearchButtonMinContentWidth = 116;
        public const int MinTruncatedTabWidth = 6;

        public bool SearchVisible { get; set; }

        public int SearchX { get; set; }

        public int SearchWidth { get; set; }

        public int TasksX { get; set; }

        public int TasksWidth { get; set; }

        public int ThemeX { get; set; }

        public int ThemeWidth { get; set; }

        public List<TopBarTabSlot> Tabs { get; private set; } = new List<TopBarTabSlot>();

        public static TopBarLayout Compute(
            int contentWidth,
            int brandWidth,
            IList<int> tabWidths,
            int searchWidth,
            int tasksWidth,
            int themeWidth)
        {
            contentWidth = Math.Max(0, contentWidth);
            var layout = new TopBarLayout
            {
                ThemeWidth = Math.Max(1, themeWidth),
                TasksWidth = Math.Max(1, tasksWidth),
                SearchWidth = Math.Max(1, searchWidth),
            };

            layout.ThemeWidth = Math.Min(layout.ThemeWidth, contentWidth);
            layout.ThemeX = Math.Max(0, contentWidth - layout.ThemeWidth);
            layout.TasksWidth = Math.Min(layout.TasksWidth, Math.Max(0, layout.ThemeX - 1));
            layout.TasksX = Math.Max(0, layout.ThemeX - 1 - layout.TasksWidth);
            layout.SearchVisible = contentWidth >= SearchButtonMinContentWidth
                && layout.TasksX - 1 >= layout.SearchWidth;
            if (layout.SearchVisible)
            {
                layout.SearchX = Math.Max(0, layout.TasksX - 1 - layout.SearchWidth);
            }

            int rightLeft = layout.ThemeX;
            if (layout.TasksX < rightLeft)
            {
                rightLeft = layout.TasksX;
            }

            if (layout.SearchVisible && layout.SearchX < rightLeft)
            {
                rightLeft = layout.SearchX;
            }

            int navLimit = rightLeft - 2;
            int x = Math.Max(0, brandWidth) + 2;
            int count = tabWidths == null ? 0 : tabWidths.Count;
            for (int i = 0; i < count; i++)
            {
                int width = Math.Max(1, tabWidths[i]);
                int available = navLimit - x;
                var slot = new TopBarTabSlot();
                if (available >= width)
                {
                    slot.Visible = true;
                    slot.X = x;
                    slot.Width = width;
                }
                else if (available >= MinTruncatedTabWidth)
                {
                    slot.Visible = true;
                    slot.X = x;
                    slot.Width = available;
                }

                layout.Tabs.Add(slot);
                if (!slot.Visible || slot.Width < width)
                {
                    for (int j = i + 1; j < count; j++)
                    {
                        layout.Tabs.Add(new TopBarTabSlot());
                    }

                    break;
                }

                x += width + 1;
            }

            return layout;
        }

        public static int MeasureText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            int width = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    int codePoint = char.ConvertToUtf32(c, text[i + 1]);
                    width += codePoint >= 0x20000 && codePoint <= 0x3FFFD ? 2 : 1;
                    i++;
                    continue;
                }

                width += IsWideCharacter(c) ? 2 : 1;
            }

            return width;
        }

        private static bool IsWideCharacter(char c)
        {
            return c >= 0x1100 && (c <= 0x115F
                || c == 0x2329 || c == 0x232A
                || (c >= 0x2E80 && c <= 0xA4CF && c != 0x303F)
                || (c >= 0xAC00 && c <= 0xD7A3)
                || (c >= 0xF900 && c <= 0xFAFF)
                || (c >= 0xFE30 && c <= 0xFE4F)
                || (c >= 0xFF00 && c <= 0xFF60)
                || (c >= 0xFFE0 && c <= 0xFFE6));
        }
    }
}
