using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Avalonia.Services;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Nbt;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Servers;
using MoonLauncher.Core.Settings;
using MoonLauncher.Tests.Content;
using MoonLauncher.Tests.Game;
using MoonLauncher.ViewModels;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Ui;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class VersionSettingsViewModelTests : IDisposable
    {
        private readonly string _dir;
        private readonly string _gameDir;
        private readonly GameRepo _repo;
        private readonly CoreSettings _settings;

        public VersionSettingsViewModelTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-version-settings-vm-" + Guid.NewGuid().ToString("N"));
            _gameDir = Path.Combine(_dir, "game");
            Directory.CreateDirectory(_gameDir);
            _repo = new GameRepo(_gameDir);
            _settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
            _settings.Dispose();
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void LoadReadsExistingOverridesWithoutRewritingFile()
        {
            string versionDir = InstallVersion("1.20");
            string configPath = Path.Combine(versionDir, InstanceSettingsStore.FileName);
            string originalJson =
                "{\"isolation\":\"all\",\"javaPath\":\"C:\\\\java\\\\javaw.exe\",\"memoryAuto\":false," +
                "\"memoryMb\":6144,\"windowMode\":\"windowed\",\"windowWidth\":1920,\"windowHeight\":1080," +
                "\"windowTitle\":\"Title {version}\",\"jvmArgs\":\"-Dfoo=1\",\"gameArgs\":\"--demo\"}";
            File.WriteAllText(configPath, originalJson);

            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;

            Assert.True(vm.HasVersion);
            Assert.Equal("1.20", vm.VersionName);
            Assert.Equal("all", vm.Isolation);
            Assert.True(vm.IsIsolationWarningVisible);
            Assert.Equal("custom", vm.JavaMode);
            Assert.Equal("C:\\java\\javaw.exe", vm.JavaPath);
            Assert.Equal("manual", vm.MemoryMode);
            Assert.Equal("6144", vm.MemoryMbText);
            Assert.Equal("windowed", vm.WindowMode);
            Assert.Equal("1920", vm.WindowWidthText);
            Assert.Equal("1080", vm.WindowHeightText);
            Assert.Equal("Title {version}", vm.WindowTitle);
            Assert.Equal("-Dfoo=1", vm.JvmArgs);
            Assert.Equal("--demo", vm.GameArgs);

            host.Navigation.NavigateTo(PageKeys.Home);
            host.Navigation.NavigateTo(PageKeys.VersionSettings);
            host.VersionSettings.OnNavigatedFrom();

            Assert.Equal(originalJson, File.ReadAllText(configPath));
        }

        [Fact]
        public void VisitingPageWithoutEditsDoesNotCreateEmptyStoreFile()
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            host.Navigation.NavigateTo(PageKeys.VersionSettings);
            host.VersionSettings.OnNavigatedFrom();

            string configPath = Path.Combine(_repo.VersionDir("1.20"), InstanceSettingsStore.FileName);
            Assert.False(File.Exists(configPath));
        }

        [Fact]
        public void LaunchEditsAutoSaveToInstanceStoreOnLeave()
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            host.Navigation.NavigateTo(PageKeys.VersionSettings);
            VersionSettingsViewModel vm = host.VersionSettings;

            host.Dialogs.ConfirmResult = true;
            vm.Isolation = "all";
            string javaHome = Path.Combine(_dir, "custom-java-home");
            string javaBin = Path.Combine(javaHome, "bin");
            Directory.CreateDirectory(javaBin);
            string pickedExe = Path.Combine(javaBin, PlatformInfo.IsWindows ? "javaw.exe" : "java");
            File.WriteAllText(pickedExe, "exe");
            File.WriteAllText(Path.Combine(javaBin, PlatformInfo.IsWindows ? "java.exe" : "java"), "exe");
            host.Picker.FolderResult = javaHome;
            JavaManager.InstallProbeOverride = _ => Task.FromResult("21.0.1");
            try
            {
                vm.BrowseJavaCommand.Execute(null);
            }
            finally
            {
                JavaManager.InstallProbeOverride = null;
            }
            vm.MemoryMode = "manual";
            vm.MemoryMbText = "8192";
            vm.WindowMode = "windowed";
            vm.WindowWidthText = "1600";
            vm.WindowHeightText = "900";
            vm.WindowTitle = "Custom {version}";
            vm.JvmArgs = "-Dcustom=1";
            vm.GameArgs = "--customGame two";
            vm.GcMode = "zgc";

            // 返回主页会触发 OnNavigatedFrom -> SaveNow + Dispose
            host.VersionSettings.BackCommand.Execute(null);

            Assert.Equal(PageKeys.Home, host.Navigation.CurrentPageKey);
            using (var reloaded = new InstanceSettingsStore(_repo, "1.20"))
            {
                InstanceSettings snapshot = reloaded.Read();
                Assert.Equal("all", snapshot.Isolation);
                Assert.Equal(pickedExe, snapshot.JavaPath);
                Assert.False(snapshot.MemoryAuto);
                Assert.Equal(8192, snapshot.MemoryMb);
                Assert.Equal("windowed", snapshot.WindowMode);
                Assert.Equal(1600, snapshot.WindowWidth);
                Assert.Equal(900, snapshot.WindowHeight);
                Assert.Equal("Custom {version}", snapshot.WindowTitle);
                Assert.Equal("-Dcustom=1", snapshot.JvmArgs);
                Assert.Equal("--customGame two", snapshot.GameArgs);
                Assert.Equal("zgc", snapshot.Gc);
            }
        }

        [Fact]
        public void FollowGlobalChoicesClearAllOverrides()
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;
            host.Dialogs.ConfirmResult = true;
            vm.Isolation = "all";
            vm.JavaPath = "C:\\java\\javaw.exe";
            vm.MemoryMode = "manual";
            vm.MemoryMbText = "6144";
            vm.WindowMode = "windowed";
            vm.WindowTitle = "Title";
            vm.JvmArgs = "-Dfoo=1";
            vm.GameArgs = "--demo";
            vm.GcMode = "shenandoahgc";

            vm.Isolation = string.Empty;
            vm.JavaMode = "global";
            vm.MemoryMode = "global";
            vm.WindowMode = "global";
            vm.WindowTitle = string.Empty;
            vm.JvmArgs = string.Empty;
            vm.GameArgs = string.Empty;
            vm.GcMode = string.Empty;
            vm.OnNavigatedFrom();

            Assert.Equal("global", vm.JavaMode);
            Assert.Equal("global", vm.MemoryMode);
            Assert.Equal("global", vm.WindowMode);
            Assert.False(vm.IsIsolationWarningVisible);
            Assert.Equal(string.Empty, vm.GcMode);
            using (var reloaded = new InstanceSettingsStore(_repo, "1.20"))
            {
                InstanceSettings snapshot = reloaded.Read();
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
                Assert.Null(snapshot.Gc);
            }
        }

        [Fact]
        public void IsolationSelectionConfirmsAndRevertsWhenCancelled()
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;

            host.Dialogs.ConfirmResult = false;
            vm.Isolation = "all";

            var confirm = Assert.Single(host.Dialogs.Confirms);
            Assert.Equal(L.VersionSettings.IsolationWarning, confirm.Item2);
            Assert.Contains("saves", confirm.Item2);
            Assert.Contains("mods", confirm.Item2);
            Assert.Contains("config", confirm.Item2);
            Assert.Equal(string.Empty, vm.Isolation);
            Assert.False(vm.IsIsolationWarningVisible);

            host.Dialogs.ConfirmResult = true;
            vm.Isolation = "modded";
            Assert.Equal("modded", vm.Isolation);
            Assert.True(vm.IsIsolationWarningVisible);

            vm.Isolation = string.Empty;
            Assert.Equal(2, host.Dialogs.Confirms.Count);
            Assert.Equal(string.Empty, vm.Isolation);
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-1024")]
        [InlineData("128")]
        [InlineData("abc")]
        [InlineData("2147483648")]
        public void ManualMemoryRejectsInvalidNumbersWithoutOverwritingStore(string invalid)
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;
            vm.MemoryMode = "manual";
            vm.MemoryMbText = "4096";

            vm.MemoryMbText = invalid;

            // 输入框保留原始文本供用户继续修改，store 始终保留最后一次合法值
            Assert.True(vm.HasMemoryError);
            Assert.Equal(invalid, vm.MemoryMbText);

            vm.MemoryMbText = "8192";
            Assert.False(vm.HasMemoryError);
            vm.OnNavigatedFrom();
            using (var reloaded = new InstanceSettingsStore(_repo, "1.20"))
            {
                Assert.Equal(8192, reloaded.MemoryMb);
            }
        }

        [Theory]
        [InlineData("0", "720")]
        [InlineData("1920", "-1")]
        [InlineData("wide", "1080")]
        [InlineData("1920", "")]
        public void WindowedSizeRejectsInvalidDimensionsWithoutOverwritingStore(string width, string height)
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;
            vm.WindowMode = "windowed";
            vm.WindowWidthText = "1280";
            vm.WindowHeightText = "720";

            vm.WindowWidthText = width;
            vm.WindowHeightText = height;

            Assert.True(vm.HasWindowSizeError);
            Assert.Equal(width, vm.WindowWidthText);
            Assert.Equal(height, vm.WindowHeightText);

            vm.WindowWidthText = "1920";
            vm.WindowHeightText = "1080";
            Assert.False(vm.HasWindowSizeError);
            vm.OnNavigatedFrom();
            using (var reloaded = new InstanceSettingsStore(_repo, "1.20"))
            {
                Assert.Equal(1920, reloaded.WindowWidth);
                Assert.Equal(1080, reloaded.WindowHeight);
            }
        }

        [Fact]
        public void HomeGearNavigatesToTargetVersionAndBackSaves()
        {
            InstallVersion("1.20");
            InstallVersion("Fabric-1.20");
            TestHost host = CreateHost();
            InstalledVersion fabric = host.Home.Versions.Single(v => v.Id == "Fabric-1.20");

            host.Home.OpenVersionSettingsPageCommand.Execute(new HomeVersionItem(host.Home, fabric, null));

            Assert.Equal(PageKeys.VersionSettings, host.Navigation.CurrentPageKey);
            Assert.True(host.Navigation.CanGoBack);
            Assert.Same(host.VersionSettings, host.Main.CurrentView);
            Assert.Equal("Fabric-1.20", host.VersionSettings.VersionName);

            host.VersionSettings.WindowTitle = "Fabric {version}";
            host.VersionSettings.BackCommand.Execute(null);

            Assert.Equal(PageKeys.Home, host.Navigation.CurrentPageKey);
            using (var reloaded = new InstanceSettingsStore(_repo, "Fabric-1.20"))
            {
                Assert.Equal("Fabric {version}", reloaded.WindowTitle);
            }

            // 切换到另一版本时也会先释放旧 store 并保存
            host.Home.OpenVersionSettingsPageCommand.Execute(host.Home.Versions.Single(v => v.Id == "1.20"));
            host.VersionSettings.OpenVersion(fabric);
            using (var reloaded = new InstanceSettingsStore(_repo, "1.20"))
            {
                Assert.Null(reloaded.WindowTitle);
            }
        }

        [Fact]
        public void OverviewFolderExportAndRepairCommandsUpdateState()
        {
            string versionDir = InstallVersion("1.20");
            File.WriteAllText(Path.Combine(versionDir, "1.20.json"),
                "{\"id\":\"1.20\",\"mainClass\":\"Main\",\"libraries\":[],\"javaVersion\":{\"majorVersion\":21}}");
            string customJava = Path.Combine(_dir, "java", "javaw.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(customJava));
            File.WriteAllText(customJava, "java");
            TestHost host = CreateHost();
            host.Dialogs.ConfirmResult = true;
            host.Picker.SaveResult = Path.Combine(_dir, "launch-1.20.sh");
            host.VersionSettings.JavaPath = customJava;
            host.VersionSettings.OpenFolderCommand.Execute(null);

            Assert.Single(host.Shell.OpenedFolders);
            Assert.EndsWith(Path.Combine("versions", "1.20"), host.Shell.OpenedFolders[0]);

            string observedProgress = null;
            host.InstallService.RepairHandler = async (id, progress, ct) =>
            {
                progress.Report(new InstallProgressInfo { Stage = L.Game.StageAssets });
                for (int i = 0; i < 100 && host.VersionSettings.OperationText != L.Game.StageAssets; i++)
                {
                    await Task.Delay(10);
                }

                observedProgress = host.VersionSettings.OperationText;
            };
            host.VersionSettings.RepairCommand.Execute(null);
            WaitFor(() => !host.VersionSettings.IsBusy && host.InstallService.RepairCalls == 1);

            Assert.Equal(L.Game.StageAssets, observedProgress);
            Assert.Equal(L.VersionSettings.RepairDone, host.VersionSettings.OperationText);

            host.VersionSettings.ExportScriptCommand.Execute(null);
            WaitFor(() => !host.VersionSettings.IsBusy && File.Exists(host.Picker.SaveResult));

            Assert.Contains("launch-1.20", host.VersionSettings.OperationText);
            Assert.Contains(customJava, File.ReadAllText(host.Picker.SaveResult));
        }

        [Fact]
        public void OverviewDeleteConfirmsRefreshesHomeAndNavigatesBack()
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            host.Navigation.NavigateTo(PageKeys.VersionSettings);
            host.Dialogs.ConfirmResult = false;
            string toast = null;
            host.VersionSettings.ToastRequested = message => toast = message;

            host.VersionSettings.DeleteCommand.Execute(null);
            Assert.Empty(host.InstallService.DeleteCalls);
            Assert.Equal(PageKeys.VersionSettings, host.Navigation.CurrentPageKey);

            var confirm = Assert.Single(host.Dialogs.Confirms);
            Assert.Equal(string.Format(L.Versions.DeleteConfirm, "1.20"), confirm.Item2);
            Assert.Contains("saves", confirm.Item2);
            Assert.Contains("mods", confirm.Item2);
            Assert.Contains("config", confirm.Item2);
            Assert.Contains("回收站", confirm.Item2);
            Assert.Contains("saves", host.VersionSettings.DeleteHint);

            host.Dialogs.ConfirmResult = true;
            host.VersionSettings.DeleteCommand.Execute(null);

            Assert.Single(host.InstallService.DeleteCalls);
            Assert.Equal("1.20", host.InstallService.DeleteCalls[0]);
            Assert.Equal(string.Format(L.Versions.Deleted, "1.20"), toast);
            Assert.Equal(PageKeys.Home, host.Navigation.CurrentPageKey);
        }

        [Fact]
        public void OverviewDeleteWhileRunningShowsErrorWithoutConfirming()
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            host.Home.OpenInstanceDialogCommand.Execute(host.Home.Versions[0]);
            SetPrivateField(host.Home, "_runningVersionId", "1.20");
            SetPrivateField(host.Home, "_isGameRunning", true);

            host.VersionSettings.DeleteCommand.Execute(null);

            Assert.Empty(host.Dialogs.Confirms);
            Assert.Empty(host.InstallService.DeleteCalls);
            Assert.Equal(L.Launch.InstanceRunning, Assert.Single(host.Dialogs.Messages).Item2);
        }

        [Fact]
        public void WorldAndServerSectionsBindAndLocalizationRefreshes()
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            try
            {
                host.VersionSettings.SelectSection("mods");
                Assert.False(host.VersionSettings.IsOverviewSection);
                Assert.False(host.VersionSettings.IsLaunchSection);
                Assert.True(host.VersionSettings.IsModsSection);
                Assert.False(host.VersionSettings.IsWorldsSection);
                Assert.False(host.VersionSettings.IsServersSection);

                host.VersionSettings.SelectSection("loaders");
                Assert.True(host.VersionSettings.IsLoadersSection);
                Assert.False(host.VersionSettings.IsModsSection);

                host.VersionSettings.SelectSection("overview");
                Assert.True(host.VersionSettings.IsOverviewSection);
                Assert.False(host.VersionSettings.IsLoadersSection);

                host.VersionSettings.SelectSection("mods");

                host.VersionSettings.SelectSection("resourcepacks");
                Assert.True(host.VersionSettings.IsResourcePacksSection);
                Assert.False(host.VersionSettings.IsWorldsSection);

                host.VersionSettings.SelectSection("advanced");
                Assert.True(host.VersionSettings.IsAdvancedSection);
                Assert.False(host.VersionSettings.IsServersSection);

                host.VersionSettings.SelectSection("worlds");
                Assert.True(host.VersionSettings.IsWorldsSection);
                Assert.False(host.VersionSettings.IsServersSection);

                host.VersionSettings.SelectSection("servers");
                Assert.True(host.VersionSettings.IsServersSection);
                Assert.False(host.VersionSettings.IsWorldsSection);

                L.UseCulture("en-US");
                Assert.Equal("Version settings", host.VersionSettings.Title);
                Assert.Equal("Mods", host.VersionSettings.SectionOptions[3].Label);
                Assert.Equal("Loaders", host.VersionSettings.SectionOptions[1].Label);
                Assert.Equal("Renderers", host.VersionSettings.LocalContent.RenderersTitle);
                Assert.Equal("Follow global", host.VersionSettings.FollowGlobalLabel);
                Assert.Equal("Open saves folder", host.VersionSettings.Worlds.OpenSavesFolderLabel);
                Assert.Equal("Add server", host.VersionSettings.Servers.AddLabel);
                Assert.Equal("Quick Play", host.VersionSettings.QuickPlayTitle);
                Assert.Equal("Singleplayer world", host.VersionSettings.QuickPlayModeOptions[1].Label);
                Assert.Equal("Garbage collector", host.VersionSettings.GcTitle);
                Assert.Equal("Follow global / default (G1GC)", host.VersionSettings.GcOptions[0].Label);
                Assert.Equal("Shenandoah GC", host.VersionSettings.GcOptions[3].Label);

                host.VersionSettings.GcMode = "zgc";
                Assert.Contains("Java 15", host.VersionSettings.GcHint);

                L.UseCulture("zh-CN");
                Assert.Equal("打开存档目录", host.VersionSettings.Worlds.OpenSavesFolderLabel);
                Assert.Equal("新增服务器", host.VersionSettings.Servers.AddLabel);
                Assert.Equal("单人世界", host.VersionSettings.QuickPlayModeOptions[1].Label);
                Assert.Equal("垃圾回收器", host.VersionSettings.GcTitle);
                Assert.Equal("跟随全局 / 默认（G1GC）", host.VersionSettings.GcOptions[0].Label);
                Assert.Contains("Java 15", host.VersionSettings.GcHint);
            }
            finally
            {
                L.UseCulture(L.FallbackCulture);
            }
        }

        [Fact]
        public async Task WorldsSectionScansSearchesBacksUpAndDeletesWithConfirmation()
        {
            string versionDir = InstallVersion("1.20");
            string saves = Path.Combine(_gameDir, "saves");
            Directory.CreateDirectory(Path.Combine(saves, "AlphaWorld"));
            File.WriteAllBytes(Path.Combine(saves, "AlphaWorld", "level.dat"), NbtCodec.WriteGzip(
                NbtValue.CreateCompound()));
            Directory.CreateDirectory(Path.Combine(saves, "BetaWorld"));

            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;
            await WaitForAsync(() => !vm.Worlds.IsLoading && vm.Worlds.Worlds.Count == 2);

            vm.Worlds.SearchText = "beta";
            Assert.Single(vm.Worlds.Worlds);
            Assert.Equal("BetaWorld", vm.Worlds.Worlds[0].DirectoryName);
            Assert.Equal(L.VersionSettings.WorldVersionUnknown, vm.Worlds.Worlds[0].VersionText);

            vm.Worlds.SearchText = string.Empty;
            vm.Worlds.OpenSavesFolderCommand.Execute(null);
            Assert.Single(host.Shell.OpenedFolders);
            Assert.Equal(saves, host.Shell.OpenedFolders[0]);

            WorldItemViewModel beta = vm.Worlds.Worlds.Single(w => w.DirectoryName == "BetaWorld");
            vm.Worlds.OpenWorldCommand.Execute(beta);
            Assert.Equal(Path.Combine(saves, "BetaWorld"), host.Shell.OpenedFolders[1]);

            string toast = null;
            vm.ToastRequested = message => toast = message;
            await RunCommandAsync(vm.Worlds.BackupWorldCommand, beta);
            string backups = Path.Combine(versionDir, "backups");
            Assert.True(Directory.Exists(backups));
            Assert.Single(Directory.GetFiles(backups, "*.zip"));
            Assert.Contains("BetaWorld", toast);

            host.Dialogs.ConfirmResult = false;
            await RunCommandAsync(vm.Worlds.DeleteWorldCommand, beta);
            Assert.True(Directory.Exists(beta.Entry.DirectoryPath));

            host.Dialogs.ConfirmResult = true;
            host.Shell.RecycleResult = true;
            await RunCommandAsync(vm.Worlds.DeleteWorldCommand, beta);
            Assert.Equal(1, host.Shell.RecycleCalls);
            Assert.Single(vm.Worlds.Worlds);
            Assert.Equal("AlphaWorld", vm.Worlds.Worlds[0].DirectoryName);
        }

        [Fact]
        public async Task ServersSectionAddsEditsReordersValidatesAndSaves()
        {
            InstallVersion("1.20");
            string serversPath = Path.Combine(_gameDir, "servers.dat");
            var doc = ServerListDocument.CreateEmpty();
            var first = ServerEntry.Create("First", "one.example.com:25565");
            first.Tag["icon"] = NbtValue.CreateString("aW1hZ2U=");
            doc.Add(first);
            doc.Add(ServerEntry.Create("Second", "two.example.com"));
            new ServerListService().Save(serversPath, doc);

            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;
            await WaitForAsync(() => !vm.Servers.IsLoading && vm.Servers.Servers.Count == 2);

            ServerItemViewModel second = vm.Servers.Servers[1];
            vm.Servers.MoveUpCommand.Execute(second);
            Assert.Equal("Second", vm.Servers.Servers[0].Name);
            second.Name = "Renamed";
            second.Address = "invalid address with spaces";

            await RunCommandAsync(vm.Servers.SaveCommand, null);
            Assert.True(vm.Servers.HasError);
            Assert.Equal(serversPath, vm.Servers.FilePath);

            second.Address = "renamed.example.com:19132";
            vm.Servers.AddCommand.Execute(null);
            ServerItemViewModel added = vm.Servers.Servers[2];
            added.Name = "Third";
            added.Address = "127.0.0.1";
            await RunCommandAsync(vm.Servers.SaveCommand, null);

            Assert.False(vm.Servers.HasError);
            ServerListDocument reloaded = new ServerListService().Load(serversPath);
            Assert.Equal(new[] { "Renamed", "First", "Third" }, reloaded.Servers.Select(s => s.Name).ToArray());
            Assert.Equal("aW1hZ2U=", reloaded.Servers[1].Tag["icon"].StringValue);
            Assert.Empty(Directory.GetFiles(_gameDir, "servers.dat.tmp-*"));

            host.Dialogs.ConfirmResult = true;
            await RunCommandAsync(vm.Servers.DeleteCommand, vm.Servers.Servers[0]);
            Assert.Collection(vm.Servers.Servers,
                s => Assert.Equal("First", s.Name),
                s => Assert.Equal("Third", s.Name));
        }

        [Fact]
        public void QuickPlaySettingsPersistToInstanceStoreAndSwitchVersions()
        {
            InstallVersion("1.20");
            InstallVersion("1.20.1");
            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;

            Assert.Equal(string.Empty, vm.QuickPlayMode);
            vm.QuickPlayMode = "singleplayer";
            vm.QuickPlayTarget = "MyWorld";
            vm.QuickPlayMode = "multiplayer";
            vm.QuickPlayTarget = "mc.example.com:25565";
            vm.OnNavigatedFrom();

            using (var store = new InstanceSettingsStore(_repo, "1.20"))
            {
                Assert.Equal("multiplayer", store.QuickPlayMode);
                Assert.Equal("mc.example.com:25565", store.QuickPlayTarget);
            }

            vm.OpenVersion(host.Home.Versions.Single(v => v.Id == "1.20.1"));
            Assert.Equal(string.Empty, vm.QuickPlayMode);
            vm.QuickPlayMode = "invalid-mode";
            Assert.Equal(string.Empty, vm.QuickPlayMode);

            vm.QuickPlayMode = "none";
            Assert.Equal(string.Empty, vm.QuickPlayMode);
        }

        [Fact]
        public void GcSettingsPersistAcrossVersionsAndUpdateJavaRequirementHints()
        {
            InstallVersion("1.20");
            InstallVersion("1.21");
            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;

            Assert.Equal(4, vm.GcOptions.Count);
            Assert.Equal(string.Empty, vm.GcMode);
            Assert.Equal(L.VersionSettings.GcHintG1, vm.GcHint);

            vm.GcMode = "zgc";
            Assert.Equal(L.VersionSettings.GcHintZ, vm.GcHint);
            vm.OpenVersion(host.Home.Versions.Single(v => v.Id == "1.21"));

            Assert.Equal(string.Empty, vm.GcMode);
            vm.GcMode = "ShenandoahGC";
            Assert.Equal("shenandoahgc", vm.GcMode);
            Assert.Equal(L.VersionSettings.GcHintShenandoah, vm.GcHint);
            vm.OnNavigatedFrom();

            using (var first = new InstanceSettingsStore(_repo, "1.20"))
            using (var second = new InstanceSettingsStore(_repo, "1.21"))
            {
                Assert.Equal("zgc", first.Gc);
                Assert.Equal("shenandoahgc", second.Gc);
            }

            vm.OpenVersion(host.Home.Versions.Single(v => v.Id == "1.20"));
            Assert.Equal("zgc", vm.GcMode);
            vm.GcMode = null;
            Assert.Equal("zgc", vm.GcMode);
            vm.GcMode = "invalid";
            Assert.Equal(string.Empty, vm.GcMode);
            vm.OnNavigatedFrom();

            using (var reloaded = new InstanceSettingsStore(_repo, "1.20"))
            {
                Assert.Null(reloaded.Gc);
            }
        }

        private static async Task WaitForAsync(Func<bool> condition)
        {
            for (int i = 0; i < 200 && !condition(); i++)
            {
                await Task.Delay(10);
            }

            Assert.True(condition(), "Timed out waiting for condition");
        }

        private static async Task RunCommandAsync(AsyncRelayCommand command, object parameter)
        {
            Assert.True(command.CanExecute(parameter));
            command.Execute(parameter);
            await WaitForAsync(() => !command.IsRunning);
        }

        [Fact]
        public void SwitchingVersionAndIsolationRefreshesLocalContentDirectories()
        {
            InstallVersion("1.20");
            string fabricDir = Path.Combine(_gameDir, "versions", "Fabric-1.20");
            Directory.CreateDirectory(fabricDir);
            File.WriteAllText(Path.Combine(fabricDir, "Fabric-1.20.json"),
                "{\"id\":\"Fabric-1.20\",\"inheritsFrom\":\"1.20\",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.15.0\"}]}");
            string globalJar = Path.Combine(_gameDir, "mods", "global.jar");
            string fabricJar = Path.Combine(fabricDir, "mods", "fabric.jar");
            Directory.CreateDirectory(Path.GetDirectoryName(globalJar));
            Directory.CreateDirectory(Path.GetDirectoryName(fabricJar));
            ContentTestFiles.WriteJar(globalJar, "fabric.mod.json", "{\"id\":\"global\"}");
            ContentTestFiles.WriteJar(fabricJar, "fabric.mod.json", "{\"id\":\"fabric\"}");

            _settings.Set("launch.isolation", "modded");
            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;

            WaitFor(() => !vm.LocalContent.IsLoadingMods
                && vm.LocalContent.Mods.Count == 1
                && vm.LocalContent.Mods[0].FileName == "global.jar");
            Assert.Equal(Path.Combine(_gameDir, "mods"), vm.LocalContent.ModsDirectory);

            vm.OpenVersion(host.Home.Versions.Single(v => v.Id == "Fabric-1.20"));
            WaitFor(() => !vm.LocalContent.IsLoadingMods
                && vm.LocalContent.Mods.Count == 1
                && vm.LocalContent.Mods[0].FileName == "fabric.jar");
            Assert.Equal(Path.Combine(fabricDir, "mods"), vm.LocalContent.ModsDirectory);
            Assert.True(vm.LocalContent.Renderers.All(r => !r.IsInstalled));

            host.Dialogs.ConfirmResult = true;
            vm.Isolation = "none";
            WaitFor(() => !vm.LocalContent.IsLoadingMods
                && vm.LocalContent.Mods.Count == 1
                && vm.LocalContent.Mods[0].FileName == "global.jar");
            Assert.Equal(Path.Combine(_gameDir, "mods"), vm.LocalContent.ModsDirectory);
        }

        [Fact]
        public void ReenteringSameVersionRescansLocalContent()
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;
            var row = host.Home.Versions.Single(v => v.Id == "1.20");

            vm.OpenVersion(row);
            WaitFor(() => !vm.LocalContent.IsLoadingMods);
            Assert.Empty(vm.LocalContent.Mods);

            string modsDir = vm.LocalContent.ModsDirectory;
            Directory.CreateDirectory(modsDir);
            ContentTestFiles.WriteJar(Path.Combine(modsDir, "added.jar"), "fabric.mod.json", "{\"id\":\"added\"}");

            vm.OpenVersion(row);
            WaitFor(() => !vm.LocalContent.IsLoadingMods && vm.LocalContent.Mods.Count == 1);
            Assert.Equal("added.jar", Assert.Single(vm.LocalContent.Mods).FileName);
        }

        [Fact]
        public void GlobalSettingsChangeNotifiesInheritedDisplayTexts()
        {
            InstallVersion("1.20");
            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;
            var changed = new List<string>();
            vm.PropertyChanged += (s, e) => changed.Add(e.PropertyName);

            _settings.Set("launch.memoryMb", 4096);

            Assert.Contains("GlobalMemoryText", changed);
            Assert.Contains("GlobalJavaText", changed);
        }

        [Fact]
        public async Task WorldDeleteAbortsIfSelectedVersionChangesDuringConfirm()
        {
            InstallVersion("1.20");
            InstallVersion("1.21");
            _settings.Set("launch.isolation", "all");
            string savesDir = Path.Combine(_gameDir, "versions", "1.20", "saves");
            string worldDir = Path.Combine(savesDir, "MyWorld");
            Directory.CreateDirectory(worldDir);
            File.WriteAllBytes(Path.Combine(worldDir, "level.dat"), new byte[] { 1, 2, 3 });

            TestHost host = CreateHost();
            VersionSettingsViewModel vm = host.VersionSettings;
            var v20 = host.Home.Versions.Single(v => v.Id == "1.20");
            var v21 = host.Home.Versions.Single(v => v.Id == "1.21");
            vm.OpenVersion(v20);
            await WaitForAsync(() => vm.Worlds.Worlds.Count == 1);
            WorldItemViewModel world = vm.Worlds.Worlds[0];

            host.Dialogs.ConfirmResult = true;
            host.Dialogs.OnConfirm = () => vm.OpenVersion(v21);

            await RunCommandAsync(vm.Worlds.DeleteWorldCommand, world);

            Assert.True(Directory.Exists(worldDir));
        }

        private string InstallVersion(string id)
        {
            string dir = Path.Combine(_gameDir, "versions", id);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, id + ".json"), "{}");
            return dir;
        }

        private static void SetPrivateField(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private static void WaitFor(Func<bool> condition)
        {
            for (int i = 0; i < 200 && !condition(); i++)
            {
                Thread.Sleep(10);
            }
        }

        private TestHost CreateHost()
        {
            _settings.Set("game.selectedVersion", "1.20");
            _settings.Set("launch.javaPath", Path.Combine(_dir, "global-java", "javaw.exe"));
            _settings.SaveNow();

            var dialogs = new FakeDialogService();
            var picker = new FakeFilePickerService();
            var shell = new FakeShellService();
            var installService = new FakeInstallService();
            var navigation = new NavigationService();
            var main = new MainViewModel(new InlineDispatcher(), navigation);
            var store = new AccountStore(_settings, new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            store.Add(new OfflineAccount("Steve"));
            var accounts = new AccountService(store);
            var http = new FakeHttpClient();
            var java = new JavaManager(http, new Downloader(http, _settings), Path.Combine(_dir, "runtime"), _settings, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.3"),
            };
            var home = new HomeViewModel(
                new InlineDispatcher(),
                _repo,
                accounts,
                new MicrosoftAuth(http),
                new LaunchService(_gameDir, _settings),
                java,
                new CrashAnalyzer(),
                _settings,
                dialogs,
                picker,
                shell,
                navigation,
                installService,
                new FakeAvatarService(),
                new FakeImageDecoder());
            main.AttachHome(home);
            main.RegisterPage(PageKeys.Home, () => home);

            var versionSettings = new VersionSettingsViewModel(
                new InlineDispatcher(), _repo, _settings, home, installService, dialogs, picker, shell, navigation);
            home.OpenVersionSettingsRequested = version =>
            {
                versionSettings.OpenVersion(version);
                navigation.NavigateTo(PageKeys.VersionSettings);
            };
            main.RegisterPage(PageKeys.VersionSettings, () => versionSettings);
            navigation.NavigateTo(PageKeys.Home);

            return new TestHost
            {
                Main = main,
                Navigation = navigation,
                Home = home,
                VersionSettings = versionSettings,
                Dialogs = dialogs,
                Picker = picker,
                Shell = shell,
                InstallService = installService,
            };
        }

        private sealed class TestHost
        {
            public MainViewModel Main;
            public NavigationService Navigation;
            public HomeViewModel Home;
            public VersionSettingsViewModel VersionSettings;
            public FakeDialogService Dialogs;
            public FakeFilePickerService Picker;
            public FakeShellService Shell;
            public FakeInstallService InstallService;
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class PlainCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText)
            {
                protectedText = plainText;
                return true;
            }

            public bool TryUnprotect(string protectedText, out string plainText)
            {
                plainText = protectedText;
                return true;
            }
        }

        private sealed class FakeAvatarService : IAvatarService
        {
            public event Action<IAccount> Changed { add { } remove { } }
            public Task<byte[]> GetAvatarAsync(IAccount account, CancellationToken cancellationToken) { return Task.FromResult<byte[]>(null); }
            public byte[] GetCustomAvatar(IAccount account) { return null; }
            public byte[] ReadCustomAvatar(string sourcePath) { return File.ReadAllBytes(sourcePath); }
            public void SaveAvatar(IAccount account, byte[] avatar) { }
            public void SaveCustomAvatar(IAccount account, byte[] avatar) { }
            public void ResetCustomAvatar(IAccount account) { }
            public void ClearCache(IAccount account) { }
        }

        private sealed class FakeImageDecoder : IImageDecoder
        {
            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth) { return Task.FromResult(source); }
            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex) { return Task.FromResult(source); }
        }

        private sealed class FakeInstallService : IInstallService
        {
            public readonly List<string> DeleteCalls = new List<string>();
            public int RepairCalls;
            public Func<string, IProgress<InstallProgressInfo>, CancellationToken, Task> RepairHandler;

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion,
                IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null)
            {
                return Task.FromResult<string>(null);
            }

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId,
                IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, bool withOptiFine = false)
            {
                return Task.FromResult<string>(null);
            }

            public Task<string> InstallWithOptionsAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId,
                IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false,
                MoonLauncher.Core.Game.Loaders.LoaderInstallOptions options = null)
            {
                return Task.FromResult(customVersionId);
            }

            public Task<List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo>> ListLoaderVersionDetailsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                return Task.FromResult(new List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo>());
            }

            public Task InstallModDependencyAsync(string projectId, string mcVersion, string versionId, VersionLoader loader, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public void RemoveOptiFineMod(string versionId, VersionLoader loader)
            {
            }

            public Task RepairVersionAsync(string versionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken)
            {
                RepairCalls++;
                return RepairHandler == null ? Task.CompletedTask : RepairHandler(versionId, progress, cancellationToken);
            }

            public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                return Task.FromResult(new List<string>());
            }

            public Task InstallFabricApiAsync(string mcVersion, string versionId, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task DeleteVersionAsync(string versionId)
            {
                DeleteCalls.Add(versionId);
                return Task.CompletedTask;
            }
        }

        private sealed class FakeShellService : IShellService
        {
            public readonly List<string> OpenedFolders = new List<string>();
            public bool RecycleResult;
            public int RecycleCalls;
            public void OpenUrl(string url) { }
            public void OpenFolder(string path) { OpenedFolders.Add(path); }
            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
            public bool TryMoveToRecycle(string path)
            {
                RecycleCalls++;
                if (!RecycleResult) return false;
                if (Directory.Exists(path)) Directory.Delete(path, true);
                else if (File.Exists(path)) File.Delete(path);
                return true;
            }
        }

        private sealed class FakeDialogService : IDialogService
        {
            public readonly List<Tuple<string, string>> Messages = new List<Tuple<string, string>>();
            public readonly List<Tuple<string, string>> Confirms = new List<Tuple<string, string>>();
            public bool ConfirmResult;
            public Action OnConfirm;

            public Task ShowMessageAsync(string title, string message)
            {
                Messages.Add(Tuple.Create(title, message));
                return Task.CompletedTask;
            }

            public Task<bool> ShowRetryAsync(string title, string message, string retryText) { return Task.FromResult(false); }

            public Task<bool> ShowConfirmAsync(string title, string message)
            {
                Confirms.Add(Tuple.Create(title, message));
                if (OnConfirm != null)
                {
                    OnConfirm();
                }

                return Task.FromResult(ConfirmResult);
            }

            public Task ShowCrashAsync(CrashReport report) { return Task.CompletedTask; }
        }

        private sealed class FakeFilePickerService : IFilePickerService
        {
            public string SaveResult;
            public string FolderResult;
            public Task<string> PickFileAsync(string filters) { return Task.FromResult<string>(null); }
            public Task<string> PickFolderAsync() { return Task.FromResult(FolderResult); }
            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult(SaveResult); }
        }
    }
}
