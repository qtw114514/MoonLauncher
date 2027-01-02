using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using MoonLauncher.ViewModels.Ui.Plugins;

namespace MoonLauncher.Wpf.Themes
{
    public sealed class WidgetEffectSurface : FrameworkElement
    {
        public static readonly DependencyProperty EffectDataProperty = DependencyProperty.Register(
            nameof(EffectData),
            typeof(WidgetEffectViewModel),
            typeof(WidgetEffectSurface),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnEffectDataChanged));

        public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
            nameof(CornerRadius),
            typeof(CornerRadius),
            typeof(WidgetEffectSurface),
            new FrameworkPropertyMetadata(new CornerRadius(0), FrameworkPropertyMetadataOptions.AffectsRender));

        private WidgetEffectViewModel _subscribed;

        public WidgetEffectSurface()
        {
            IsHitTestVisible = false;
        }

        public WidgetEffectViewModel EffectData
        {
            get { return (WidgetEffectViewModel)GetValue(EffectDataProperty); }
            set { SetValue(EffectDataProperty, value); }
        }

        public CornerRadius CornerRadius
        {
            get { return (CornerRadius)GetValue(CornerRadiusProperty); }
            set { SetValue(CornerRadiusProperty, value); }
        }

        private static void OnEffectDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            WidgetEffectSurface surface = (WidgetEffectSurface)d;
            if (surface._subscribed != null)
            {
                surface._subscribed.PropertyChanged -= surface.OnEffectPropertyChanged;
                surface._subscribed = null;
            }

            WidgetEffectViewModel next = e.NewValue as WidgetEffectViewModel;
            if (next != null)
            {
                surface._subscribed = next;
                surface._subscribed.PropertyChanged += surface.OnEffectPropertyChanged;
            }

            surface.InvalidateVisual();
        }

        private void OnEffectPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(InvalidateVisual));
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            WidgetEffectViewModel effect = EffectData;
            double width = ActualWidth;
            double height = ActualHeight;
            if (effect == null || width <= 0 || height <= 0)
            {
                return;
            }

            double radius = Math.Max(0, CornerRadius.TopLeft);
            Rect rect = new Rect(0, 0, width, height);

            Color tintColor = Colors.White;
            if (!string.IsNullOrEmpty(effect.TintColor))
            {
                try
                {
                    object parsed = ColorConverter.ConvertFromString(effect.TintColor);
                    if (parsed is Color c)
                    {
                        tintColor = c;
                    }
                }
                catch
                {
                }
            }

            byte tintAlpha = (byte)Math.Max(0, Math.Min(255, (int)(Math.Max(0, Math.Min(1, effect.TintOpacity)) * 185.0)));
            Color fillColor = Color.FromArgb(tintAlpha, tintColor.R, tintColor.G, tintColor.B);
            SolidColorBrush fillBrush = new SolidColorBrush(fillColor);
            drawingContext.DrawRoundedRectangle(fillBrush, null, rect, radius, radius);

            double spec = Math.Max(0, Math.Min(1, effect.SpecularIntensity));
            if (spec > 0.01)
            {
                Point start = new Point(Math.Max(0, Math.Min(1, effect.LightX)), Math.Max(0, Math.Min(1, effect.LightY)));
                Point end = new Point(1.0 - start.X, 1.0 - start.Y);
                byte sheenAlpha = (byte)Math.Max(0, Math.Min(255, (int)(spec * 72.0)));
                LinearGradientBrush sheen = new LinearGradientBrush(
                    Color.FromArgb(sheenAlpha, 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255),
                    start,
                    end);
                drawingContext.DrawRoundedRectangle(sheen, null, rect, radius, radius);

                byte rimAlpha = (byte)Math.Max(0, Math.Min(255, (int)(spec * 145.0)));
                LinearGradientBrush rimBrush = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(rimAlpha, 255, 255, 255), 0.0),
                        new GradientStop(Color.FromArgb((byte)(rimAlpha / 4), 255, 255, 255), 0.5),
                        new GradientStop(Color.FromArgb((byte)(rimAlpha / 2), 255, 255, 255), 1.0),
                    },
                    start,
                    end);
                Pen rimPen = new Pen(rimBrush, 1.25);
                Rect inset = new Rect(0.625, 0.625, Math.Max(0, width - 1.25), Math.Max(0, height - 1.25));
                drawingContext.DrawRoundedRectangle(null, rimPen, inset, Math.Max(0, radius - 0.625), Math.Max(0, radius - 0.625));
            }
        }
    }
}
