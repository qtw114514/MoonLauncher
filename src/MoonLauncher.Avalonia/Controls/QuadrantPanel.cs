using System;
using Avalonia;
using Avalonia.Controls;

namespace MoonLauncher.Avalonia.Controls
{
    public sealed class QuadrantPanel : Panel
    {
        public QuadrantPanel()
        {
            ClipToBounds = true;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            int count = Children.Count;
            if (count == 0)
            {
                return new Size(0, 0);
            }

            double childHeight = double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height / count;
            var childConstraint = new Size(availableSize.Width, childHeight);
            double maxWidth = 0;
            double totalHeight = 0;
            for (int i = 0; i < count; i++)
            {
                Children[i].Measure(childConstraint);
                maxWidth = Math.Max(maxWidth, Children[i].DesiredSize.Width);
                totalHeight += Children[i].DesiredSize.Height;
            }

            double width = double.IsInfinity(availableSize.Width) ? maxWidth : availableSize.Width;
            double height = double.IsInfinity(availableSize.Height) ? totalHeight : availableSize.Height;
            return new Size(width, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            int count = Children.Count;
            if (count == 0)
            {
                return finalSize;
            }

            double slotHeight = finalSize.Height / count;
            for (int i = 0; i < count; i++)
            {
                Children[i].MaxWidth = finalSize.Width;
                Children[i].MaxHeight = slotHeight;
                Children[i].Arrange(new Rect(0, i * slotHeight, finalSize.Width, slotHeight));
            }

            return finalSize;
        }
    }
}
