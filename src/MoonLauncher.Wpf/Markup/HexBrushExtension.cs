using System;
using System.Collections;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Wpf.Markup
{
    [MarkupExtensionReturnType(typeof(SolidColorBrush))]
    public sealed class HexBrushExtension : MarkupExtension
    {
        public string Token { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var brush = new SolidColorBrush(GetColor(Token));
            ThemeTokens.ThemeChanged += delegate
            {
                Action update = delegate
                {
                    Color color = GetColor(Token);
                    if (!brush.IsFrozen)
                    {
                        brush.Color = color;
                    }

                    var replacement = new SolidColorBrush(color);
                    if (ReplaceResource(brush, replacement))
                    {
                        brush = replacement;
                    }
                };
                if (brush.CheckAccess())
                {
                    update();
                }
                else
                {
                    brush.Dispatcher.Invoke(update);
                }
            };
            return brush;
        }

        internal static Color GetColor(string token)
        {
            var field = typeof(ThemeTokens).GetField(token);
            if (field != null)
            {
                return (Color)ColorConverter.ConvertFromString((string)field.GetValue(null));
            }

            var property = typeof(ThemeTokens).GetProperty(token);
            if (property != null)
            {
                return (Color)ColorConverter.ConvertFromString((string)property.GetValue(null, null));
            }

            throw new InvalidOperationException("unknown theme token: " + token);
        }

        internal static bool ReplaceResource(Brush current, Brush replacement)
        {
            return Application.Current != null && ReplaceResource(Application.Current.Resources, current, replacement);
        }

        private static bool ReplaceResource(ResourceDictionary dictionary, Brush current, Brush replacement)
        {
            object key = null;
            foreach (DictionaryEntry entry in dictionary)
            {
                if (ReferenceEquals(entry.Value, current))
                {
                    key = entry.Key;
                    break;
                }
            }

            if (key != null)
            {
                dictionary[key] = replacement;
                return true;
            }

            foreach (ResourceDictionary merged in dictionary.MergedDictionaries)
            {
                if (ReplaceResource(merged, current, replacement))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
