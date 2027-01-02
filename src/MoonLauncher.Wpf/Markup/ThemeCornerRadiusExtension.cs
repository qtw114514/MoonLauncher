using System;
using System.Collections;
using System.Windows;
using System.Windows.Markup;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Wpf.Markup
{
    [MarkupExtensionReturnType(typeof(CornerRadius))]
    public sealed class ThemeCornerRadiusExtension : MarkupExtension
    {
        public string Token { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            if (string.Equals(Token, "CornerRadiusWidget", StringComparison.Ordinal))
            {
                var current = new CornerRadius(ThemeTokens.EffectiveCornerRadiusWidget);
                ThemeTokens.ThemeChanged += delegate
                {
                    Action update = delegate
                    {
                        var replacement = new CornerRadius(ThemeTokens.EffectiveCornerRadiusWidget);
                        if (Application.Current != null && !current.Equals(replacement))
                        {
                            ReplaceResource(Application.Current.Resources, "CornerRadius.Widget", replacement);
                            current = replacement;
                        }
                    };
                    if (Application.Current != null && Application.Current.Dispatcher.CheckAccess())
                    {
                        update();
                    }
                    else if (Application.Current != null)
                    {
                        Application.Current.Dispatcher.BeginInvoke(update);
                    }
                };
                return current;
            }

            var field = typeof(ThemeTokens).GetField(Token);
            if (field == null)
            {
                throw new InvalidOperationException("unknown theme token: " + Token);
            }

            return new CornerRadius((double)field.GetValue(null));
        }

        private static bool ReplaceResource(ResourceDictionary dictionary, string key, object replacement)
        {
            if (dictionary.Contains(key))
            {
                dictionary[key] = replacement;
                return true;
            }

            foreach (ResourceDictionary merged in dictionary.MergedDictionaries)
            {
                if (ReplaceResource(merged, key, replacement))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
