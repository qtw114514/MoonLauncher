using System;
using System.Threading.Tasks;
using MoonLauncher.ViewModels.Ui.Widgets;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Widgets
{
    public class PlaytimeWidgetTests
    {
        [Fact]
        public async Task TickReadsDurationForSelectedVersion()
        {
            var source = new FakePlaytimeSource();
            source.Values["1.21"] = new TimeSpan(26, 3, 4);
            var widget = new PlaytimeWidget(source, () => "1.21");

            await widget.TickAsync();

            Assert.Equal("1.21", Assert.Single(source.Requests));
            Assert.Equal(source.Values["1.21"], widget.Duration);
            Assert.Equal("26:03:04", widget.Text);
        }

        [Fact]
        public async Task TickWithoutSelectedVersionDoesNotReadSource()
        {
            var source = new FakePlaytimeSource();
            var widget = new PlaytimeWidget(source, () => null);

            await widget.TickAsync();

            Assert.Empty(source.Requests);
            Assert.Equal(TimeSpan.Zero, widget.Duration);
        }
    }
}
