using System;
using System.IO;
using System.Threading;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Settings;
using Xunit;

namespace MoonLauncher.Tests.Settings
{
    public class InstanceSettingsStoreTests : IDisposable
    {
        private readonly string _dir;
        private readonly GameRepo _repo;

        public InstanceSettingsStoreTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-instance-settings-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _repo = new GameRepo(Path.Combine(_dir, "game"));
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

        [Fact]
        public void MissingFileReturnsNullOverridesWithoutWritingDisk()
        {
            string path = Path.Combine(_repo.VersionDir("1.20.1"), InstanceSettingsStore.FileName);
            using (var store = new InstanceSettingsStore(_repo, "1.20.1"))
            {
                InstanceSettings snapshot = store.Read();

                Assert.Null(snapshot.Isolation);
                Assert.Null(snapshot.JavaPath);
                Assert.Null(snapshot.MemoryAuto);
                Assert.Null(snapshot.MemoryMb);
                Assert.Null(snapshot.WindowMode);
                Assert.Null(snapshot.WindowWidth);
                Assert.Null(snapshot.WindowHeight);
                Assert.Null(snapshot.WindowTitle);
                Assert.Null(snapshot.JvmArgs);
                Assert.Null(snapshot.GameArgs);
                Assert.Null(snapshot.QuickPlayMode);
                Assert.Null(snapshot.QuickPlayTarget);
                Assert.Null(snapshot.Gc);
                Assert.Null(snapshot.FullscreenOverride);
                Assert.False(File.Exists(path));
            }

            Assert.False(File.Exists(path));
        }

        [Fact]
        public void SaveNowPersistsAllFieldsAndReloads()
        {
            string path = Path.Combine(_repo.VersionDir("1.20.1"), InstanceSettingsStore.FileName);
            using (var store = new InstanceSettingsStore(_repo, "1.20.1"))
            {
                store.Isolation = "all";
                store.JavaPath = "C:\\java\\javaw.exe";
                store.MemoryAuto = false;
                store.MemoryMb = 6144;
                store.WindowMode = "windowed";
                store.WindowWidth = 1920;
                store.WindowHeight = 1080;
                store.WindowTitle = "Title {version}";
                store.JvmArgs = "-Dinstance=1";
                store.GameArgs = "--demo";
                store.QuickPlayMode = "multiplayer";
                store.QuickPlayTarget = "example.com:25565";
                store.Gc = "zgc";
                store.SaveNow();

                Assert.Equal(path, store.FilePath);
                Assert.True(File.Exists(path));
                Assert.False(File.Exists(path + ".tmp"));
            }

            using (var reloaded = new InstanceSettingsStore(_repo, "1.20.1"))
            {
                InstanceSettings snapshot = reloaded.Read();
                Assert.Equal("all", snapshot.Isolation);
                Assert.Equal("C:\\java\\javaw.exe", snapshot.JavaPath);
                Assert.False(snapshot.MemoryAuto);
                Assert.Equal(6144, snapshot.MemoryMb);
                Assert.False(snapshot.FullscreenOverride);
                Assert.Equal(1920, snapshot.WindowWidth);
                Assert.Equal(1080, snapshot.WindowHeight);
                Assert.Equal("Title {version}", snapshot.WindowTitle);
                Assert.Equal("-Dinstance=1", snapshot.JvmArgs);
                Assert.Equal("--demo", snapshot.GameArgs);
                Assert.Equal("multiplayer", snapshot.QuickPlayMode);
                Assert.Equal("example.com:25565", snapshot.QuickPlayTarget);
                Assert.Equal("zgc", snapshot.Gc);
            }
        }

        [Fact]
        public void ClearingValuesRemovesOverrides()
        {
            using (var store = new InstanceSettingsStore(_repo, "1.20.1"))
            {
                store.Isolation = "all";
                store.MemoryAuto = true;
                store.MemoryMb = 4096;
                store.WindowMode = "fullscreen";
                store.SaveNow();

                store.Isolation = string.Empty;
                store.MemoryAuto = null;
                store.MemoryMb = 0;
                store.WindowMode = null;
                store.SaveNow();
            }

            using (var reloaded = new InstanceSettingsStore(_repo, "1.20.1"))
            {
                InstanceSettings snapshot = reloaded.Read();
                Assert.Null(snapshot.Isolation);
                Assert.Null(snapshot.MemoryAuto);
                Assert.Null(snapshot.MemoryMb);
                Assert.Null(snapshot.WindowMode);
                Assert.Null(snapshot.FullscreenOverride);
            }
        }

        [Fact]
        public void DebouncedSaveWritesWithoutSaveNow()
        {
            string path = Path.Combine(_repo.VersionDir("1.20.1"), InstanceSettingsStore.FileName);
            using (var store = new InstanceSettingsStore(_repo, "1.20.1"))
            {
                store.Isolation = "modded";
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

                Assert.True(saved, "debounced instance settings save did not reach disk in time");
                Assert.Contains("\"modded\"", File.ReadAllText(path));
            }
        }

        [Theory]
        [InlineData("../escape")]
        [InlineData("a/b")]
        [InlineData("..")]
        [InlineData("")]
        public void InvalidVersionIdsAreRejected(string versionId)
        {
            Assert.Throws<ArgumentException>(() => new InstanceSettingsStore(_repo, versionId));
        }
    }
}
