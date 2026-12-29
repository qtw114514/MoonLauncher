using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Settings;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.Tests.Game;
using MoonLauncher.ViewModels.Game;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class HomeViewModelTests : IDisposable
    {
        private readonly string _dir;

        public HomeViewModelTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-home-vm-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void StartsWithoutStatusLine()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: false);

            Assert.False(viewModel.HasStatusText);
            Assert.Equal(string.Empty, viewModel.StatusText);
        }

        [Fact]
        public async Task HomeShowsOnlyEnabledPluginWidgets()
        {
            var manager = new MoonLauncher.Plugins.L0.WidgetManager(
                Path.Combine(_dir, "widgets"),
                new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "widget-settings.json")));
            string source = Path.Combine(_dir, "widgets-plugin.json");
            File.WriteAllText(source,
                "{\"schema\":1,\"id\":\"sample\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[" +
                "{\"type\":\"widget\",\"id\":\"a\",\"title\":\"A\",\"slot\":\"home.right\"},{\"type\":\"widget\",\"id\":\"b\",\"title\":\"B\",\"slot\":\"home.right\"}]}");
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: false, widgetManager: manager);

            await manager.InstallAsync(source, CancellationToken.None);

            Assert.Empty(viewModel.PluginWidgets);
            Assert.False(viewModel.HasPluginWidgets);

            await manager.SetEnabledAsync("sample", "b", true, CancellationToken.None);

            var shown = Assert.Single(viewModel.PluginWidgets);
            Assert.Equal("b", shown.WidgetId);
            Assert.True(viewModel.HasPluginWidgets);

            await manager.UninstallAsync("sample", CancellationToken.None);

            Assert.Empty(viewModel.PluginWidgets);
            Assert.False(viewModel.HasPluginWidgets);
        }

        [Fact]
        public async Task LaunchWithoutVersionShowsEntry()
        {
            var dialogs = new FakeDialogService();
            HomeViewModel viewModel = CreateViewModel(dialogs, new FakeFilePickerService(), installVersion: false);

            await viewModel.LaunchAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Equal(L.Ui.HomeNoVersion, shown.Item2);
            Assert.False(viewModel.IsLaunching);
        }

        [Fact]
        public async Task LaunchWhileInstallingShowsBusyMessage()
        {
            var dialogs = new FakeDialogService();
            HomeViewModel viewModel = CreateViewModel(dialogs, new FakeFilePickerService(), installVersion: true);
            viewModel.IsInstallInProgress = () => true;

            await viewModel.LaunchAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Equal(L.Versions.InstallBusy, shown.Item2);
            Assert.False(viewModel.IsLaunching);
        }

        [Fact]
        public async Task LaunchWithoutAccountShowsEntry()
        {
            var dialogs = new FakeDialogService();
            HomeViewModel viewModel = CreateViewModel(dialogs, new FakeFilePickerService(), installVersion: true);

            await viewModel.LaunchAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Equal(L.Ui.HomeNoAccount, shown.Item2);
            Assert.False(viewModel.IsLaunching);
        }

        [Fact]
        public async Task ExportScriptWithoutVersionSkipsConfirm()
        {
            var dialogs = new FakeDialogService { ConfirmResult = true };
            var picker = new FakeFilePickerService { SaveResult = Path.Combine(_dir, "launch.bat") };
            HomeViewModel viewModel = CreateViewModel(dialogs, picker, installVersion: false);

            await viewModel.ExportScriptAsync();

            Assert.Empty(dialogs.Confirms);
            Assert.Null(picker.SavedDefaultName);
        }

        [Fact]
        public async Task ExportScriptCancelSaveWritesNothing()
        {
            var dialogs = new FakeDialogService { ConfirmResult = true };
            var picker = new FakeFilePickerService { SaveResult = null };
            HomeViewModel viewModel = CreateViewModel(dialogs, picker, installVersion: true, addAccount: true);

            await viewModel.ExportScriptAsync();

            var confirmed = Assert.Single(dialogs.Confirms);
            Assert.Equal(L.Ui.ScriptExportTitle, confirmed.Item1);
            Assert.Equal(L.Ui.ScriptExportWarning, confirmed.Item2);
            Assert.NotNull(picker.SavedDefaultName);
            Assert.Empty(dialogs.Messages);
        }

        [Fact]
        public async Task ExportScriptIncludesQuickPlayOnlyForSupportedReleaseAndValidTarget()
        {
            var dialogs = new FakeDialogService { ConfirmResult = true };
            string output = Path.Combine(_dir, "launch-quickplay");
            var picker = new FakeFilePickerService { SaveResult = output };
            var http = new FakeHttpClient();
            var java = new JavaManager(
                http,
                new Downloader(http, null),
                Path.Combine(_dir, "java"),
                null,
                () => Task.FromResult("java"));
            HomeViewModel viewModel = CreateViewModel(dialogs, picker, installVersion: true, addAccount: true, java: java);

            string gameDir = Path.Combine(_dir, "game");
            string versionJson = Path.Combine(gameDir, "versions", "1.20", "1.20.json");
            File.WriteAllText(versionJson,
                "{\"id\":\"1.20\",\"type\":\"release\",\"mainClass\":\"Main\",\"libraries\":[],\"arguments\":{\"game\":[]}}");
            string worldDir = Path.Combine(gameDir, "saves", "Survival World");
            Directory.CreateDirectory(worldDir);
            using (var store = new InstanceSettingsStore(new GameRepo(gameDir), "1.20"))
            {
                store.QuickPlayMode = "singleplayer";
                store.QuickPlayTarget = "Survival World";
                store.SaveNow();
            }

            // 1.20 正式版低于 1.20.1，不附加 Quick Play
            await viewModel.ExportScriptAsync();
            Assert.True(File.Exists(output), viewModel.StatusText);
            Assert.DoesNotContain("quickPlaySingleplayer", File.ReadAllText(output));

            // 1.20.1 且世界存在：脚本包含独立参数
            string dir1201 = Path.Combine(gameDir, "versions", "1.20.1");
            Directory.CreateDirectory(dir1201);
            versionJson = Path.Combine(dir1201, "1.20.1.json");
            File.WriteAllText(versionJson,
                "{\"id\":\"1.20.1\",\"type\":\"release\",\"mainClass\":\"Main\",\"libraries\":[],\"arguments\":{\"game\":[]}}");
            viewModel.RefreshInstalledVersions();
            viewModel.SelectedVersion = viewModel.Versions.Single(v => v.Id == "1.20.1");
            using (var store = new InstanceSettingsStore(new GameRepo(gameDir), "1.20.1"))
            {
                store.QuickPlayMode = "singleplayer";
                store.QuickPlayTarget = "Survival World";
                store.SaveNow();
            }
            File.Delete(output);
            await viewModel.ExportScriptAsync();
            Assert.True(File.Exists(output), viewModel.StatusText);
            string script = File.ReadAllText(output);
            Assert.Contains("quickPlaySingleplayer", script);
            Assert.Contains("Survival World", script);

            // 快照版本即使 id 为 1.21 也不附加
            File.WriteAllText(versionJson,
                "{\"id\":\"1.21\",\"type\":\"snapshot\",\"mainClass\":\"Main\",\"libraries\":[],\"arguments\":{\"game\":[]}}");
            File.Delete(output);
            await viewModel.ExportScriptAsync();
            Assert.True(File.Exists(output), viewModel.StatusText);
            Assert.DoesNotContain("quickPlaySingleplayer", File.ReadAllText(output));

            // 目标世界被删除后不附加
            File.WriteAllText(versionJson,
                "{\"id\":\"1.20.1\",\"type\":\"release\",\"mainClass\":\"Main\",\"libraries\":[],\"arguments\":{\"game\":[]}}");
            Directory.Delete(worldDir, true);
            File.Delete(output);
            await viewModel.ExportScriptAsync();
            Assert.True(File.Exists(output), viewModel.StatusText);
            Assert.DoesNotContain("quickPlaySingleplayer", File.ReadAllText(output));
        }

        [Fact]
        public async Task ExportScriptSkipsVersionRepair()
        {
            var dialogs = new FakeDialogService { ConfirmResult = true };
            string output = Path.Combine(_dir, "launch-script");
            var picker = new FakeFilePickerService { SaveResult = output };
            var installService = new FakeInstallService();
            var http = new FakeHttpClient();
            var java = new JavaManager(
                http,
                new Downloader(http, null),
                Path.Combine(_dir, "java"),
                null,
                () => Task.FromResult("java"));
            HomeViewModel viewModel = CreateViewModel(
                dialogs,
                picker,
                installVersion: true,
                addAccount: true,
                installService: installService,
                java: java);
            File.WriteAllText(
                Path.Combine(_dir, "game", "versions", "1.20", "1.20.json"),
                "{\"id\":\"1.20\",\"mainClass\":\"Main\",\"libraries\":[]}");

            await viewModel.ExportScriptAsync();

            Assert.Equal(0, installService.RepairCalls);
            Assert.True(File.Exists(output), viewModel.StatusText);
        }

        [Fact]
        public void IsVersionRunningUsesPlatformPathComparison()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: false);
            typeof(HomeViewModel).GetField("_runningVersionId", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(viewModel, "Fabric-1.20");
            typeof(HomeViewModel).GetField("_isGameRunning", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(viewModel, true);

            Assert.True(viewModel.IsVersionRunning("Fabric-1.20"));
            Assert.Equal(
                MoonLauncher.Core.Platform.PlatformInfo.PathComparison == StringComparison.OrdinalIgnoreCase,
                viewModel.IsVersionRunning("fabric-1.20"));

            typeof(HomeViewModel).GetField("_isGameRunning", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(viewModel, false);
            Assert.False(viewModel.IsVersionRunning("Fabric-1.20"));
        }

        [Fact]
        public async Task LaunchRepairForwardsWaitingNetworkToStatus()
        {
            bool repairStatusObserved = false;
            HomeViewModel viewModel = null;
            var installService = new FakeInstallService
            {
                RepairHandler = async (versionId, progress, cancellationToken) =>
                {
                    if (progress != null)
                    {
                        progress.Report(new InstallProgressInfo { Stage = L.Game.StageWaitingNetwork });
                        for (int i = 0; i < 200; i++)
                        {
                            if (viewModel != null && viewModel.StatusText == L.Game.StageWaitingNetwork)
                            {
                                repairStatusObserved = true;
                                return;
                            }

                            await Task.Delay(10);
                        }
                    }
                },
            };
            var http = new FakeHttpClient();
            var java = new JavaManager(
                http,
                new Downloader(http, null),
                Path.Combine(_dir, "java"),
                null,
                () => Task.FromResult("java"));
            viewModel = CreateViewModel(
                new FakeDialogService(),
                new FakeFilePickerService(),
                installVersion: true,
                addAccount: true,
                installService: installService,
                java: java);
            File.WriteAllText(
                Path.Combine(_dir, "game", "versions", "1.20", "1.20.json"),
                "{\"id\":\"1.20\",\"mainClass\":\"Main\",\"libraries\":[]}");
            System.Reflection.MethodInfo prepare = typeof(HomeViewModel).GetMethod(
                "PrepareLaunchAsync",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            Task preparation = (Task)prepare.Invoke(viewModel, new object[] { CancellationToken.None, true });
            await preparation;

            Assert.Equal(1, installService.RepairCalls);
            Assert.True(repairStatusObserved);
        }

        [Fact]
        public async Task PrepareLaunchAppliesInstanceOverridesAndAppendsArguments()
        {
            string gameDir = Path.Combine(_dir, "game");
            Directory.CreateDirectory(Path.Combine(gameDir, "versions", "1.20"));
            File.WriteAllText(
                Path.Combine(gameDir, "versions", "1.20", "1.20.json"),
                "{\"id\":\"1.20\",\"mainClass\":\"Main\",\"minecraftArguments\":\"--username ${auth_player_name} --gameDir \\\"${game_directory}\\\"\",\"libraries\":[],\"javaVersion\":{\"majorVersion\":21}}");

            string globalJava = Path.Combine(_dir, "global-java", "javaw.exe");
            string instanceJava = Path.Combine(_dir, "instance-java", "javaw.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(globalJava));
            Directory.CreateDirectory(Path.GetDirectoryName(instanceJava));
            File.WriteAllText(globalJava, "global");
            File.WriteAllText(instanceJava, "instance");

            using (var global = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json")))
            {
                global.Set("launch.javaPath", globalJava);
                global.Set("launch.memoryAuto", false);
                global.Set("launch.memoryMb", 2048);
                global.Set("launch.fullscreen", true);
                global.Set("launch.windowWidth", 1280);
                global.Set("launch.windowHeight", 720);
                global.Set("launch.windowTitle", "Global {version}");
                global.Set("launch.jvmArgs", "-Dglobal=1");
                global.Set("launch.gameArgs", "--globalGame one");
                global.SaveNow();
            }

            using (var instance = new MoonLauncher.Core.Settings.InstanceSettingsStore(new GameRepo(gameDir), "1.20"))
            {
                instance.JavaPath = instanceJava;
                instance.MemoryAuto = false;
                instance.MemoryMb = 6144;
                instance.WindowMode = "windowed";
                instance.WindowWidth = 1920;
                instance.WindowHeight = 1080;
                instance.WindowTitle = "Instance {version}";
                instance.JvmArgs = "-Dinstance=1";
                instance.GameArgs = "--instanceGame two";
                instance.QuickPlayMode = "singleplayer";
                instance.Gc = "zgc";
                instance.SaveNow();
            }

            var http = new FakeHttpClient();
            var java = new JavaManager(http, new Downloader(http, null), Path.Combine(_dir, "java"), null, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.3"),
            };
            HomeViewModel viewModel = CreateViewModel(
                new FakeDialogService(), new FakeFilePickerService(), installVersion: false, addAccount: true, java: java);

            object plan = await InvokePrepareLaunchAsync(viewModel);
            var options = (LaunchOptions)GetPlanProperty(plan, "Options");

            Assert.Equal(instanceJava, (string)GetPlanProperty(plan, "Java"));
            Assert.Equal(6144, options.MemoryMb);
            Assert.False(options.Fullscreen);
            Assert.Equal(1920, options.WindowWidth);
            Assert.Equal(1080, options.WindowHeight);
            Assert.Equal("Instance 1.20", options.WindowTitle);
            Assert.Equal("-Dglobal=1 -Dinstance=1", options.ExtraJvmArgs);
            Assert.Equal("--globalGame one --instanceGame two", options.ExtraGameArgs);
            Assert.Equal("zgc", options.Gc);

            var launcher = new LaunchService(gameDir);
            List<string> args = launcher.BuildArguments(
                (VersionInfo)GetPlanProperty(plan, "Info"),
                (IGameSession)GetPlanProperty(plan, "Session"),
                options);
            Assert.Contains("-Xmx6144m", args);
            Assert.Contains("-Dglobal=1", args);
            Assert.Contains("-Dinstance=1", args);
            Assert.Contains("--globalGame", args);
            Assert.Contains("--instanceGame", args);
            Assert.Equal(1920, int.Parse(args[args.IndexOf("--width") + 1]));
            Assert.Equal(1080, int.Parse(args[args.IndexOf("--height") + 1]));
            Assert.Equal("Instance 1.20", args[args.IndexOf("--title") + 1]);
            Assert.Contains("-XX:+UseZGC", args);
            Assert.DoesNotContain("-XX:+UseG1GC", args);
            Assert.Single(args, a => a.StartsWith("-XX:+Use", StringComparison.Ordinal) && a.EndsWith("GC", StringComparison.Ordinal));
            Assert.DoesNotContain(args, a => a.IndexOf("quickPlay", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [Fact]
        public async Task PrepareLaunchFallsBackToGlobalWhenInstanceValuesAreMissing()
        {
            string gameDir = Path.Combine(_dir, "game");
            Directory.CreateDirectory(Path.Combine(gameDir, "versions", "1.20"));
            File.WriteAllText(
                Path.Combine(gameDir, "versions", "1.20", "1.20.json"),
                "{\"id\":\"1.20\",\"mainClass\":\"Main\",\"libraries\":[]}");

            string globalJava = Path.Combine(_dir, "global-java", "javaw.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(globalJava));
            File.WriteAllText(globalJava, "global");

            using (var global = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json")))
            {
                global.Set("launch.javaPath", globalJava);
                global.Set("launch.memoryAuto", false);
                global.Set("launch.memoryMb", 3072);
                global.Set("launch.fullscreen", true);
                global.Set("launch.windowTitle", "Global {version}");
                global.Set("launch.jvmArgs", "-DglobalOnly=1");
                global.SaveNow();
            }

            using (var instance = new MoonLauncher.Core.Settings.InstanceSettingsStore(new GameRepo(gameDir), "1.20"))
            {
                instance.WindowMode = "windowed";
                instance.SaveNow();
            }

            var http = new FakeHttpClient();
            using (var sharedSettings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json")))
            {
                var java = new JavaManager(http, new Downloader(http, sharedSettings), Path.Combine(_dir, "java"), sharedSettings, null)
                {
                    ProbeVersionOverride = _ => Task.FromResult("17.0.9"),
                };
                HomeViewModel viewModel = CreateViewModel(
                    new FakeDialogService(), new FakeFilePickerService(), installVersion: false, addAccount: true, java: java);

                object plan = await InvokePrepareLaunchAsync(viewModel);
                var options = (LaunchOptions)GetPlanProperty(plan, "Options");

                Assert.Equal(globalJava, (string)GetPlanProperty(plan, "Java"));
                Assert.Equal(3072, options.MemoryMb);
                Assert.False(options.Fullscreen);
                Assert.Equal(1280, options.WindowWidth);
                Assert.Equal(720, options.WindowHeight);
                Assert.Equal("Global 1.20", options.WindowTitle);
                Assert.Equal("-DglobalOnly=1", options.ExtraJvmArgs);
                Assert.Equal(string.Empty, options.ExtraGameArgs);
                Assert.Null(options.Gc);
                List<string> args = new LaunchService(gameDir).BuildArguments(
                    (VersionInfo)GetPlanProperty(plan, "Info"),
                    (IGameSession)GetPlanProperty(plan, "Session"),
                    options);
                Assert.Contains("-XX:+UseG1GC", args);
            }
        }

        [Fact]
        public async Task ExportScriptUsesInstanceLaunchOverrides()
        {
            string gameDir = Path.Combine(_dir, "game");
            Directory.CreateDirectory(Path.Combine(gameDir, "versions", "1.20"));
            File.WriteAllText(
                Path.Combine(gameDir, "versions", "1.20", "1.20.json"),
                "{\"id\":\"1.20\",\"mainClass\":\"Main\",\"libraries\":[]}");
            string instanceJava = Path.Combine(_dir, "instance-java", "javaw.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(instanceJava));
            File.WriteAllText(instanceJava, "instance");

            using (var instance = new MoonLauncher.Core.Settings.InstanceSettingsStore(new GameRepo(gameDir), "1.20"))
            {
                instance.JavaPath = instanceJava;
                instance.MemoryAuto = false;
                instance.MemoryMb = 5120;
                instance.WindowTitle = "Script {version}";
                instance.Gc = "shenandoahgc";
                instance.SaveNow();
            }

            var http = new FakeHttpClient();
            var java = new JavaManager(http, new Downloader(http, null), Path.Combine(_dir, "java"), null, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("8.0.1"),
            };
            var dialogs = new FakeDialogService { ConfirmResult = true };
            var picker = new FakeFilePickerService { SaveResult = Path.Combine(_dir, "launch-script.txt") };
            HomeViewModel viewModel = CreateViewModel(
                dialogs, picker, installVersion: false, addAccount: true, java: java);

            await viewModel.ExportScriptAsync();

            string script = File.ReadAllText(picker.SaveResult);
            Assert.Contains("-Xmx5120m", script);
            Assert.Contains("--title", script);
            Assert.Contains("Script 1.20", script);
            Assert.Contains(instanceJava, script);
            Assert.Contains("-XX:+UseShenandoahGC", script);
            Assert.DoesNotContain("-XX:+UseG1GC", script);
        }

        [Fact]
        public async Task PrepareLaunchHonorsExplicitGlobalExtraGcOverInstanceGc()
        {
            string gameDir = Path.Combine(_dir, "game");
            Directory.CreateDirectory(Path.Combine(gameDir, "versions", "1.20"));
            File.WriteAllText(
                Path.Combine(gameDir, "versions", "1.20", "1.20.json"),
                "{\"id\":\"1.20\",\"mainClass\":\"Main\",\"minecraftArguments\":\"\",\"libraries\":[]}");
            string instanceJava = Path.Combine(_dir, "instance-java", "javaw.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(instanceJava));
            File.WriteAllText(instanceJava, "instance");

            using (var global = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json")))
            {
                global.Set("launch.jvmArgs", "-XX:+UseG1GC");
                global.SaveNow();
            }

            using (var instance = new MoonLauncher.Core.Settings.InstanceSettingsStore(new GameRepo(gameDir), "1.20"))
            {
                instance.JavaPath = instanceJava;
                instance.Gc = "zgc";
                instance.SaveNow();
            }

            var http = new FakeHttpClient();
            var java = new JavaManager(http, new Downloader(http, null), Path.Combine(_dir, "java"), null, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.3"),
            };
            HomeViewModel viewModel = CreateViewModel(
                new FakeDialogService(), new FakeFilePickerService(), installVersion: false, addAccount: true, java: java);

            object plan = await InvokePrepareLaunchAsync(viewModel);
            List<string> args = new LaunchService(gameDir).BuildArguments(
                (VersionInfo)GetPlanProperty(plan, "Info"),
                (IGameSession)GetPlanProperty(plan, "Session"),
                (LaunchOptions)GetPlanProperty(plan, "Options"));

            Assert.Contains("-XX:+UseG1GC", args);
            Assert.DoesNotContain("-XX:+UseZGC", args);
        }

        private static async Task<object> InvokePrepareLaunchAsync(HomeViewModel viewModel)
        {
            System.Reflection.MethodInfo prepare = typeof(HomeViewModel).GetMethod(
                "PrepareLaunchAsync",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Task task = (Task)prepare.Invoke(viewModel, new object[] { CancellationToken.None, false });
            await task.ConfigureAwait(false);
            return task.GetType().GetProperty("Result").GetValue(task);
        }

        private static object GetPlanProperty(object plan, string name)
        {
            return plan.GetType().GetProperty(name).GetValue(plan);
        }

        [Fact]
        public void AccountManagerCommandClosesMenuAndRequestsDialog()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: false);
            bool requested = false;
            viewModel.OpenAccountManagerRequested = () => requested = true;
            viewModel.ToggleAccountMenuCommand.Execute(null);
            Assert.True(viewModel.IsAccountMenuOpen);

            viewModel.OpenAccountManagerCommand.Execute(null);

            Assert.False(viewModel.IsAccountMenuOpen);
            Assert.True(requested);
        }

        [Fact]
        public void AccountDropDownSwitchesSelectionAndCloses()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(),
                installVersion: false, addAccount: true, addSecondAccount: true);
            viewModel.ToggleAccountMenuCommand.Execute(null);

            viewModel.Accounts[1].SelectCommand.Execute(null);

            Assert.Equal("Alex", viewModel.SelectedAccountName);
            Assert.False(viewModel.IsAccountMenuOpen);
            Assert.False(viewModel.Accounts[0].IsCurrent);
            Assert.True(viewModel.Accounts[1].IsCurrent);
        }

        [Fact]
        public void NewProfileCommandClosesMenuAndRequestsAddDialog()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: false);
            bool requested = false;
            viewModel.OpenNewAccountRequested = () => requested = true;
            viewModel.ToggleAccountMenuCommand.Execute(null);

            viewModel.OpenNewAccountDialogCommand.Execute(null);

            Assert.True(requested);
            Assert.False(viewModel.IsAccountMenuOpen);
        }

        [Fact]
        public void OfflineSkinSelectionPersists()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(),
                installVersion: false, addAccount: true);
            string id = viewModel.Accounts[0].Account.Id;

            viewModel.Accounts[0].SelectAlexCommand.Execute(null);

            var store = new AccountStore(new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json")),
                new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            Assert.Equal(SkinService.Alex, Assert.IsType<OfflineAccount>(store.Get(id)).Skin);
            Assert.Equal(2, viewModel.Accounts[0].Avatar[0]);
            Assert.False(viewModel.IsAccountMenuOpen);
        }

        [Fact]
        public void CurrentVersionCardAndRowExposeSelection()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: true);

            Assert.Equal("1.20", viewModel.SelectedVersionName);
            Assert.Equal(L.Versions.LoaderVanilla, viewModel.SelectedVersionLoaderLabel);
            Assert.True(viewModel.FilteredVersions[0].IsCurrent);

            viewModel.OpenCurrentVersionCommand.Execute(null);
            Assert.True(viewModel.IsVersionMenuOpen);
            viewModel.SelectedVersionItem = viewModel.FilteredVersions[0];
            Assert.False(viewModel.IsVersionMenuOpen);
        }

        [Fact]
        public void EmptyCurrentVersionCardNavigatesToDownload()
        {
            var navigation = new FakeNavigationService();
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(),
                installVersion: false, navigation: navigation);

            Assert.Equal(L.Ui.HomeDownloadVersion, viewModel.SelectedVersionName);
            Assert.NotEqual(L.Ui.HomeNoVersion, viewModel.SelectedVersionName);

            viewModel.OpenCurrentVersionCommand.Execute(null);

            Assert.Equal(MoonLauncher.ViewModels.Ui.PageKeys.Download, navigation.CurrentPageKey);
            Assert.False(viewModel.IsVersionMenuOpen);
        }

        [Fact]
        public void OpenSelectedInstanceOrDownloadOpensDialogWhenSelected()
        {
            var navigation = new FakeNavigationService();
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(),
                installVersion: true, navigation: navigation);

            viewModel.OpenSelectedInstanceOrDownloadCommand.Execute(null);

            Assert.True(viewModel.IsInstanceDialogOpen);
            Assert.Null(navigation.CurrentPageKey);
        }

        [Fact]
        public void OpenSelectedInstanceOrDownloadNavigatesWhenEmpty()
        {
            var navigation = new FakeNavigationService();
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(),
                installVersion: false, navigation: navigation);

            viewModel.OpenSelectedInstanceOrDownloadCommand.Execute(null);

            Assert.False(viewModel.IsInstanceDialogOpen);
            Assert.Equal(MoonLauncher.ViewModels.Ui.PageKeys.Download, navigation.CurrentPageKey);
        }

        [Fact]
        public void RefreshKeepsSelectedVersion()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: true);

            Assert.NotNull(viewModel.SelectedVersion);
            Assert.Equal("1.20", viewModel.SelectedVersion.Id);

            viewModel.SelectedVersion = null;
            viewModel.RefreshInstalledVersions();

            Assert.NotNull(viewModel.SelectedVersion);
            Assert.Equal("1.20", viewModel.SelectedVersion.Id);
        }

        [Fact]
        public void InstanceDialogShowsSelectedVersion()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: true);
            InstalledVersion version = Assert.Single(viewModel.Versions);

            viewModel.OpenInstanceDialogCommand.Execute(version);

            Assert.True(viewModel.IsInstanceDialogOpen);
            Assert.Equal("1.20", viewModel.InstanceName);
            Assert.Equal(L.Versions.LoaderVanilla, viewModel.InstanceLoaderText);
            Assert.Equal(L.Versions.StateIncomplete, viewModel.InstanceStateText);
            Assert.EndsWith(Path.Combine("versions", "1.20"), viewModel.InstancePath);

            viewModel.CloseInstanceDialogCommand.Execute(null);

            Assert.False(viewModel.IsInstanceDialogOpen);
        }

        [Fact]
        public async Task InstanceDialogDeleteCallsInstallService()
        {
            var installService = new FakeInstallService();
            var dialogs = new FakeDialogService { ConfirmResult = true };
            HomeViewModel viewModel = CreateViewModel(dialogs, new FakeFilePickerService(), installVersion: true,
                installService: installService);
            string toast = null;
            viewModel.ToastRequested = message => toast = message;
            viewModel.OpenInstanceDialogCommand.Execute(viewModel.Versions[0]);

            await viewModel.DeleteInstanceAsync();

            Assert.Single(installService.DeleteCalls);
            Assert.Equal("1.20", installService.DeleteCalls[0]);
            Assert.False(viewModel.IsInstanceDialogOpen);
            Assert.Equal(string.Format(L.Versions.Deleted, "1.20"), toast);
        }

        [Fact]
        public void InstanceDialogOpenFolderUsesVersionDir()
        {
            var shell = new FakeShellService();
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(),
                installVersion: true, shell: shell);
            viewModel.OpenInstanceDialogCommand.Execute(viewModel.Versions[0]);

            viewModel.OpenInstanceFolderCommand.Execute(null);

            Assert.Single(shell.OpenedFolders);
            Assert.EndsWith(Path.Combine("versions", "1.20"), shell.OpenedFolders[0]);
        }

        [Fact]
        public async Task AutomaticJavaDownloadUsesSharedTaskAndLaunchWaitsForCancellation()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var http = new FakeHttpClient { OpenRangeDelayMilliseconds = 10000 };
            string manifestUrl = "https://piston-meta.mojang.com/v1/packages/rt/manifest.json";
            string rawUrl = "https://piston-data.mojang.com/v1/objects/java";
            string exeName = MoonLauncher.Core.Platform.PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "runtime/bin/" + exeName;
            byte[] content = System.Text.Encoding.UTF8.GetBytes("java-binary");
            http.Texts["https://bmclapi2.bangbang93.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] =
                "{\"" + JavaRuntime.PlatformKey() + "\":{\"java-runtime-gamma\":[{\"version\":{\"name\":\"21.0.1\"},\"manifest\":{\"url\":\"" + manifestUrl + "\"}}]}}";
            http.Texts[manifestUrl] = "{\"files\":{\"" + relative + "\":{\"type\":\"file\",\"executable\":true,\"downloads\":{\"raw\":{\"url\":\"" + rawUrl + "\",\"sha1\":\"" + FileHash.Sha1Hex(content) + "\",\"size\":" + content.Length + "}}}}}";
            http.Blobs[rawUrl] = content;
            http.Blobs["https://bmclapi2.bangbang93.com/v1/objects/java"] = content;
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "java-task-settings.json"));
            var java = new JavaManager(http, new Downloader(http, settings), Path.Combine(_dir, "task-java"), settings, () => Task.FromResult<string>(null));
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: true,
                addAccount: true, java: java, tasks: tasks);
            File.WriteAllText(Path.Combine(_dir, "game", "versions", "1.20", "1.20.json"),
                "{\"id\":\"1.20\",\"javaVersion\":{\"component\":\"java-runtime-gamma\",\"majorVersion\":21}}");

            Task launch = viewModel.LaunchAsync();
            for (int i = 0; i < 200 && (tasks.GetActiveTasks().Count != 1 || http.MaxActiveRanges != 1); i++)
            {
                await Task.Delay(10);
            }

            Assert.Single(tasks.GetActiveTasks());
            Assert.Equal(1, http.MaxActiveRanges);
            viewModel.CancelLaunchCommand.Execute(null);
            await launch;
            for (int i = 0; i < 200 && tasks.GetHistory().Count != 1; i++)
            {
                await Task.Delay(10);
            }

            Assert.Equal(TaskState.Cancelled, Assert.Single(tasks.GetHistory()).State);
            Assert.False(viewModel.IsPreparing);
            Assert.False(viewModel.IsGameRunning);
            Assert.False(viewModel.IsLaunching);
        }

        [Fact]
        public async Task LaunchFailureResetsStateThroughDispatcher()
        {
            var dialogs = new FakeDialogService();
            var dispatcher = new RecordingDispatcher();
            // 无可用 Java 且 FakeHttpClient 无路由，Java 解析必然失败
            HomeViewModel viewModel = CreateViewModel(dialogs, new FakeFilePickerService(),
                installVersion: true, addAccount: true, dispatcher: dispatcher);

            await viewModel.LaunchAsync();

            Assert.False(viewModel.IsPreparing);
            Assert.False(viewModel.IsLaunching);
            Assert.False(viewModel.IsGameRunning);
            Assert.Contains(dialogs.Messages, m => m.Item2.StartsWith(L.Launch.StartFailed, StringComparison.Ordinal));
            Assert.True(dispatcher.PostCount > 0);
        }

        [Fact]
        public async Task ChangeAndResetVersionIconUpdatesRow()
        {
            var picker = new FakeFilePickerService();
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), picker, installVersion: true);
            string source = Path.Combine(_dir, "icon.png");
            File.WriteAllBytes(source, new byte[] { 0x89, 0x50, 0x4E, 0x47, 1 });
            picker.FileResult = source;
            HomeVersionItem row = viewModel.FilteredVersions[0];
            Assert.False(row.HasIcon);

            await viewModel.ChangeVersionIconAsync(row);

            Assert.True(viewModel.FilteredVersions[0].HasIcon);

            viewModel.ResetVersionIconCommand.Execute(viewModel.FilteredVersions[0]);

            Assert.False(viewModel.FilteredVersions[0].HasIcon);
        }

        [Fact]
        public void ModdedVersionUsesLoaderIconWhileVanillaKeepsCategoryIcon()
        {
            string fabricDir = Path.Combine(_dir, "game", "versions", "1.20-fabric");
            Directory.CreateDirectory(fabricDir);
            File.WriteAllText(
                Path.Combine(fabricDir, "1.20-fabric.json"),
                "{\"id\":\"1.20-fabric\",\"inheritsFrom\":\"1.20\",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.16.0\"}]}");
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: true);

            HomeVersionItem fabric = viewModel.FilteredVersions.Single(v => v.Id == "1.20-fabric");
            HomeVersionItem vanilla = viewModel.FilteredVersions.Single(v => v.Id == "1.20");

            Assert.Equal(LoaderIcons.FabricAsset, fabric.IconAsset);
            Assert.True(fabric.HasDefaultIcon);
            Assert.False(fabric.HasVectorIcon);
            Assert.Equal(GameVersionIcons.ReleaseAsset, vanilla.IconAsset);

            viewModel.SelectedVersionItem = fabric;
            Assert.Equal(LoaderIcons.FabricAsset, viewModel.SelectedVersionIconAsset);
        }

        [Fact]
        public async Task ChangeVersionIconDecodesAndCachesSelectedIcon()
        {
            var picker = new FakeFilePickerService();
            var decoder = new RecordingImageDecoder { DecodeResult = new byte[] { 0x89, 0x50, 0x4E, 0x47, 9 } };
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), picker, installVersion: true, imageDecoder: decoder);
            string source = Path.Combine(_dir, "large.jpg");
            byte[] sourceBytes = { 0xFF, 0xD8, 0xFF, 0xE0, 8, 8 };
            File.WriteAllBytes(source, sourceBytes);
            picker.FileResult = source;

            await viewModel.ChangeVersionIconAsync(viewModel.FilteredVersions[0]);

            Assert.Equal(1, decoder.DecodeCalls);
            Assert.Equal(128, decoder.MaxWidth);
            Assert.Equal(sourceBytes, decoder.Source);
            Assert.Equal(decoder.DecodeResult, viewModel.SelectedVersionIcon);
            Assert.Same(viewModel.SelectedVersionIcon, viewModel.FilteredVersions[0].Icon);
            byte[] cached = viewModel.SelectedVersionIcon;
            string stored = Path.Combine(_dir, "game", "versions", "1.20", "icon.png");
            File.WriteAllBytes(stored, new byte[] { 0x89, 0x50, 0x4E, 0x47, 10 });
            Assert.Same(cached, viewModel.SelectedVersionIcon);
            Assert.Equal(decoder.DecodeResult, viewModel.SelectedVersionIcon);
        }

        [Fact]
        public async Task ChangeVersionIconDecodeFailureKeepsExistingIcon()
        {
            var picker = new FakeFilePickerService();
            var dialogs = new FakeDialogService();
            var decoder = new RecordingImageDecoder { DecodeResult = null };
            HomeViewModel viewModel = CreateViewModel(dialogs, picker, installVersion: true, imageDecoder: decoder);
            string source = Path.Combine(_dir, "broken.png");
            File.WriteAllBytes(source, new byte[] { 0x89, 0x50, 0x4E, 0x47, 1 });
            picker.FileResult = source;

            await viewModel.ChangeVersionIconAsync(viewModel.FilteredVersions[0]);

            Assert.Equal(L.Versions.IconInvalid, Assert.Single(dialogs.Messages).Item2);
            Assert.False(viewModel.FilteredVersions[0].HasIcon);
            Assert.Null(viewModel.SelectedVersionIcon);
        }

        [Fact]
        public void LargeGameLogBatchIsBoundedAndKeepsNewestLines()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: false);
            System.Reflection.MethodInfo append = GetGameLogMethod("AppendGameLog");
            System.Reflection.MethodInfo flush = GetGameLogMethod("FlushGameLog");
            string last = null;
            for (int i = 0; i < 12000; i++)
            {
                last = "line-" + i.ToString("D6") + "-" + new string('x', 24);
                append.Invoke(viewModel, new object[] { last });
            }

            flush.Invoke(viewModel, null);

            Assert.InRange(viewModel.GameLog.Length, 131000, 131072);
            Assert.EndsWith(last, viewModel.GameLog);
        }

        [Fact]
        public void OversizedGameLogLineKeepsOnlyTail()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: false);
            string line = new string('a', 140000) + "tail";

            GetGameLogMethod("AppendGameLog").Invoke(viewModel, new object[] { line });
            GetGameLogMethod("FlushGameLog").Invoke(viewModel, null);

            Assert.Equal(131072, viewModel.GameLog.Length);
            Assert.EndsWith("tail", viewModel.GameLog);
            Assert.DoesNotContain("tail", viewModel.GameLog.Substring(0, viewModel.GameLog.Length - 4));
        }

        [Fact]
        public void ClearGameLogDropsBufferedAndPendingText()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: false);
            System.Reflection.MethodInfo append = GetGameLogMethod("AppendGameLog");
            System.Reflection.MethodInfo flush = GetGameLogMethod("FlushGameLog");
            System.Reflection.MethodInfo clear = GetGameLogMethod("ClearGameLog");
            append.Invoke(viewModel, new object[] { "old" });
            flush.Invoke(viewModel, null);
            append.Invoke(viewModel, new object[] { "pending" });

            clear.Invoke(viewModel, null);
            flush.Invoke(viewModel, null);

            Assert.Equal(string.Empty, viewModel.GameLog);
            Assert.False(viewModel.HasGameLog);
            append.Invoke(viewModel, new object[] { "fresh" });
            flush.Invoke(viewModel, null);
            Assert.Equal("fresh", viewModel.GameLog);
        }

        private static System.Reflection.MethodInfo GetGameLogMethod(string name)
        {
            return typeof(HomeViewModel).GetMethod(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        }

        private HomeViewModel CreateViewModel(FakeDialogService dialogs, FakeFilePickerService picker, bool installVersion,
            bool addAccount = false, IInstallService installService = null, IShellService shell = null, IUiDispatcher dispatcher = null,
            bool addSecondAccount = false, INavigationService navigation = null, IImageDecoder imageDecoder = null,
            JavaManager java = null, ITaskService tasks = null, MoonLauncher.Abstractions.Plugins.IWidgetManager widgetManager = null)
        {
            string gameDir = Path.Combine(_dir, "game");
            Directory.CreateDirectory(gameDir);
            if (installVersion)
            {
                string versionDir = Path.Combine(gameDir, "versions", "1.20");
                Directory.CreateDirectory(versionDir);
                File.WriteAllText(Path.Combine(versionDir, "1.20.json"), "{}");
            }

            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(settings, new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            if (addAccount)
            {
                store.Add(new OfflineAccount("Steve"));
            }

            if (addSecondAccount)
            {
                store.Add(new OfflineAccount("Alex"));
            }

            var accountService = new AccountService(store);
            var http = new FakeHttpClient();
            var viewModel = new HomeViewModel(
                dispatcher ?? new InlineDispatcher(),
                new GameRepo(gameDir),
                accountService,
                new MicrosoftAuth(http),
                new LaunchService(gameDir),
                java ?? new JavaManager(http, new Downloader(http, settings), Path.Combine(_dir, "java"), settings, null),
                new CrashAnalyzer(),
                settings,
                dialogs,
                picker,
                shell,
                navigation,
                installService,
                new FakeAvatarService(),
                imageDecoder ?? new FakeImageDecoder(),
                tasks,
                widgetManager);
            return viewModel;
        }

        private sealed class FakeAvatarService : IAvatarService
        {
            public event Action<IAccount> Changed
            {
                add { }
                remove { }
            }

            public Task<byte[]> GetAvatarAsync(IAccount account, CancellationToken cancellationToken)
            {
                return Task.FromResult<byte[]>(null);
            }

            public byte[] GetCustomAvatar(IAccount account)
            {
                return null;
            }

            public byte[] ReadCustomAvatar(string sourcePath)
            {
                return File.ReadAllBytes(sourcePath);
            }

            public void SaveAvatar(IAccount account, byte[] avatar)
            {
            }

            public void SaveCustomAvatar(IAccount account, byte[] avatar)
            {
            }

            public void ResetCustomAvatar(IAccount account)
            {
            }

            public void ClearCache(IAccount account)
            {
            }
        }

        private sealed class FakeImageDecoder : IImageDecoder
        {
            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
            {
                return Task.FromResult(source);
            }

            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
            {
                return Task.FromResult(new byte[] { (byte)(alex ? 2 : 1) });
            }
        }

        private sealed class RecordingImageDecoder : IImageDecoder
        {
            public byte[] DecodeResult;
            public byte[] Source;
            public int MaxWidth;
            public int DecodeCalls;

            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
            {
                DecodeCalls++;
                Source = source;
                MaxWidth = maxWidth;
                return Task.FromResult(DecodeResult);
            }

            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
            {
                return Task.FromResult(new byte[] { (byte)(alex ? 2 : 1) });
            }
        }

        private sealed class FakeNavigationService : INavigationService
        {
            public event Action CurrentPageChanged
            {
                add { }
                remove { }
            }

            public string CurrentPageKey { get; private set; }

            public bool CanGoBack { get { return false; } }

            public void NavigateTo(string pageKey)
            {
                CurrentPageKey = pageKey;
            }

            public void Back()
            {
            }
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread
            {
                get { return true; }
            }

            public void Post(Action action)
            {
                action();
            }

            public void Send(Action action)
            {
                action();
            }
        }

        // 同步执行但记录 Post 次数，验证失败路径的状态复位经过 dispatcher
        private sealed class RecordingDispatcher : IUiDispatcher
        {
            public int PostCount { get; private set; }

            public bool IsUiThread
            {
                get { return true; }
            }

            public void Post(Action action)
            {
                PostCount++;
                action();
            }

            public void Send(Action action)
            {
                action();
            }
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
                return Task.FromResult<string>(null);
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

            public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion,
                CancellationToken cancellationToken)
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

            public void OpenUrl(string url)
            {
            }

            public void OpenFolder(string path)
            {
                OpenedFolders.Add(path);
            }

            public Task<bool> RegisterProtocolAsync(string scheme)
            {
                return Task.FromResult(false);
            }

            public bool TryMoveToRecycle(string path)
            {
                return false;
            }
        }

        private sealed class FakeDialogService : IDialogService
        {
            public readonly List<Tuple<string, string>> Messages = new List<Tuple<string, string>>();
            public readonly List<Tuple<string, string>> Confirms = new List<Tuple<string, string>>();
            public bool ConfirmResult;

            public Task ShowMessageAsync(string title, string message)
            {
                Messages.Add(Tuple.Create(title, message));
                return Task.CompletedTask;
            }

            public Task<bool> ShowRetryAsync(string title, string message, string retryText)
            {
                return Task.FromResult(false);
            }

            public Task<bool> ShowConfirmAsync(string title, string message)
            {
                Confirms.Add(Tuple.Create(title, message));
                return Task.FromResult(ConfirmResult);
            }

            public Task ShowCrashAsync(CrashReport report)
            {
                return Task.CompletedTask;
            }
        }

        private sealed class FakeFilePickerService : IFilePickerService
        {
            public string SaveResult;
            public string SavedDefaultName;
            public string FileResult;

            public Task<string> PickFileAsync(string filters)
            {
                return Task.FromResult(FileResult);
            }

            public Task<string> PickFolderAsync()
            {
                return Task.FromResult<string>(null);
            }

            public Task<string> SaveFileAsync(string defaultName)
            {
                SavedDefaultName = defaultName;
                return Task.FromResult(SaveResult);
            }
        }
    }
}
