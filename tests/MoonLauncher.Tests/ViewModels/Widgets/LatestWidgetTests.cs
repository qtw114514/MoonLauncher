using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Ui.Widgets;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Widgets
{
    public class LatestWidgetTests
    {
        [Fact]
        public async Task TickSelectsNewestReleaseInsteadOfSnapshot()
        {
            List<VersionEntry> entries = new List<VersionEntry>
            {
                Entry("1.21.1", "release", new DateTime(2026, 1, 1)),
                Entry("26w02a", "snapshot", new DateTime(2026, 2, 1)),
                Entry("1.21.4", "release", new DateTime(2026, 1, 20)),
                Entry("1.21.3", "release", new DateTime(2026, 1, 10)),
            };
            var widget = new LatestWidget(ct => Task.FromResult(entries), new FakeInstallService());

            await widget.TickAsync();

            Assert.Equal("1.21.4", widget.VersionId);
            Assert.True(widget.CanInstall);
        }

        [Fact]
        public async Task InstallUsesVanillaAndSelectedRelease()
        {
            VersionEntry latest = Entry("1.21.4", "release", new DateTime(2026, 1, 20));
            var install = new FakeInstallService
            {
                InstallHandler = (loader, mcVersion, loaderVersion, progress, ct) =>
                {
                    Assert.NotNull(progress);
                    return Task.CompletedTask;
                },
            };
            var widget = new LatestWidget(
                ct => Task.FromResult(new List<VersionEntry> { latest }),
                install);
            await widget.TickAsync();

            await widget.InstallAsync();

            var call = Assert.Single(install.InstallCalls);
            Assert.Equal(VersionLoader.Vanilla, call.Item1);
            Assert.Equal("1.21.4", call.Item2);
            Assert.Null(call.Item3);
            Assert.False(call.Item4.CanBeCanceled);
            Assert.False(widget.IsInstalling);
        }

        [Fact]
        public async Task TickWithoutReleaseDisablesInstall()
        {
            var widget = new LatestWidget(
                ct => Task.FromResult(new List<VersionEntry>
                {
                    Entry("26w02a", "snapshot", new DateTime(2026, 2, 1)),
                }),
                new FakeInstallService());

            await widget.TickAsync();

            Assert.Null(widget.VersionId);
            Assert.False(widget.CanInstall);
            Assert.False(widget.InstallCommand.CanExecute(null));
        }

        [Fact]
        public async Task FailedFetchRetriesSoonerAndClearsWhenRecovered()
        {
            int calls = 0;
            var widget = new LatestWidget(
                ct =>
                {
                    calls++;
                    if (calls == 1)
                    {
                        return Task.FromException<System.Collections.Generic.List<VersionEntry>>(new IOException("offline"));
                    }

                    return Task.FromResult(new System.Collections.Generic.List<VersionEntry>
                    {
                        Entry("1.21.4", "release", new DateTime(2026, 1, 20)),
                    });
                },
                new FakeInstallService());

            await widget.TickAsync();

            Assert.Equal(MoonLauncher.Core.Localization.L.Widgets.LatestLoadFailed, widget.StatusText);
            Assert.True(widget.Interval <= TimeSpan.FromMinutes(1));

            await widget.TickAsync();

            Assert.Equal("1.21.4", widget.VersionId);
            Assert.Equal(string.Empty, widget.StatusText);
            Assert.Equal(TimeSpan.FromMinutes(10), widget.Interval);
        }

        private static VersionEntry Entry(string id, string type, DateTime released)
        {
            return new VersionEntry { Id = id, Type = type, ReleaseTime = released };
        }
    }
}
