using System;
using System.Threading.Tasks;
using MoonLauncher.ViewModels.Ui.Widgets;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Widgets
{
    public class CountdownWidgetTests
    {
        [Fact]
        public async Task TickUsesLocalCalendarDates()
        {
            var settings = new FakeWidgetSettings();
            settings.Set(CountdownWidget.DateKey, "2026-11-18");
            var widget = new CountdownWidget(
                settings,
                () => new DateTime(2026, 11, 15, 23, 59, 59));

            await widget.TickAsync();

            Assert.True(widget.HasValidDate);
            Assert.Equal(3, widget.DaysRemaining);
        }

        [Theory]
        [InlineData("2026-11-15", 0)]
        [InlineData("2026-11-14", -1)]
        public async Task TickHandlesTodayAndElapsedDates(string target, int expected)
        {
            var settings = new FakeWidgetSettings();
            settings.Set(CountdownWidget.DateKey, target);
            var widget = new CountdownWidget(settings, () => new DateTime(2026, 11, 15, 12, 0, 0));

            await widget.TickAsync();

            Assert.Equal(expected, widget.DaysRemaining);
        }

        [Fact]
        public void CustomTextRoundTripsThroughSettings()
        {
            var settings = new FakeWidgetSettings();
            var widget = new CountdownWidget(settings, () => DateTime.Now);

            widget.CustomText = "release";

            Assert.Equal("release", settings.GetString(CountdownWidget.TextKey, string.Empty));
            Assert.Equal("release", widget.CustomText);
        }

        [Fact]
        public void InvalidDateShowsValidationWithoutOverwritingSavedDate()
        {
            var settings = new FakeWidgetSettings();
            settings.Set(CountdownWidget.DateKey, "2026-11-18");
            var widget = new CountdownWidget(settings, () => DateTime.Now);

            widget.TargetDateText = "2026-02-30";

            Assert.False(widget.HasValidDate);
            Assert.Equal("2026-02-30", widget.TargetDateText);
            Assert.Equal("2026-11-18", settings.GetString(CountdownWidget.DateKey, string.Empty));
            Assert.Equal(widget.ValidationMessage, widget.Text);
        }

        [Theory]
        [InlineData("2026-2-03")]
        [InlineData("02/03/2026")]
        [InlineData("not-a-date")]
        public void DateValidationAcceptsOnlyIsoCalendarDates(string value)
        {
            var settings = new FakeWidgetSettings();
            settings.Set(CountdownWidget.DateKey, value);

            var widget = new CountdownWidget(settings);

            Assert.False(widget.HasValidDate);
        }
    }
}
