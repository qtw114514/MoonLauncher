using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.ViewModels.Content;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Content
{
    public sealed class ContentViewModelTests
    {
        [Fact]
        public async Task ChineseQueryIsTranslatedAndProvidersRunInParallel()
        {
            var modrinth = new FakeProvider(ContentSource.Modrinth);
            var curseForge = new FakeProvider(ContentSource.CurseForge);
            var first = new TaskCompletionSource<List<SearchHit>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var second = new TaskCompletionSource<List<SearchHit>>(TaskCreationOptions.RunContinuationsAsynchronously);
            modrinth.SearchHandler = (q, v, t, l, ct) => first.Task;
            curseForge.SearchHandler = (q, v, t, l, ct) => second.Task;
            var harness = new Harness(modrinth, curseForge);
            harness.Translator.Result = "Sodium";
            harness.ViewModel.SearchText = "钠";

            Task search = harness.ViewModel.SearchAsync();

            Assert.Equal("Sodium", Assert.Single(modrinth.SearchCalls).Query);
            Assert.Equal("Sodium", Assert.Single(curseForge.SearchCalls).Query);
            first.SetResult(new List<SearchHit> { Hit(ContentSource.Modrinth, "mr", "Sodium", 10) });
            second.SetResult(new List<SearchHit> { Hit(ContentSource.CurseForge, "cf", "Sodium CF", 20) });
            await search;

            Assert.Equal(2, harness.ViewModel.Results.Count);
            Assert.Contains(harness.ViewModel.Results, hit => hit.ProjectId == "mr");
            Assert.Contains(harness.ViewModel.Results, hit => hit.ProjectId == "cf");
        }

        [Fact]
        public async Task FiltersSelectProviderAndDownloadsSortOrdersMergedResults()
        {
            var modrinth = new FakeProvider(ContentSource.Modrinth);
            var curseForge = new FakeProvider(ContentSource.CurseForge);
            modrinth.Results = new List<SearchHit>
            {
                Hit(ContentSource.Modrinth, "low", "Low", 10),
                Hit(ContentSource.Modrinth, "high", "High", 100),
            };
            var harness = new Harness(modrinth, curseForge);
            harness.ViewModel.SelectedSource = harness.ViewModel.Sources[1];
            harness.ViewModel.SelectedGameVersion = harness.ViewModel.GameVersions[1];
            harness.ViewModel.SelectedLoader = harness.ViewModel.Loaders[3];
            modrinth.SearchCalls.Clear();
            curseForge.SearchCalls.Clear();

            harness.ViewModel.SelectedSort = harness.ViewModel.Sorts[1];
            modrinth.SearchCalls.Clear();
            curseForge.SearchCalls.Clear();
            await harness.ViewModel.SearchAsync();

            SearchCall call = Assert.Single(modrinth.SearchCalls);
            Assert.Equal("1.20.1", call.McVersion);
            Assert.Equal(ContentProjectType.Mod, call.Type);
            Assert.Equal(VersionLoader.Fabric, call.Loader);
            Assert.Empty(curseForge.SearchCalls);
            Assert.Equal("high", harness.ViewModel.Results[0].ProjectId);
            Assert.Equal("low", harness.ViewModel.Results[1].ProjectId);
        }

        [Fact]
        public async Task StaleSearchCannotOverwriteNewerResults()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var oldResponse = new TaskCompletionSource<List<SearchHit>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var newResponse = new TaskCompletionSource<List<SearchHit>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var responses = new Queue<Task<List<SearchHit>>>();
            responses.Enqueue(oldResponse.Task);
            responses.Enqueue(newResponse.Task);
            provider.SearchHandler = (q, v, t, l, ct) => responses.Dequeue();
            var harness = new Harness(provider);

            harness.ViewModel.SearchText = "old";
            Task oldSearch = harness.ViewModel.SearchAsync();
            harness.ViewModel.SearchText = "new";
            Task newSearch = harness.ViewModel.SearchAsync();
            newResponse.SetResult(new List<SearchHit> { Hit(ContentSource.Modrinth, "new", "New", 1) });
            await newSearch;
            oldResponse.SetResult(new List<SearchHit> { Hit(ContentSource.Modrinth, "old", "Old", 999) });
            await oldSearch;

            Assert.Equal("new", Assert.Single(harness.ViewModel.Results).ProjectId);
            Assert.False(harness.ViewModel.IsSearching);
        }

        [Fact]
        public async Task DetailsUseFiltersAndInstallUsesIndependentTarget()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var file = new ProjectFileEntry
            {
                FileId = "file-1",
                DisplayName = "Sodium 1.0",
                FileName = "sodium.jar",
                Size = 100,
            };
            provider.Details = new ProjectDetails
            {
                Source = ContentSource.Modrinth,
                ProjectId = "sodium",
                Name = "Sodium",
                WebUrl = "https://example.test/sodium",
            };
            provider.Files = new List<ProjectFileEntry> { file };
            var harness = new Harness(provider);
            harness.ViewModel.SelectedGameVersion = harness.ViewModel.GameVersions[1];
            harness.ViewModel.SelectedLoader = harness.ViewModel.Loaders[3];

            await harness.ViewModel.OpenDetailsAsync(Hit(ContentSource.Modrinth, "sodium", "Sodium", 1));
            await harness.ViewModel.InstallSelectedAsync();

            Assert.Equal("sodium", provider.DetailsProjectId);
            Assert.Equal("1.20.1", provider.FilesMcVersion);
            Assert.Equal(VersionLoader.Fabric, provider.FilesLoader);
            ContentInstallRequest request = Assert.Single(harness.Installer.Requests);
            Assert.Same(file, request.File);
            Assert.Equal(ContentProjectType.Mod, request.Type);
            Assert.Equal("target-1", request.VersionId);
            Assert.Equal(VersionLoader.Fabric, request.Loader);
            Assert.Null(request.WorldDirectory);
            Assert.Equal(100, harness.ViewModel.InstallPercent);
        }

        [Fact]
        public async Task DataPackRequiresWorldAndPassesSelectedWorldDirectory()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var harness = new Harness(provider);
            harness.ViewModel.SelectSection(ContentSection.DataPack);
            harness.ViewModel.SelectedWorld = null;
            var file = new ProjectFileEntry { FileName = "terralith.zip", DisplayName = "Terralith" };

            await harness.ViewModel.InstallAsync(file);

            Assert.Empty(harness.Installer.Requests);
            Assert.Equal(L.ContentUi.SelectWorld, harness.Dialogs.LastMessage);
            harness.ViewModel.SelectedWorld = harness.ViewModel.Worlds[0];
            await harness.ViewModel.InstallAsync(file);

            ContentInstallRequest request = Assert.Single(harness.Installer.Requests);
            Assert.Equal(ContentProjectType.DataPack, request.Type);
            Assert.Equal("saves/world-a", request.WorldDirectory);
        }

        [Fact]
        public async Task ImportFailureIsShownAndLeavesViewModelReusable()
        {
            var harness = new Harness(new FakeProvider(ContentSource.Modrinth));
            harness.Picker.FileResult = "broken.mrpack";
            harness.Modpacks.ImportHandler = (path, target, progress, ct) =>
                Task.FromException<ImportedPack>(new InvalidOperationException("bad pack"));

            await harness.ViewModel.ImportModpackAsync();

            Assert.Equal("bad pack", harness.Dialogs.LastMessage);
            Assert.Equal(L.ContentUi.ImportFailed, harness.ViewModel.StatusText);
            Assert.False(harness.ViewModel.IsImporting);
            Assert.Equal("target-1", harness.Modpacks.ImportTarget);
        }

        [Fact]
        public async Task ExportPassesTargetMetadataAndChosenOutput()
        {
            var harness = new Harness(new FakeProvider(ContentSource.Modrinth));
            harness.Picker.SaveResult = "exports/custom.mrpack";
            harness.Modpacks.ExportResult = new MrpackExportResult();
            harness.ViewModel.ExportName = "Custom Pack";
            harness.ViewModel.ExportVersion = "2.0.0";
            harness.ViewModel.ExportSummary = "Summary";

            await harness.ViewModel.ExportModpackAsync();

            Assert.Equal("target-1", harness.Modpacks.ExportTarget);
            Assert.Equal("exports/custom.mrpack", harness.Modpacks.ExportOutput);
            Assert.Equal("Custom Pack", harness.Modpacks.ExportInfo.Name);
            Assert.Equal("2.0.0", harness.Modpacks.ExportInfo.Version);
            Assert.Equal("1.20.1", harness.Modpacks.ExportInfo.McVersion);
            Assert.Equal(VersionLoader.Fabric, harness.Modpacks.ExportInfo.Loader);
            Assert.False(harness.ViewModel.IsExporting);
        }

        [Fact]
        public async Task ListInstallResolvesFirstFileAndInstalls()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium", Url = "https://example.com/sodium.jar", Size = 100 },
            };
            var harness = new Harness(provider);
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            string toast = null;
            bool drawerOpened = false;
            harness.ViewModel.ToastRequested = message => toast = message;
            harness.ViewModel.OpenTaskDrawerRequested = () => drawerOpened = true;
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "sodium", Name = "Sodium" };

            await harness.ViewModel.InstallHitAsync(hit);

            ContentInstallRequest request = Assert.Single(harness.Installer.Requests);
            Assert.Equal("sodium.jar", request.File.FileName);
            Assert.Equal("target-1", request.VersionId);
            Assert.Contains("Sodium", toast);
            Assert.True(drawerOpened);
            Assert.Equal("1.20.1", provider.FilesMcVersion);
            Assert.Equal(VersionLoader.Fabric, provider.FilesLoader);
        }

        [Fact]
        public async Task InstallThroughTasksRegistersCompletedTask()
        {
            var tasks = new TaskService();
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium", Url = "https://example.com/sodium.jar", Size = 100 },
            };
            var harness = new Harness(tasks, provider);
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "sodium", Name = "Sodium" };

            await harness.ViewModel.InstallHitAsync(hit);

            TaskSnapshot snapshot = null;
            for (int i = 0; i < 200; i++)
            {
                IReadOnlyList<TaskSnapshot> all = tasks.GetTasks();
                if (all.Count > 0)
                {
                    snapshot = all[0];
                    if (snapshot.State == TaskState.Completed || snapshot.State == TaskState.Failed)
                    {
                        break;
                    }
                }

                await Task.Delay(10);
            }

            Assert.NotNull(snapshot);
            Assert.Equal(TaskState.Completed, snapshot.State);
            Assert.Contains("Sodium", snapshot.Title);
            Assert.Single(harness.Installer.Requests);
        }

        [Fact]
        public async Task LocalContentCanBeDisabledAndDeletedThroughFacade()
        {
            var harness = new Harness(new FakeProvider(ContentSource.Modrinth));
            var item = new LocalModItem { FilePath = "mods/sodium.jar", DisplayName = "Sodium", Enabled = true };
            harness.Local.Items = new List<LocalModItem> { item };
            harness.Dialogs.ConfirmResult = true;

            await harness.ViewModel.SetLocalEnabledAsync(item, false);
            await harness.ViewModel.DeleteLocalAsync(item);

            Assert.Same(item, harness.Local.EnabledItem);
            Assert.False(harness.Local.EnabledValue);
            Assert.Same(item, harness.Local.DeletedItem);
            Assert.False(harness.Local.Items[0].Enabled);
        }

        [Fact]
        public async Task LocalDialogRefreshesScannedItems()
        {
            var harness = new Harness(new FakeProvider(ContentSource.Modrinth));
            harness.Local.Items = new List<LocalModItem>
            {
                new LocalModItem { FilePath = "mods/sodium.jar", DisplayName = "Sodium", Enabled = true },
            };

            await harness.ViewModel.OpenLocalDialogAsync();

            Assert.True(harness.ViewModel.IsLocalDialogOpen);
            Assert.Single(harness.ViewModel.LocalItems);
            Assert.False(harness.ViewModel.HasNoLocalItems);

            harness.ViewModel.CloseLocalDialog();

            Assert.False(harness.ViewModel.IsLocalDialogOpen);
        }

        [Fact]
        public async Task McmodIntroIsLoadedForCurrentDetails()
        {
            var provider = new FakeProvider(ContentSource.Modrinth)
            {
                Details = new ProjectDetails { ProjectId = "sodium", Name = "Sodium" },
            };
            var harness = new Harness(provider);
            harness.Mcmod.Result = new McmodIntroText { Text = "中文简介", Url = "https://mcmod.test/1" };
            await harness.ViewModel.OpenDetailsAsync(Hit(ContentSource.Modrinth, "sodium", "Sodium", 1));

            await harness.ViewModel.LoadMcmodIntroAsync();

            Assert.Equal("Sodium", harness.Mcmod.RequestedName);
            Assert.True(harness.ViewModel.HasMcmodIntro);
            Assert.Equal("中文简介", harness.ViewModel.McmodIntro.Text);
        }

        [Fact]
        public async Task SectionCommandExposesAllSectionsAndGameSkipsProviderSearch()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var harness = new Harness(provider);

            Assert.Equal(6, harness.ViewModel.Sections.Count);
            harness.ViewModel.SelectSectionCommand.Execute(ContentSection.Game);
            await harness.ViewModel.SearchAsync();

            Assert.True(harness.ViewModel.IsGameSection);
            Assert.False(harness.ViewModel.IsResourceSection);
            Assert.Empty(provider.SearchCalls);
            harness.ViewModel.SelectSection(ContentSection.ResourcePack);
            Assert.Equal(ContentProjectType.ResourcePack, harness.ViewModel.ProjectType);
            Assert.False(harness.ViewModel.ShowLoaderFilter);
        }

        private static SearchHit Hit(ContentSource source, string id, string name, long downloads)
        {
            return new SearchHit { Source = source, ProjectId = id, Name = name, Downloads = downloads };
        }



        [Fact]
        public void OpenDetailDialogSelectsResultAndCloses()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var harness = new Harness(provider);
            ContentTarget target = harness.Targets.ListTargets()[0];
            harness.ViewModel.SelectedTarget = target;
            var hit = new SearchHit
            {
                Source = ContentSource.Modrinth,
                ProjectId = "sodium",
                Name = "Sodium",
                Author = "jellysquid3",
                Description = "Rendering engine",
                Downloads = 32800000,
            };

            harness.ViewModel.OpenDetailDialogCommand.Execute(hit);

            Assert.True(harness.ViewModel.IsDetailDialogOpen);
            Assert.Same(hit, harness.ViewModel.SelectedResult);
            Assert.Contains(target.McVersion, harness.ViewModel.DetailNoteText);

            harness.ViewModel.CloseDetailDialogCommand.Execute(null);

            Assert.False(harness.ViewModel.IsDetailDialogOpen);
        }

        [Fact]
        public async Task ConfirmImportWithoutPathKeepsDialogOpenAndFlagsError()
        {
            var harness = new Harness();
            string warning = null;
            harness.ViewModel.WarningToastRequested = message => warning = message;
            harness.ViewModel.OpenImportDialog();
            harness.ViewModel.ImportPackPath = "   ";

            await harness.ViewModel.ConfirmImportAsync();

            Assert.True(harness.ViewModel.IsImportDialogOpen);
            Assert.True(harness.ViewModel.HasImportPathError);
            Assert.Null(harness.Modpacks.ImportTarget);
            Assert.Equal(MoonLauncher.Core.Localization.L.ContentUi.ImportPathRequired, warning);
        }

        [Fact]
        public async Task ConfirmImportWithPathImportsIntoSelectedTarget()
        {
            var harness = new Harness();
            ContentTarget target = harness.Targets.ListTargets()[0];
            harness.ViewModel.SelectedTarget = target;
            string toast = null;
            bool drawerOpened = false;
            harness.ViewModel.ToastRequested = message => toast = message;
            harness.ViewModel.OpenTaskDrawerRequested = () => drawerOpened = true;
            harness.ViewModel.OpenImportDialog();
            harness.ViewModel.ImportPackPath = "C:/packs/example.mrpack";

            await harness.ViewModel.ConfirmImportAsync();

            Assert.False(harness.ViewModel.IsImportDialogOpen);
            Assert.False(harness.ViewModel.HasImportPathError);
            Assert.Equal(target.Id, harness.Modpacks.ImportTarget);
            Assert.False(string.IsNullOrEmpty(toast));
            Assert.True(drawerOpened);
        }


        [Fact]
        public void ContentTargetDisplayNameIncludesLoader()
        {
            var target = new ContentTarget { Id = "1.21.4", McVersion = "1.21.4", Loader = VersionLoader.Fabric };

            Assert.Equal("1.21.4 · Fabric", target.DisplayName);
        }


        [Fact]
        public async Task DetailInstallNotifiesToastAndOpensDrawer()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var harness = new Harness(provider);
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "sodium", Name = "Sodium" };
            string toast = null;
            bool drawerOpened = false;
            harness.ViewModel.ToastRequested = message => toast = message;
            harness.ViewModel.OpenTaskDrawerRequested = () => drawerOpened = true;
            harness.ViewModel.OpenDetailDialogCommand.Execute(hit);
            await Task.Delay(30);

            harness.ViewModel.InstallDetailCommand.Execute(null);
            await Task.Delay(30);

            Assert.Contains("Sodium", toast);
            Assert.True(drawerOpened);
            Assert.False(harness.ViewModel.IsDetailDialogOpen);
        }

        private sealed class Harness
        {
            public Harness(params FakeProvider[] providers)
                : this(null, providers)
            {
            }

            public Harness(ITaskService tasks, params FakeProvider[] providers)
            {
                Translator = new FakeTranslator();
                Targets = new FakeTargetService();
                Installer = new FakeInstaller();
                Local = new FakeLocalService();
                Modpacks = new FakeModpackService();
                Mcmod = new FakeMcmodService();
                Picker = new FakePicker();
                Dialogs = new FakeDialogs();
                ViewModel = new ContentViewModel(
                    new InlineDispatcher(),
                    providers,
                    Targets,
                    Installer,
                    Local,
                    Modpacks,
                    Mcmod,
                    Picker,
                    Dialogs,
                    new FakeShell(),
                    Translator,
                    tasks);
            }

            public ContentViewModel ViewModel { get; private set; }
            public FakeTranslator Translator { get; private set; }
            public FakeTargetService Targets { get; private set; }
            public FakeInstaller Installer { get; private set; }
            public FakeLocalService Local { get; private set; }
            public FakeModpackService Modpacks { get; private set; }
            public FakeMcmodService Mcmod { get; private set; }
            public FakePicker Picker { get; private set; }
            public FakeDialogs Dialogs { get; private set; }
        }

        private sealed class FakeTranslator : IContentQueryTranslator
        {
            public string Result { get; set; }

            public string Translate(string query)
            {
                return Result ?? query;
            }
        }

        private sealed class FakeTargetService : IContentTargetService
        {
            private readonly List<ContentWorld> _worlds = new List<ContentWorld>
            {
                new ContentWorld { Name = "world-a", DirectoryPath = "saves/world-a" },
            };

            public List<ContentTarget> ListTargets()
            {
                return new List<ContentTarget>
                {
                    new ContentTarget { Id = "target-1", McVersion = "1.20.1", Loader = VersionLoader.Fabric },
                    new ContentTarget { Id = "target-2", McVersion = "1.21.1", Loader = VersionLoader.Forge },
                };
            }

            public List<ContentWorld> ListWorlds(string versionId)
            {
                return new List<ContentWorld>(_worlds);
            }

            public string GetLocalDirectory(ContentProjectType type, string versionId, VersionLoader loader, string worldDirectory)
            {
                return type == ContentProjectType.DataPack ? worldDirectory : "mods";
            }
        }

        private sealed class FakeInstaller : IContentInstaller
        {
            public readonly List<ContentInstallRequest> Requests = new List<ContentInstallRequest>();

            public Task<string> InstallAsync(ContentInstallRequest request, IProgress<long> progress, CancellationToken cancellationToken)
            {
                Requests.Add(request);
                progress.Report(request.File.Size);
                return Task.FromResult("installed");
            }
        }

        private sealed class FakeLocalService : IContentLocalService
        {
            public List<LocalModItem> Items = new List<LocalModItem>();
            public LocalModItem EnabledItem { get; private set; }
            public bool EnabledValue { get; private set; }
            public LocalModItem DeletedItem { get; private set; }

            public List<LocalModItem> Scan(string directory)
            {
                return new List<LocalModItem>(Items);
            }

            public string SetEnabled(LocalModItem item, bool enabled)
            {
                EnabledItem = item;
                EnabledValue = enabled;
                item.Enabled = enabled;
                return item.FilePath;
            }

            public void Delete(LocalModItem item)
            {
                DeletedItem = item;
            }
        }

        private sealed class FakeModpackService : IModpackService
        {
            public Func<string, string, IProgress<string>, CancellationToken, Task<ImportedPack>> ImportHandler;
            public string ImportTarget { get; private set; }
            public string ExportTarget { get; private set; }
            public string ExportOutput { get; private set; }
            public ModpackInfo ExportInfo { get; private set; }
            public MrpackExportResult ExportResult { get; set; }

            public Task<ImportedPack> ImportAsync(string packPath, string targetVersionId, IProgress<string> progress, CancellationToken cancellationToken)
            {
                ImportTarget = targetVersionId;
                if (ImportHandler != null)
                {
                    return ImportHandler(packPath, targetVersionId, progress, cancellationToken);
                }

                return Task.FromResult(new ImportedPack { Name = "Imported" });
            }

            public Task<MrpackExportResult> ExportAsync(string versionId, ModpackInfo info, string outputPath, IProgress<string> progress, CancellationToken cancellationToken)
            {
                ExportTarget = versionId;
                ExportInfo = info;
                ExportOutput = outputPath;
                return Task.FromResult(ExportResult ?? new MrpackExportResult());
            }
        }

        private sealed class FakeMcmodService : IMcmodIntroService
        {
            public string RequestedName { get; private set; }
            public McmodIntroText Result { get; set; }

            public Task<McmodIntroText> FetchAsync(string name, CancellationToken cancellationToken)
            {
                RequestedName = name;
                return Task.FromResult(Result);
            }
        }

        private sealed class FakePicker : IFilePickerService
        {
            public string FileResult { get; set; }
            public string SaveResult { get; set; }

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
                return Task.FromResult(SaveResult);
            }
        }

        private sealed class FakeDialogs : IDialogService
        {
            public string LastMessage { get; private set; }
            public bool ConfirmResult { get; set; }

            public Task ShowMessageAsync(string title, string message)
            {
                LastMessage = message;
                return Task.CompletedTask;
            }

            public Task<bool> ShowConfirmAsync(string title, string message)
            {
                return Task.FromResult(ConfirmResult);
            }

            public Task ShowCrashAsync(CrashReport report)
            {
                return Task.CompletedTask;
            }
        }

        private sealed class FakeShell : IShellService
        {
            public void OpenUrl(string url)
            {
            }

            public void OpenFolder(string path)
            {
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

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class SearchCall
        {
            public string Query;
            public string McVersion;
            public ContentProjectType Type;
            public VersionLoader Loader;
        }

        private sealed class FakeProvider : IContentProvider
        {
            public FakeProvider(ContentSource source)
            {
                Source = source;
                Results = new List<SearchHit>();
                Files = new List<ProjectFileEntry>();
                Details = new ProjectDetails { Source = source };
            }

            public ContentSource Source { get; private set; }
            public List<SearchHit> Results { get; set; }
            public List<ProjectFileEntry> Files { get; set; }
            public ProjectDetails Details { get; set; }
            public readonly List<SearchCall> SearchCalls = new List<SearchCall>();
            public Func<string, string, ContentProjectType, VersionLoader, CancellationToken, Task<List<SearchHit>>> SearchHandler;
            public string DetailsProjectId { get; private set; }
            public string FilesMcVersion { get; private set; }
            public VersionLoader FilesLoader { get; private set; }

            public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, CancellationToken cancellationToken)
            {
                return SearchAsync(query, mcVersion, type, VersionLoader.Vanilla, cancellationToken);
            }

            public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, CancellationToken cancellationToken)
            {
                SearchCalls.Add(new SearchCall { Query = query, McVersion = mcVersion, Type = type, Loader = loader });
                if (SearchHandler != null)
                {
                    return SearchHandler(query, mcVersion, type, loader, cancellationToken);
                }

                return Task.FromResult(Results);
            }

            public Task<ProjectDetails> GetDetailsAsync(string projectId, CancellationToken cancellationToken)
            {
                DetailsProjectId = projectId;
                return Task.FromResult(Details);
            }

            public Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, CancellationToken cancellationToken)
            {
                return ListFilesAsync(projectId, mcVersion, VersionLoader.Vanilla, cancellationToken);
            }

            public Task<List<ProjectFileEntry>> ListFilesAsync(string projectId, string mcVersion, VersionLoader loader, CancellationToken cancellationToken)
            {
                FilesMcVersion = mcVersion;
                FilesLoader = loader;
                return Task.FromResult(Files);
            }
        }
    }
}
