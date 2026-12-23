using System;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Multiplayer;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;
using UpdateFacadeContract = MoonLauncher.ViewModels.Ui.More.IUpdateFacade;
using SettingsVm = MoonLauncher.ViewModels.Settings.SettingsViewModel;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class SettingsMoreRegressionTests : IDisposable
    {
        private readonly string _dir;

        public SettingsMoreRegressionTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-settings-more-" + Guid.NewGuid().ToString("N"));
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

        [Fact]
        public void CustomCurseForgeKeyPersistsAcrossViewModelsAndEmptyFallsBack()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var viewModel = CreateViewModel(settings);
            string builtIn = MoonLauncher.Core.Content.CurseForgeProvider.BuiltInApiKey;

            Assert.Equal(builtIn, viewModel.CurseForgeApiKey);

            viewModel.CurseForgeApiKey = "my-custom-key";
            settings.SaveNow();
            var persisted = new CoreSettings(settings.FilePath);
            var reloaded = CreateViewModel(persisted);

            Assert.Equal("my-custom-key", reloaded.CurseForgeApiKey);
            reloaded.CurseForgeApiKey = "  ";
            Assert.Equal(builtIn, reloaded.CurseForgeApiKey);
            Assert.Equal(string.Empty, persisted.GetString("content.curseforgeApiKey", "fallback"));
        }

        [Fact]
        public void UpdateSourceCommandsAddRemoveAndResetPersistedSources()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "sources.json"));
            var viewModel = CreateViewModel(settings);
            const string custom = "https://mirror.example.test/feed.json";

            Assert.Single(viewModel.UpdateSourceItems);
            Assert.Equal(MoonLauncher.ViewModels.Ui.More.CoreUpdateFacade.DefaultSource, viewModel.UpdateSourceItems[0]);

            viewModel.NewUpdateSource = custom;
            viewModel.AddUpdateSourceCommand.Execute(null);

            Assert.Equal(2, viewModel.UpdateSourceItems.Count);
            Assert.Contains(custom, viewModel.UpdateSources);
            Assert.Equal(viewModel.UpdateSources, settings.GetString("updates.sources", string.Empty));

            viewModel.NewUpdateSource = custom;
            viewModel.AddUpdateSourceCommand.Execute(null);
            Assert.Equal(2, viewModel.UpdateSourceItems.Count);

            viewModel.NewUpdateSource = "not-a-valid-url";
            viewModel.AddUpdateSourceCommand.Execute(null);
            Assert.Equal(2, viewModel.UpdateSourceItems.Count);

            viewModel.RemoveUpdateSourceCommand.Execute(custom);
            Assert.DoesNotContain(custom, viewModel.UpdateSources);
            Assert.Single(viewModel.UpdateSourceItems);

            viewModel.AddUpdateSourceCommand.Execute(null);
            viewModel.NewUpdateSource = custom;
            viewModel.AddUpdateSourceCommand.Execute(null);
            viewModel.ResetUpdateSourcesCommand.Execute(null);

            Assert.Equal(string.Empty, settings.GetString("updates.sources", "non-empty"));
            Assert.Single(viewModel.UpdateSourceItems);
        }

        [Fact]
        public void XboxInvitePropertiesPersistAndLoadAsValidConfig()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "xbox.json"));
            var viewModel = CreateViewModel(settings);
            const string scid = "12345678-1234-1234-1234-1234567890ab";

            viewModel.XboxScid = scid;
            viewModel.XboxTemplateName = "moon-invite_template";
            viewModel.XboxTitleId = "123456";

            XboxInviteConfig config = XboxInviteConfig.Load(settings);
            Assert.Equal(scid, config.Scid);
            Assert.Equal("moon-invite_template", config.TemplateName);
            Assert.Equal(123456u, config.TitleId);
            Assert.True(config.IsValid);

            viewModel.XboxTitleId = "invalid";
            Assert.False(XboxInviteConfig.Load(settings).IsValid);
        }

        [Fact]
        public void BackgroundUpdateFailureIsExposedUntilNextCompletedCheck()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "background.json"));
            var updates = new BackgroundFakeUpdateFacade();
            var viewModel = new SettingsVm(
                new BackgroundInlineDispatcher(),
                settings,
                new BackgroundFakeShell(),
                null,
                updates,
                null);
            viewModel.NotifyBackgroundUpdateCheckFailed();
            Assert.True(viewModel.HasBackgroundUpdateFailure);

            updates.RaiseCompleted(new MoonLauncher.Core.Updates.UpdateCheckResult());
            Assert.False(viewModel.HasBackgroundUpdateFailure);
        }

        private static SettingsVm CreateViewModel(CoreSettings settings)
        {
            return new SettingsVm(
                new BackgroundInlineDispatcher(),
                settings,
                new BackgroundFakeShell(),
                null,
                null,
                null);
        }

        private sealed class BackgroundInlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class BackgroundFakeShell : IShellService
        {
            public void OpenUrl(string url) { }
            public void OpenFolder(string path) { }
            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
            public bool TryMoveToRecycle(string path) { return false; }
        }

        private sealed class BackgroundFakeUpdateFacade : UpdateFacadeContract
        {
            public MoonLauncher.Core.Updates.UpdateCheckResult LatestResult { get { return null; } }
            public event Action<MoonLauncher.Core.Updates.UpdateCheckResult> CheckCompleted;

            public void RaiseCompleted(MoonLauncher.Core.Updates.UpdateCheckResult result)
            {
                Action<MoonLauncher.Core.Updates.UpdateCheckResult> handler = CheckCompleted;
                if (handler != null)
                {
                    handler(result);
                }
            }

            public Task<MoonLauncher.Core.Updates.UpdateCheckResult> CheckForUpdateAsync()
            {
                return Task.FromResult<MoonLauncher.Core.Updates.UpdateCheckResult>(null);
            }

            public Task<MoonLauncher.Core.Updates.UpdateCheckResult> CheckForUpdateAsync(System.Threading.CancellationToken cancellationToken)
            {
                return Task.FromResult<MoonLauncher.Core.Updates.UpdateCheckResult>(null);
            }

            public Task<bool> DownloadAndApplyAsync(
                MoonLauncher.Core.Updates.UpdateCheckResult result,
                IProgress<double> progress,
                System.Threading.CancellationToken cancellationToken)
            {
                return Task.FromResult(false);
            }
        }
    }
}
