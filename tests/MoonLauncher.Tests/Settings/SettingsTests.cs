using System;
using System.IO;
using System.Threading;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Settings;
using Xunit;

namespace MoonLauncher.Tests.Settings
{
    public class SettingsTests : IDisposable
    {
        private readonly string _dir;

        public SettingsTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-settings-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        private string NewFilePath()
        {
            return Path.Combine(_dir, "settings-" + Guid.NewGuid().ToString("N") + ".json");
        }

        [Fact]
        public void MissingKeysReturnDefaults()
        {
            var settings = new MoonLauncher.Core.Settings.Settings(NewFilePath());

            Assert.Equal("d", settings.GetString("no.such.key", "d"));
            Assert.Equal(7, settings.GetInt("no.such.key", 7));
            Assert.Equal(1.5, settings.GetDouble("no.such.key", 1.5));
            Assert.True(settings.GetBool("no.such.key", true));
        }

        [Fact]
        public void TypedValuesRoundTripThroughNestedKeys()
        {
            var settings = new MoonLauncher.Core.Settings.Settings(NewFilePath());

            settings.Set("ui.theme", "dark");
            settings.Set("launch.memoryMb", 4096);
            settings.Set("launch.ratio", 0.75);
            settings.Set("launch.fullscreen", true);

            Assert.Equal("dark", settings.GetString("ui.theme", null));
            Assert.Equal(4096, settings.GetInt("launch.memoryMb", 0));
            Assert.Equal(0.75, settings.GetDouble("launch.ratio", 0));
            Assert.True(settings.GetBool("launch.fullscreen", false));
        }

        [Fact]
        public void SetRaisesChangedWithKeyAndRemoveDeletesValue()
        {
            var settings = new MoonLauncher.Core.Settings.Settings(NewFilePath());
            string changedKey = null;
            settings.Changed += key => changedKey = key;

            settings.Set("a.b", 1);
            Assert.Equal("a.b", changedKey);
            Assert.Equal(1, settings.GetInt("a.b", 0));

            Assert.True(settings.Remove("a.b"));
            Assert.Equal("a.b", changedKey);
            Assert.Equal(0, settings.GetInt("a.b", 0));
            Assert.False(settings.Remove("a.b"));
        }

        [Fact]
        public void SaveNowPersistsAndNewInstanceReloads()
        {
            string path = NewFilePath();
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            settings.Set("game.folder", "C:\\games\\.minecraft");
            settings.SaveNow();

            var reloaded = new MoonLauncher.Core.Settings.Settings(path);

            Assert.Equal("C:\\games\\.minecraft", reloaded.GetString("game.folder", null));
        }

        [Fact]
        public void WriteToDiskIsDebounced()
        {
            string path = NewFilePath();
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            settings.Set("ui.theme", "light");

            Assert.False(File.Exists(path));

            bool saved = false;
            for (int i = 0; i < 40 && !saved; i++)
            {
                saved = File.Exists(path);
                if (!saved)
                {
                    Thread.Sleep(100);
                }
            }

            Assert.True(saved, "debounced save did not reach disk in time");
            Assert.Contains("\"light\"", File.ReadAllText(path));
        }

        [Fact]
        public void CorruptFileIsBackedUpAndReset()
        {
            string path = NewFilePath();
            File.WriteAllText(path, "{ this is not json");

            var settings = new MoonLauncher.Core.Settings.Settings(path);

            Assert.Equal("fallback", settings.GetString("any.key", "fallback"));
            Assert.True(File.Exists(path + ".bak"));

            string log = string.Join("\n", Log.RecentEntries());
            Assert.Contains("settings.json.bak", log);
        }

        [Fact]
        public void ConcurrentSetsDoNotLoseValues()
        {
            string path = NewFilePath();
            var settings = new MoonLauncher.Core.Settings.Settings(path);

            System.Threading.Tasks.Parallel.For(0, 200, i => settings.Set("stress." + i, i));
            settings.SaveNow();

            var reloaded = new MoonLauncher.Core.Settings.Settings(path);
            for (int i = 0; i < 200; i++)
            {
                Assert.Equal(i, reloaded.GetInt("stress." + i, -1));
            }
        }

        [Fact]
        public void ConcurrentSaveNowDoesNotCorruptOrLeaveTempFiles()
        {
            string path = NewFilePath();
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            settings.Set("init", 1);
            settings.SaveNow();

            System.Threading.Tasks.Parallel.For(0, 40, i =>
            {
                settings.Set("k" + i, i);
                settings.SaveNow();
            });

            var reloaded = new MoonLauncher.Core.Settings.Settings(path);
            for (int i = 0; i < 40; i++)
            {
                Assert.Equal(i, reloaded.GetInt("k" + i, -1));
            }

            string[] leftover = Directory.GetFiles(Path.GetDirectoryName(path), "*.tmp");
            Assert.Empty(leftover);
        }

        [Fact]
        public void SaveNowCancelsPendingDebouncedWrite()
        {
            string path = NewFilePath();
            using (var first = new MoonLauncher.Core.Settings.Settings(path))
            {
                first.Set("gc", "zgc");
                first.SaveNow();

                using (var second = new MoonLauncher.Core.Settings.Settings(path))
                {
                    second.Set("gc", "shenandoahgc");
                    second.SaveNow();
                }

                Thread.Sleep(1200);

                using (var reloaded = new MoonLauncher.Core.Settings.Settings(path))
                {
                    Assert.Equal("shenandoahgc", reloaded.GetString("gc", null));
                }
            }
        }

        [Fact]
        public void ConcurrentSavesNeverExposeMissingOrPartialFile()
        {
            string path = NewFilePath();
            using (var seed = new MoonLauncher.Core.Settings.Settings(path))
            {
                seed.Set("gc", "zgc");
                seed.SaveNow();
            }

            System.Threading.Tasks.Parallel.Invoke(
                () =>
                {
                    for (int w = 0; w < 4; w++)
                    {
                        using (var writer = new MoonLauncher.Core.Settings.Settings(path))
                        {
                            for (int i = 0; i < 40; i++)
                            {
                                writer.Set("gc", "shenandoahgc");
                                writer.SaveNow();
                            }
                        }
                    }
                },
                () =>
                {
                    for (int i = 0; i < 400; i++)
                    {
                        using (var reader = new MoonLauncher.Core.Settings.Settings(path))
                        {
                            Assert.NotNull(reader.GetString("gc", null));
                        }
                    }
                });
        }

        [Fact]
        public void InterleavedInstancesOnSamePathDoNotLoseUpdates()
        {
            string path = NewFilePath();
            using (var seed = new MoonLauncher.Core.Settings.Settings(path))
            {
                seed.Set("gc", "zgc");
                seed.SaveNow();
            }

            using (var a = new MoonLauncher.Core.Settings.Settings(path))
            using (var b = new MoonLauncher.Core.Settings.Settings(path))
            {
                a.Set("gc", "shenandoahgc");
                a.SaveNow();
                b.Set("ui.theme", "dark");
                b.SaveNow();
            }

            using (var reloaded = new MoonLauncher.Core.Settings.Settings(path))
            {
                Assert.Equal("shenandoahgc", reloaded.GetString("gc", null));
                Assert.Equal("dark", reloaded.GetString("ui.theme", null));
            }
        }

        [Fact]
        public void InterleavedRemoveAndSetOnSamePathKeepBothChanges()
        {
            string path = NewFilePath();
            using (var seed = new MoonLauncher.Core.Settings.Settings(path))
            {
                seed.Set("remove.me", 1);
                seed.Set("keep.me", 2);
                seed.SaveNow();
            }

            using (var a = new MoonLauncher.Core.Settings.Settings(path))
            using (var b = new MoonLauncher.Core.Settings.Settings(path))
            {
                a.Remove("remove.me");
                a.SaveNow();
                b.Set("other.key", "b");
                b.SaveNow();
            }

            using (var reloaded = new MoonLauncher.Core.Settings.Settings(path))
            {
                Assert.Equal(0, reloaded.GetInt("remove.me", 0));
                Assert.Equal(2, reloaded.GetInt("keep.me", 0));
                Assert.Equal("b", reloaded.GetString("other.key", null));
            }
        }

        [Fact]
        public void DisposeFlushesPendingDebouncedWrites()
        {
            string path = NewFilePath();
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            settings.Set("ui.theme", "dark");
            settings.Dispose();

            using (var reloaded = new MoonLauncher.Core.Settings.Settings(path))
            {
                Assert.Equal("dark", reloaded.GetString("ui.theme", null));
            }
        }
    }
}
