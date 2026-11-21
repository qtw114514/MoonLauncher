using System.Windows;

namespace MoonLauncher.Wpf.Markup
{
    public static class CornerRadiusAttachment
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.RegisterAttached(
            "Value",
            typeof(CornerRadius),
            typeof(CornerRadiusAttachment),
            new PropertyMetadata(new CornerRadius()));

        public static void SetValue(DependencyObject element, CornerRadius value)
        {
            element.SetValue(ValueProperty, value);
        }

        public static CornerRadius GetValue(DependencyObject element)
        {
            return (CornerRadius)element.GetValue(ValueProperty);
        }
    }
}
