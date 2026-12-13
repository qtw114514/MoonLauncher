using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Settings;
using MoonLauncher.Tests.Content;
using MoonLauncher.ViewModels.Game;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class VersionContentViewModelTests : IDisposable
    {
        private readonly string _dir = ContentTestFiles.TempDir();
        private readonly GameRepo _repo;
        private readonly CoreSettings _settings;
        private readonly FakeDialogs _dialogs = new FakeDialogs();
        private readonly FakeShell _shell = new FakeShell();

        public VersionContentViewModelTests()
        {
            _repo = new GameRepo(Path.Combine(_dir, "game"));
            Directory.CreateDirectory(_repo.VersionDir("1.20"));
            File.WriteAllText(_repo.VersionJsonPath("1.20"), "{}");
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
        public async Task SearchAndPackTypeFilterNarrowVisibleItems()
        {
            string versionDir = _repo.VersionDir("1.20");
            Directory.CreateDirectory(Path.Combine(versionDir, "mods"));
            Directory.CreateDirectory(Path.Combine(versionDir, "resourcepacks"));
            ContentTestFiles.WriteJar(Path.Combine(versionDir, "mods", "alpha.jar"), "fabric.mod.json", "{\"id\":\"alpha\"}");
            ContentTestFiles.WriteJar(Path.Combine(versionDir, "mods", "beta.jar.disabled"), "fabric.mod.json", "{\"id\":\"beta\"}");
            ContentTestFiles.WriteZip(Path.Combine(versionDir, "resourcepacks", "faithful.zip"));
            Directory.CreateDirectory(Path.Combine(versionDir, "shaderpacks", "complementary"));

            VersionContentViewModel vm = CreateViewModel();
            await WaitForIdle(vm);
            Assert.Equal(2, vm.Mods.Count);
            Assert.Equal(2, vm.Packs.Count);
            Assert.False(vm.IsModsEmpty);
            Assert.False(vm.IsPacksEmpty);

            vm.ModSearchText = "beta";
            Assert.Single(vm.Mods);
            Assert.Equal("beta.jar.disabled", vm.Mods[0].FileName);
            Assert.False(vm.Mods[0].Enabled);

            vm.ModSearchText = "missing";
            Assert.Empty(vm.Mods);
            Assert.True(vm.IsModsEmpty);
            Assert.Equal(L.VersionSettings.NoMatchingItems, vm.ModsEmptyText);

            vm.PackFilter = "shaderpacks";
            Assert.Single(vm.Packs);
            Assert.Equal(LocalContentKind.ShaderPack, vm.Packs[0].Kind);
            Assert.True(vm.Packs[0].IsDirectory);

            vm.PackFilter = "resourcepacks";
            Assert.Single(vm.Packs);
            Assert.Equal("faithful.zip", vm.Packs[0].FileName);
        }

        [Fact]
        public async Task DeleteRequiresConfirmationBeforeRemovingFile()
        {
            string versionDir = _repo.VersionDir("1.20");
            Directory.CreateDirectory(Path.Combine(versionDir, "mods"));
            string jar = Path.Combine(versionDir, "mods", "doomed.jar");
            ContentTestFiles.WriteJar(jar, "fabric.mod.json", "{\"id\":\"doomed\"}");

            VersionContentViewModel vm = CreateViewModel();
            await WaitForIdle(vm);
            LocalContentItemViewModel item = Assert.Single(vm.Mods);

            _dialogs.ConfirmResult = false;
            vm.DeleteModCommand.Execute(item);
            Assert.True(File.Exists(jar));
            Assert.Single(vm.Mods);

            _dialogs.ConfirmResult = true;
            vm.DeleteModCommand.Execute(item);
            await WaitFor(() => !File.Exists(jar) && vm.Mods.Count == 0);
            Assert.False(File.Exists(jar));
            Assert.Empty(vm.Mods);
            Assert.True(vm.IsModsEmpty);
            Assert.Equal(L.VersionSettings.NoMods, vm.ModsEmptyText);
        }

        [Fact]
        public async Task RendererToggleUpdatesRendererAndModListsImmediately()
        {
            string versionDir = _repo.VersionDir("1.20");
            Directory.CreateDirectory(Path.Combine(versionDir, "mods"));
            string jar = Path.Combine(versionDir, "mods", "sodium.jar");
            ContentTestFiles.WriteJar(jar, "fabric.mod.json", "{\"id\":\"sodium\",\"name\":\"Sodium\"}");

            VersionContentViewModel vm = CreateViewModel();
            await WaitForIdle(vm);
            RendererItemViewModel sodium = vm.Renderers.Single(r => r.Kind == RendererKind.Sodium);
            Assert.True(sodium.IsInstalled);
            Assert.True(sodium.IsEnabled);
            Assert.Equal(L.VersionSettings.EnabledStatus, sodium.StatusText);
            Assert.False(vm.Renderers.Single(r => r.Kind == RendererKind.Iris).IsInstalled);

            vm.ToggleRendererCommand.Execute(sodium);
            await WaitFor(() => !vm.ToggleRendererCommand.IsRunning
                && !vm.IsLoadingMods
                && !vm.IsLoadingRenderers);

            Assert.False(sodium.IsEnabled);
            Assert.Equal(L.VersionSettings.DisabledStatus, sodium.StatusText);
            Assert.False(File.Exists(jar));
            Assert.True(File.Exists(jar + ".disabled"));
            LocalContentItemViewModel mod = Assert.Single(vm.Mods);
            Assert.False(mod.Enabled);
            Assert.Equal(L.VersionSettings.DisabledStatus, mod.StatusText);
        }

        [Fact]
        public void OpenFolderCommandsCreateAndOpenEffectiveDirectories()
        {
            VersionContentViewModel vm = CreateViewModel();

            vm.OpenModsFolderCommand.Execute(null);
            vm.OpenResourcePacksFolderCommand.Execute(null);
            vm.OpenShaderPacksFolderCommand.Execute(null);

            Assert.Equal(3, _shell.OpenedFolders.Count);
            Assert.All(_shell.OpenedFolders, path => Assert.True(Directory.Exists(path)));
        }

        [Fact]
        public async Task LocalizationRefreshesChildAndItemLabels()
        {
            string versionDir = _repo.VersionDir("1.20");
            Directory.CreateDirectory(Path.Combine(versionDir, "mods"));
            ContentTestFiles.WriteJar(Path.Combine(versionDir, "mods", "off.jar.disabled"), "fabric.mod.json", "{\"id\":\"off\"}");

            try
            {
                L.UseCulture("zh-CN");
                VersionContentViewModel vm = CreateViewModel();
                await WaitForIdle(vm);

                Assert.Equal("渲染器", vm.RenderersTitle);
                Assert.Equal("已停用", Assert.Single(vm.Mods).StatusText);
                Assert.Equal("全部类型", vm.PackFilterOptions[0].Label);
                Assert.Equal("未安装", vm.Renderers[0].StatusText);

                L.UseCulture("en-US");
                Assert.Equal("Renderers", vm.RenderersTitle);
                Assert.Equal("Disabled", Assert.Single(vm.Mods).StatusText);
                Assert.Equal("All types", vm.PackFilterOptions[0].Label);
                Assert.Equal("Not installed", vm.Renderers[0].StatusText);
            }
            finally
            {
                L.UseCulture(L.FallbackCulture);
            }
        }

        private VersionContentViewModel CreateViewModel()
        {
            var vm = new VersionContentViewModel(new InlineDispatcher(), _repo, _settings, _dialogs, _shell);
            vm.SetTarget("1.20", "all", VersionLoader.Fabric);
            return vm;
        }

        private static async Task WaitForIdle(VersionContentViewModel vm)
        {
            for (int i = 0; i < 200 && (vm.IsLoadingMods || vm.IsLoadingPacks || vm.IsLoadingRenderers); i++)
            {
                await Task.Delay(10);
            }

            Assert.False(vm.IsLoadingMods || vm.IsLoadingPacks || vm.IsLoadingRenderers, "Timed out waiting for local content refresh");
        }

        private static async Task WaitFor(Func<bool> condition)
        {
            for (int i = 0; i < 200 && !condition(); i++)
            {
                await Task.Delay(10);
            }

            Assert.True(condition(), "Timed out waiting for condition");
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class FakeDialogs : IDialogService
        {
            public bool ConfirmResult;
            public readonly List<string> Errors = new List<string>();

            public Task ShowMessageAsync(string title, string message)
            {
                Errors.Add(message);
                return Task.CompletedTask;
            }

            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(ConfirmResult); }
            public Task<bool> ShowRetryAsync(string title, string message, string retryText) { return Task.FromResult(false); }
            public Task ShowCrashAsync(CrashReport report) { return Task.CompletedTask; }
        }

        private sealed class FakeShell : IShellService
        {
            public readonly List<string> OpenedFolders = new List<string>();
            public void OpenUrl(string url) { }
            public void OpenFolder(string path) { OpenedFolders.Add(path); }
            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
            public bool TryMoveToRecycle(string path) { return false; }
        }
    }
}
