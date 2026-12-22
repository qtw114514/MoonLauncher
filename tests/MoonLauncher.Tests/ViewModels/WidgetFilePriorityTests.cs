using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Ui.Widgets;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class WidgetFilePriorityTests
    {
        [Fact]
        public void PickerFilterDefaultsToMlpOnlyGroup()
        {
            string filter = L.Widgets.PickerFilter;
            string[] groups = filter.Split('|');
            Assert.True(groups.Length >= 4);
            Assert.Equal("*.mlp", groups[1].Trim());
            Assert.DoesNotContain(".json", groups[1], System.StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData(new string[] { "a.json", "b.zip", "c.mlp" }, "c.mlp")]
        [InlineData(new string[] { "x.zip", "y.MLP" }, "y.MLP")]
        [InlineData(new string[] { "a.json", "b.zip" }, "a.json")]
        [InlineData(new string[0], null)]
        [InlineData(null, null)]
        public void SelectPreferredInstallFilePrefersMlpAboveAllOthers(string[] paths, string expected)
        {
            Assert.Equal(expected, WidgetsViewModel.SelectPreferredInstallFile(paths));
        }
    }
}
