using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.ViewModels.Content;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Content
{
    public sealed class ModpackConflictViewModelTests
    {
        [Fact]
        public async Task CommunityModpackCollisionShowsInlineRenameHintAndEditingClearsIt()
        {
            var installer = new DelegateInstaller();
            var dialogs = new RecordingDialogs();
            string warningToast = null;
            ContentInstallRequest lastRequest = null;
            installer.OnInstall = request =>
            {
                lastRequest = request;
                if (request.InstanceName == "TakenPack")
                {
                    throw new ModpackNameConflictException("TakenPack");
                }
                return Task.FromResult<string>(@"C:\fake\" + request.InstanceName);
            };
            var vm = CreateVm(installer, new DelegateModpacks(), dialogs);
            vm.WarningToastRequested = message => warningToast = message;
            vm.SelectSection(ContentSection.Modpack);
            var file = new ProjectFileEntry { FileName = "pack.mrpack", DisplayName = "TakenPack", Url = "https://cdn.test/p.mrpack" };
            file.GameVersions.Add("1.20.1");
            vm.SelectedFile = file;

            Assert.Equal("TakenPack", vm.InstallModpackName);
            Assert.Contains("1.20.1", vm.PackMcVersionDisplayText);

            await vm.InstallAsync(file);

            Assert.True(vm.HasInstallNameConflict);
            Assert.NotNull(warningToast);
            Assert.Contains("换一个名字", warningToast);
            Assert.Empty(dialogs.Messages);

            vm.InstallModpackName = "RenamedPack";
            Assert.False(vm.HasInstallNameConflict);

            await vm.InstallAsync(file);
            Assert.Equal("RenamedPack", lastRequest.InstanceName);
            Assert.False(vm.HasInstallNameConflict);
        }

        [Fact]
        public async Task LocalImportCollisionReopensDialogWithEnteredNameAndRetrySucceeds()
        {
            string lastPreferred = null;
            var modpacks = new DelegateModpacks
            {
                OnImport = (path, preferred) =>
                {
                    lastPreferred = preferred;
                    if (preferred == "TakenPack")
                    {
                        throw new ModpackNameConflictException("TakenPack");
                    }
                    return Task.FromResult(new ImportedPack { VersionId = preferred, Name = preferred });
                }
            };
            var dialogs = new RecordingDialogs();
            var vm = CreateVm(new DelegateInstaller(), modpacks, dialogs,
                path => new ModpackInfo { Name = "TakenPack", McVersion = "1.20.1" });
            string warningToast = null;
            vm.WarningToastRequested = message => warningToast = message;
            vm.OpenImportDialogCommand.Execute(null);
            vm.ImportPackPath = @"C:\packs\taken.mrpack";
            await WaitUntilAsync(() => vm.HasImportDetectedVersion);
            Assert.Contains("1.20.1", vm.ImportDetectedVersionText);

            vm.ImportInstanceName = "TakenPack";
            await vm.ConfirmImportAsync();

            Assert.True(vm.IsImportDialogOpen);
            Assert.True(vm.HasImportNameConflict);
            Assert.Contains("换一个名字", warningToast);
            Assert.Equal("TakenPack", vm.ImportInstanceName);
            Assert.Empty(dialogs.Messages);

            vm.ImportInstanceName = "BrandNewPack";
            Assert.False(vm.HasImportNameConflict);
            await vm.ConfirmImportAsync();

            Assert.Equal("BrandNewPack", lastPreferred);
            Assert.False(vm.IsImportDialogOpen);
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                if (condition()) return;
                await Task.Delay(30);
            }
        }

        private static ContentViewModel CreateVm(IContentInstaller installer, IModpackService modpacks, RecordingDialogs dialogs, Func<string, ModpackInfo> reader = null)
        {
            return new ContentViewModel(
                new InlineDispatcher(),
                new List<IContentProvider> { new EmptyProvider() },
                new StubTargets(),
                installer,
                new StubLocal(),
                modpacks,
                new StubMcmod(),
                new StubPicker(),
                dialogs,
                localPackInfoReader: reader);
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread => true;
            public void Post(Action action) => action();
            public void Send(Action action) => action();
            public T Send<T>(Func<T> action) => action();
            public Task InvokeAsync(Action action) { action(); return Task.CompletedTask; }
        }

        private sealed class DelegateInstaller : IContentInstaller
        {
            public Func<ContentInstallRequest, Task<string>> OnInstall { get; set; }
            public Task<string> InstallAsync(ContentInstallRequest request, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null, IProgress<ContentDownloadProgress> detailedProgress = null) => OnInstall(request);
        }

        private sealed class DelegateModpacks : IModpackService
        {
            public Func<string, string, Task<ImportedPack>> OnImport { get; set; }
            public Task<ImportedPack> ImportAsync(string packPath, string targetVersionId, IProgress<string> progress, CancellationToken cancellationToken) => Task.FromResult(new ImportedPack());
            public Task<ImportedPack> ImportAsNewInstanceAsync(string packPath, string preferredName, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null) => OnImport(packPath, preferredName);
            public Task<MrpackExportResult> ExportAsync(string versionId, ModpackInfo info, string outputPath, IProgress<string> progress, CancellationToken cancellationToken) => Task.FromResult(new MrpackExportResult());
        }

        private sealed class RecordingDialogs : IDialogService
        {
            public readonly List<string> Messages = new List<string>();
            public Task ShowMessageAsync(string title, string message) { Messages.Add(message); return Task.CompletedTask; }
            public Task<bool> ShowConfirmAsync(string title, string message) => Task.FromResult(true);
            public Task<bool> ShowRetryAsync(string title, string message, string retryText) => Task.FromResult(false);
            public Task ShowCrashAsync(CrashReport report) => Task.CompletedTask;
        }

        private sealed class EmptyProvider : IContentProvider
        {
            public ContentSource Source => ContentSource.Modrinth;
            public Task<List<SearchHit>> SearchAsync(string q, string v, ContentProjectType t, int o, CancellationToken ct) => Task.FromResult(new List<SearchHit>());
            public Task<List<SearchHit>> SearchAsync(string q, string v, ContentProjectType t, VersionLoader l, int o, CancellationToken ct) => Task.FromResult(new List<SearchHit>());
            public Task<List<SearchHit>> SearchAsync(string q, string v, ContentProjectType t, VersionLoader l, string s, int o, CancellationToken ct) => Task.FromResult(new List<SearchHit>());
            public Task<ContentSearchPage> SearchPageAsync(string q, string v, ContentProjectType t, VersionLoader l, string s, int o, CancellationToken ct) => Task.FromResult(new ContentSearchPage());
            public Task<ContentSearchPage> SearchPageAsync(string q, string v, ContentProjectType t, VersionLoader l, string s, string c, int o, CancellationToken ct) => Task.FromResult(new ContentSearchPage());
            public Task<ProjectDetails> GetDetailsAsync(string p, CancellationToken ct) => Task.FromResult(new ProjectDetails());
            public Task<List<ProjectFileEntry>> ListFilesAsync(string p, string v, CancellationToken ct) => Task.FromResult(new List<ProjectFileEntry>());
            public Task<List<ProjectFileEntry>> ListFilesAsync(string p, string v, VersionLoader l, CancellationToken ct) => Task.FromResult(new List<ProjectFileEntry>());
        }

        private sealed class StubTargets : IContentTargetService
        {
            public List<ContentTarget> ListTargets() => new List<ContentTarget> { new ContentTarget { Id = "t", McVersion = "1.20.1" } };
            public List<ContentWorld> ListWorlds(string versionId) => new List<ContentWorld>();
            public string GetLocalDirectory(ContentProjectType type, string versionId, VersionLoader loader, string worldDirectory) => string.Empty;
            public string GetWorldLevelName(string worldDirectoryPath) => string.Empty;
        }

        private sealed class StubLocal : IContentLocalService
        {
            public List<LocalModItem> Scan(string directory) => new List<LocalModItem>();
            public string SetEnabled(LocalModItem item, bool enabled) => string.Empty;
            public void Delete(LocalModItem item) { }
        }

        private sealed class StubMcmod : IMcmodIntroService
        {
            public Task<McmodIntroText> FetchAsync(string name, CancellationToken cancellationToken) => Task.FromResult(new McmodIntroText());
        }

        private sealed class StubPicker : IFilePickerService
        {
            public Task<string> PickFileAsync(string filters) => Task.FromResult<string>(null);
            public Task<string> PickFolderAsync() => Task.FromResult<string>(null);
            public Task<string> SaveFileAsync(string defaultName) => Task.FromResult<string>(null);
        }
    }
}
