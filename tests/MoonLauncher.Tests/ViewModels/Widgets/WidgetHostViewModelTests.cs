using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.ViewModels.Ui.Widgets;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Widgets
{
    public class WidgetHostViewModelTests
    {
        [Fact]
        public void RegistryUsesDefaultsAndUnifiedSettingKeys()
        {
            var settings = new FakeWidgetSettings();
            var playtime = new FakePlaytimeSource();
            WidgetRegistry registry = CreateRegistry(settings, EmptyManifest, playtime);

            List<WidgetCore> enabled = registry.CreateEnabled().ToList();

            Assert.Equal(new[] { "clock", "latest", "countdown" }, enabled.Select(w => w.Id).ToArray());
            Assert.Equal("widgets.clock", WidgetRegistry.SettingKey("clock"));
            Assert.True(registry.IsEnabled(WidgetRegistry.ClockId));
            Assert.True(registry.IsEnabled(WidgetRegistry.LatestId));
            Assert.True(registry.IsEnabled(WidgetRegistry.CountdownId));
            Assert.False(registry.IsEnabled(WidgetRegistry.PlaytimeId));

            registry.SetEnabled(WidgetRegistry.PlaytimeId, true);

            Assert.True(settings.GetBool("widgets.playtime", false));
            Assert.Contains(registry.CreateEnabled(), w => w.Id == WidgetRegistry.PlaytimeId);
        }

        [Fact]
        public async Task TickRunsOnlyDueWidgets()
        {
            var settings = Only(WidgetRegistry.ClockId);
            var dispatcher = new QueuedDispatcher();
            DateTime now = new DateTime(2026, 11, 15, 10, 0, 0);
            using (var host = new WidgetHostViewModel(dispatcher, settings, CreateRegistry(settings, EmptyManifest, null), () => now))
            {
                int ticks = 0;
                host.Widgets[0].Changed += (sender, args) => ticks++;

                await host.TickAsync();
                await host.TickAsync();

                Assert.Equal(1, ticks);
                now = now.AddSeconds(1);
                await host.TickAsync();
                Assert.Equal(2, ticks);
            }
        }

        [Fact]
        public async Task SlowTickDoesNotReenter()
        {
            var settings = Only(WidgetRegistry.LatestId);
            var dispatcher = new QueuedDispatcher();
            var completion = new TaskCompletionSource<List<VersionEntry>>();
            int fetches = 0;
            Func<CancellationToken, Task<List<VersionEntry>>> fetch = ct =>
            {
                fetches++;
                return completion.Task;
            };
            using (var host = new WidgetHostViewModel(dispatcher, settings, CreateRegistry(settings, fetch, null)))
            {
                Task first = host.TickAsync();
                Task second = host.TickAsync();
                await second;

                Assert.False(first.IsCompleted);
                Assert.Equal(1, fetches);
                completion.SetResult(new List<VersionEntry>());
                await first;
            }
        }

        [Fact]
        public void DisablingWidgetRebuildsOnDispatcher()
        {
            var settings = new FakeWidgetSettings();
            var dispatcher = new QueuedDispatcher();
            using (var host = new WidgetHostViewModel(dispatcher, settings, CreateRegistry(settings, EmptyManifest, null)))
            {
                WidgetCore oldClock = host.Widgets.Single(w => w.Id == WidgetRegistry.ClockId);
                WidgetCore oldLatest = host.Widgets.Single(w => w.Id == WidgetRegistry.LatestId);

                settings.Set("widgets.clock", false);

                Assert.Equal(3, host.Widgets.Count);
                dispatcher.Drain();
                Assert.Equal(new[] { "latest", "countdown" }, host.Widgets.Select(w => w.Id).ToArray());
                Assert.DoesNotContain(host.Widgets, w => ReferenceEquals(w, oldClock));
                Assert.DoesNotContain(host.Widgets, w => ReferenceEquals(w, oldLatest));
            }
        }

        [Fact]
        public async Task ChangedNotifiesPropertiesOnlyAfterDispatcherPost()
        {
            var settings = Only(WidgetRegistry.ClockId);
            var dispatcher = new QueuedDispatcher();
            using (var host = new WidgetHostViewModel(dispatcher, settings, CreateRegistry(settings, EmptyManifest, null)))
            {
                int notifications = 0;
                int notificationThread = 0;
                host.Widgets[0].PropertyChanged += (sender, args) =>
                {
                    notifications++;
                    notificationThread = Thread.CurrentThread.ManagedThreadId;
                };

                await Task.Run(() => host.TickAsync());

                Assert.Equal(0, notifications);
                dispatcher.Drain();
                Assert.True(notifications > 0);
                Assert.Equal(Thread.CurrentThread.ManagedThreadId, notificationThread);
            }
        }

        [Fact]
        public async Task DisposeStopsTicksAndSettingRebuilds()
        {
            var settings = Only(WidgetRegistry.ClockId);
            var dispatcher = new QueuedDispatcher();
            var host = new WidgetHostViewModel(dispatcher, settings, CreateRegistry(settings, EmptyManifest, null));
            int ticks = 0;
            host.Widgets[0].Changed += (sender, args) => ticks++;

            host.Dispose();
            await host.TickAsync();
            settings.Set("widgets.clock", true);

            Assert.Equal(0, ticks);
            Assert.Equal(0, dispatcher.PostedCount);
            Assert.Empty(host.Widgets);
            Assert.False(host.HasWidgets);
        }

        private static Task<List<VersionEntry>> EmptyManifest(CancellationToken cancellationToken)
        {
            return Task.FromResult(new List<VersionEntry>());
        }

        private static FakeWidgetSettings Only(string id)
        {
            var settings = new FakeWidgetSettings();
            settings.Set("widgets.clock", id == WidgetRegistry.ClockId);
            settings.Set("widgets.latest", id == WidgetRegistry.LatestId);
            settings.Set("widgets.countdown", id == WidgetRegistry.CountdownId);
            settings.Set("widgets.playtime", id == WidgetRegistry.PlaytimeId);
            return settings;
        }

        private static WidgetRegistry CreateRegistry(
            FakeWidgetSettings settings,
            Func<CancellationToken, Task<List<VersionEntry>>> fetch,
            FakePlaytimeSource playtime)
        {
            return new WidgetRegistry(settings, fetch, new FakeInstallService(), playtime, () => "1.21");
        }
    }
}
