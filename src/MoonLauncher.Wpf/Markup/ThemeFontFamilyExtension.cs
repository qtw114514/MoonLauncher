using System;
using System.Windows.Markup;
using System.Windows.Media;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Wpf.Markup
{
    [MarkupExtensionReturnType(typeof(FontFamily))]
    public sealed class ThemeFontFamilyExtension : MarkupExtension
    {
        public string Token { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var field = typeof(ThemeTokens).GetField(Token);
            if (field == null)
            {
                throw new InvalidOperationException("unknown theme token: " + Token);
            }

            return new FontFamily((string)field.GetValue(null));
        }
    }
}
