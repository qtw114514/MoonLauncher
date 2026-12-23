using System;
using Avalonia;
using Avalonia.Controls;

namespace MoonLauncher.Avalonia.Controls
{
    public sealed class QuadrantPanel : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            int count = Children.Count;
            if (count == 0)
            {
                return new Size(0, 0);
            }

            var childConstraint = new Size(availableSize.Width, double.PositiveInfinity);
            double maxWidth = 0;
            double totalHeight = 0;
            for (int i = 0; i < count; i++)
            {
                Children[i].Measure(childConstraint);
                maxWidth = Math.Max(maxWidth, Children[i].DesiredSize.Width);
                totalHeight += Children[i].DesiredSize.Height;
            }

            double width = double.IsInfinity(availableSize.Width) ? maxWidth : availableSize.Width;
            double height = double.IsInfinity(availableSize.Height)
                ? totalHeight
                : Math.Max(availableSize.Height, totalHeight);
            return new Size(width, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            int count = Children.Count;
            if (count == 0)
            {
                return finalSize;
            }

            double totalDesiredHeight = 0;
            for (int i = 0; i < count; i++)
            {
                totalDesiredHeight += Children[i].DesiredSize.Height;
            }

            double extraPerChild = finalSize.Height > totalDesiredHeight
                ? (finalSize.Height - totalDesiredHeight) / count
                : 0;
            double y = 0;
            for (int i = 0; i < count; i++)
            {
                double childHeight = Children[i].DesiredSize.Height + extraPerChild;
                Children[i].Arrange(new Rect(0, y, finalSize.Width, childHeight));
                y += childHeight;
            }

            return finalSize;
        }
    }
}
