using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            var harness = new Harness(modrinth, curseForge);
            harness.ViewModel.SelectedSource = harness.ViewModel.Sources[0];
            modrinth.SearchCalls.Clear();
            curseForge.SearchCalls.Clear();
            modrinth.SearchHandler = (q, v, t, l, offset, ct) => first.Task;
            curseForge.SearchHandler = (q, v, t, l, offset, ct) => second.Task;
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
        public async Task CategoryDropdownWaitsForSearchAndResetsOnSectionChange()
        {
            var modrinth = new FakeProvider(ContentSource.Modrinth);
            var harness = new Harness(modrinth);
            ContentFilterOption optimization = harness.ViewModel.Categories.Single(c => c.Value == "optimization");

            harness.ViewModel.SelectedCategory = optimization;
            Assert.Empty(modrinth.SearchCalls);

            await harness.ViewModel.SearchAsync();
            Assert.Equal("optimization", Assert.Single(modrinth.SearchCalls).Category);

            harness.ViewModel.SelectSection(ContentSection.Shader);
            Assert.Equal(string.Empty, harness.ViewModel.SelectedCategory.Value);
            Assert.Contains(harness.ViewModel.Categories, c => c.Value == "low_performance");
        }

        [Fact]
        public async Task ClickingDetailCategoryBadgeClosesDetailsAndSearchesCategory()
        {
            var modrinth = new FakeProvider(ContentSource.Modrinth)
            {
                Details = new ProjectDetails { Source = ContentSource.Modrinth },
            };
            modrinth.Details.Categories.Add("magic");
            var harness = new Harness(modrinth);
            await harness.ViewModel.OpenDetailsAsync(Hit(ContentSource.Modrinth, "mr", "Arcane", 10));
            ContentCategoryBadge badge = Assert.Single(harness.ViewModel.DetailCategoryBadges);
            Assert.Equal(L.ContentUi.Category("magic"), badge.Label);

            harness.ViewModel.SearchCategoryCommand.Execute(badge);
            for (int i = 0; i < 100 && harness.ViewModel.SearchCategoryCommand.IsRunning; i++)
            {
                await Task.Delay(10);
            }

            Assert.False(harness.ViewModel.IsDetailsOpen);
            Assert.Equal("magic", harness.ViewModel.SelectedCategory.Value);
            Assert.Equal("magic", Assert.Single(modrinth.SearchCalls).Category);

            modrinth.Details.Categories.Clear();
            await harness.ViewModel.OpenDetailsAsync(Hit(ContentSource.Modrinth, "mr2", "Plain", 5));
            ContentCategoryBadge fallback = Assert.Single(harness.ViewModel.DetailCategoryBadges);
            Assert.Equal("other", fallback.Key);
            Assert.False(fallback.CanSearch);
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
            harness.ViewModel.SelectedSource = harness.ViewModel.Sources.Single(o => o.Value == "modrinth");
            harness.ViewModel.SelectedGameVersion = harness.ViewModel.GameVersions[1];
            harness.ViewModel.SelectedLoader = harness.ViewModel.Loaders[3];
            modrinth.SearchCalls.Clear();
            curseForge.SearchCalls.Clear();

            harness.ViewModel.SelectedSort = harness.ViewModel.Sorts[0];
            Assert.Equal(ContentSort.Downloads, harness.ViewModel.Sorts[0].Value);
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
            provider.SearchHandler = (q, v, t, l, offset, ct) => responses.Dequeue();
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
        public async Task DetailsUseLoaderFilterAndInstallUsesIndependentTarget()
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
            harness.Modpacks.NewInstanceHandler = (path, ct) =>
                Task.FromException<ImportedPack>(new InvalidOperationException("bad pack"));

            await harness.ViewModel.ImportModpackAsync();

            Assert.Equal("bad pack", harness.Dialogs.LastMessage);
            Assert.Equal(L.ContentUi.ImportFailed, harness.ViewModel.StatusText);
            Assert.False(harness.ViewModel.IsImporting);
            Assert.Equal("broken.mrpack", harness.Modpacks.NewInstancePackPath);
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
        public async Task DetailInstallUsesLoaderFilterAndChosenRow()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium", Url = "https://example.com/sodium.jar", Size = 100 },
            };
            var harness = new Harness(provider);
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            harness.ViewModel.SelectedGameVersion = harness.ViewModel.GameVersions[1];
            harness.ViewModel.SelectedLoader = harness.ViewModel.Loaders[3];
            string toast = null;
            bool drawerOpened = false;
            harness.ViewModel.ToastRequested = message => toast = message;
            harness.ViewModel.OpenTaskDrawerRequested = () => drawerOpened = true;
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "sodium", Name = "Sodium" };
            provider.Results = new List<SearchHit> { hit };
            await harness.ViewModel.SearchAsync();

            await harness.ViewModel.OpenDetailsAsync(hit);
            await harness.ViewModel.InstallVersionItemAsync(harness.ViewModel.DetailGroups[0].Items[0]);

            ContentInstallRequest request = Assert.Single(harness.Installer.Requests);
            Assert.Equal("sodium.jar", request.File.FileName);
            Assert.Equal("target-1", request.VersionId);
            Assert.Contains("Sodium", toast);
            Assert.True(drawerOpened);
            Assert.Equal("1.20.1", provider.FilesMcVersion);
            Assert.Equal(VersionLoader.Fabric, provider.FilesLoader);
        }

        [Fact]
        public async Task OpenDetailsSelectsCompatibleDefaultFileAndBlocksIncompatibleInstall()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var incompatible = new ProjectFileEntry
            {
                FileId = "forge-119",
                FileName = "mod-forge.jar",
                DisplayName = "Forge 1.19.4",
                Url = "https://example.com/forge.jar",
                Size = 100,
            };
            incompatible.GameVersions.Add("1.19.4");
            incompatible.Loaders.Add("forge");

            var compatible = new ProjectFileEntry
            {
                FileId = "fabric-1201",
                FileName = "mod-fabric.jar",
                DisplayName = "Fabric 1.20.1",
                Url = "https://example.com/fabric.jar",
                Size = 100,
            };
            compatible.GameVersions.Add("1.20.1");
            compatible.Loaders.Add("fabric");

            provider.Files = new List<ProjectFileEntry> { incompatible, compatible };
            var harness = new Harness(provider);
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "demo", Name = "Demo" };

            await harness.ViewModel.OpenDetailsAsync(hit);

            Assert.Equal("fabric-1201", harness.ViewModel.SelectedFile.FileId);

            await harness.ViewModel.InstallAsync(incompatible);
            Assert.Empty(harness.Installer.Requests);
            Assert.Equal(L.Content.Mod.Incompatible, harness.Dialogs.LastMessage);
        }

        [Fact]
        public async Task ModpackDetailInstallWithoutTargetReachesInstaller()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "cool-pack.mrpack", DisplayName = "Cool Pack", Url = "https://example.com/pack.mrpack", Size = 100 },
            };
            var harness = new Harness(provider);
            harness.Targets.Result.Clear();
            harness.ViewModel.RefreshTargets();
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "pack", Name = "Cool Pack" };

            Assert.Null(harness.ViewModel.SelectedTarget);
            await harness.ViewModel.OpenDetailsAsync(hit);
            await harness.ViewModel.InstallVersionItemAsync(harness.ViewModel.DetailGroups[0].Items[0]);

            ContentInstallRequest request = Assert.Single(harness.Installer.Requests);
            Assert.Equal(ContentProjectType.Modpack, request.Type);
            Assert.Null(request.VersionId);
            Assert.True(request.CreateInstanceIfMissing);
        }

        [Fact]
        public async Task ModpackInstallCarriesDecodedIconPng()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "cool-pack.mrpack", DisplayName = "Cool Pack", Url = "https://example.com/pack.mrpack", Size = 100 },
            };
            provider.Details = new ProjectDetails
            {
                Source = ContentSource.Modrinth,
                ProjectId = "pack",
                Name = "Cool Pack",
                IconUrl = "https://example.test/pack.png",
            };
            var http = new FakeIconHttp { BytesHandler = url => Task.FromResult(new byte[] { 7, 8 }) };
            var decoder = new FakeImageDecoder();
            var harness = new Harness(null, new ContentIconService(http), decoder, provider);
            harness.Targets.Result.Clear();
            harness.ViewModel.RefreshTargets();
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "pack", Name = "Cool Pack", IconUrl = "https://example.test/pack.png" };
            provider.Results = new List<SearchHit> { hit };
            await harness.ViewModel.SearchAsync();

            await harness.ViewModel.OpenDetailsAsync(hit);
            await harness.ViewModel.InstallVersionItemAsync(harness.ViewModel.DetailGroups[0].Items[0]);

            ContentInstallRequest request = Assert.Single(harness.Installer.Requests);
            Assert.Equal(ContentProjectType.Modpack, request.Type);
            Assert.Equal(new byte[] { 7 }, request.IconPng);
            Assert.Equal(128, decoder.LastMaxWidth);
        }

        [Fact]
        public async Task ModpackInstallWithoutIconServiceLeavesIconPngNull()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "cool-pack.mrpack", DisplayName = "Cool Pack", Url = "https://example.com/pack.mrpack", Size = 100 },
            };
            var harness = new Harness(provider);
            harness.Targets.Result.Clear();
            harness.ViewModel.RefreshTargets();
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "pack", Name = "Cool Pack", IconUrl = "https://example.test/pack.png" };
            provider.Results = new List<SearchHit> { hit };
            await harness.ViewModel.SearchAsync();

            await harness.ViewModel.OpenDetailsAsync(hit);
            await harness.ViewModel.InstallVersionItemAsync(harness.ViewModel.DetailGroups[0].Items[0]);

            ContentInstallRequest request = Assert.Single(harness.Installer.Requests);
            Assert.Null(request.IconPng);
        }

        [Fact]
        public async Task ModpackDetailsIgnoreUiLoaderFilter()
        {
            var provider = new FakeProvider(ContentSource.CurseForge);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "pack.zip", DisplayName = "Souls of Lunareth", Url = "https://example.com/pack.zip", Size = 100 },
            };
            var harness = new Harness(provider);
            harness.Targets.Result.Clear();
            harness.ViewModel.RefreshTargets();
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            harness.ViewModel.SelectedLoader = harness.ViewModel.Loaders[3];
            var hit = new SearchHit { Source = ContentSource.CurseForge, ProjectId = "1738031", Name = "Souls of Lunareth" };

            await harness.ViewModel.OpenDetailsAsync(hit);

            Assert.Equal(string.Empty, provider.FilesMcVersion);
            Assert.Equal(VersionLoader.Vanilla, provider.FilesLoader);
            Assert.True(harness.ViewModel.HasDetailGroups);
        }

        [Fact]
        public async Task ModpackDetailGroupsKeepLatestRemoteVersionAtTop()
        {
            var provider = new FakeProvider(ContentSource.CurseForge);
            provider.Files = new List<ProjectFileEntry>
            {
                FileEntry("pack-forge.zip", "Forge 版", "1.20.1", "forge"),
                FileEntry("pack-fabric.zip", "Fabric 版", "1.20.1", "fabric"),
                FileEntry("pack-fabric-new.zip", "Fabric 新版", "1.21.1", "fabric"),
            };
            var harness = new Harness(provider);
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];

            await harness.ViewModel.OpenDetailsAsync(new SearchHit { Source = ContentSource.CurseForge, ProjectId = "1738031", Name = "Souls of Lunareth" });

            Assert.Equal(3, harness.ViewModel.DetailGroups.Count);
            Assert.Equal("1.21.1", harness.ViewModel.DetailFileGroups[0].GroupKey);
            Assert.True(harness.ViewModel.DetailFileGroups[0].IsExpanded);
            Assert.False(harness.ViewModel.DetailFileGroups[1].IsExpanded);
        }

        [Fact]
        public async Task DetailsBodyStartsCollapsedTogglesAndResetsOnNewDetails()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var harness = new Harness(provider);

            await harness.ViewModel.OpenDetailsAsync(Hit(ContentSource.Modrinth, "sodium", "Sodium", 100));

            Assert.False(harness.ViewModel.IsDetailsBodyExpanded);
            Assert.Equal(L.ContentUi.DetailBodyExpand, harness.ViewModel.DetailsBodyToggleLabel);

            harness.ViewModel.ToggleDetailsBodyCommand.Execute(null);
            Assert.True(harness.ViewModel.IsDetailsBodyExpanded);
            Assert.Equal(L.ContentUi.DetailBodyCollapse, harness.ViewModel.DetailsBodyToggleLabel);

            await harness.ViewModel.OpenDetailsAsync(Hit(ContentSource.Modrinth, "iris", "Iris", 100));
            Assert.False(harness.ViewModel.IsDetailsBodyExpanded);

            harness.ViewModel.OpenLinkCommand.Execute("https://modrinth.com/mod/sodium");
            harness.ViewModel.OpenLinkCommand.Execute("javascript:alert(1)");
            Assert.Single(harness.Shell.OpenedUrls);
            Assert.Equal("https://modrinth.com/mod/sodium", harness.Shell.OpenedUrls[0]);
        }

        [Fact]
        public async Task RapidSectionSwitchDuringSearchDoesNotThrow()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var gate = new TaskCompletionSource<List<SearchHit>>(TaskCreationOptions.RunContinuationsAsynchronously);
            provider.SearchHandler = (q, v, t, l, offset, ct) => gate.Task;
            var harness = new Harness(provider);

            Task first = harness.ViewModel.SearchAsync();
            harness.ViewModel.SelectSection(ContentSection.ResourcePack);
            harness.ViewModel.SelectSection(ContentSection.Shader);
            harness.ViewModel.SelectSection(ContentSection.Mod);

            gate.SetResult(new List<SearchHit> { Hit(ContentSource.Modrinth, "a", "A", 1) });
            await first;
            await harness.ViewModel.SearchAsync();

            Assert.False(harness.ViewModel.IsSearching);
            Assert.Equal(ContentProjectType.Mod, harness.ViewModel.ProjectType);
        }

        [Fact]
        public void CancelTokenToleratesDisposedSource()
        {
            var cts = new CancellationTokenSource();
            cts.Cancel();
            cts.Dispose();
            var cancel = typeof(ContentViewModel).GetMethod(
                "CancelToken", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

            Exception thrown = Record.Exception(() => cancel.Invoke(null, new object[] { cts, }));

            Assert.Null(thrown);
        }

        [Fact]
        public async Task InitialLoadingShowsOnlyWhileSearchingWithoutResults()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var gate = new TaskCompletionSource<List<SearchHit>>(TaskCreationOptions.RunContinuationsAsynchronously);
            provider.SearchHandler = (q, v, t, l, offset, ct) => gate.Task;
            var harness = new Harness(provider);

            Assert.False(harness.ViewModel.ShowInitialLoading);
            Task search = harness.ViewModel.SearchAsync();
            Assert.True(harness.ViewModel.ShowInitialLoading);
            Assert.False(harness.ViewModel.IsResultEmpty);

            gate.SetResult(new List<SearchHit> { Hit(ContentSource.Modrinth, "a", "A", 1) });
            await search;

            Assert.False(harness.ViewModel.ShowInitialLoading);
            Assert.True(harness.ViewModel.HasResults);
        }

        [Fact]
        public async Task AllSourcesFailedShowsFailureStateInsteadOfEmpty()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.SearchHandler = (q, v, t, l, offset, ct) =>
                Task.FromException<List<SearchHit>>(new InvalidOperationException("down"));
            var harness = new Harness(provider);

            Assert.False(harness.ViewModel.ShowSearchFailure);
            await harness.ViewModel.SearchAsync();

            Assert.True(harness.ViewModel.ShowSearchFailure);
            Assert.False(harness.ViewModel.IsResultEmpty);
            Assert.True(harness.ViewModel.SearchCommand.CanExecute(null));
        }

        [Fact]
        public async Task TwoSequentialModpackInstallsBothReachInstaller()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "a.mrpack", DisplayName = "Pack A", Url = "https://example.com/a.mrpack", Size = 100 },
            };
            var harness = new Harness(tasks, provider);
            harness.Targets.Result.Clear();
            harness.ViewModel.RefreshTargets();
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            int canExecuteChanges = 0;
            harness.ViewModel.InstallVersionItemCommand.CanExecuteChanged += (sender, args) => Interlocked.Increment(ref canExecuteChanges);
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "a", Name = "Pack A" };

            await harness.ViewModel.OpenDetailsAsync(hit);
            VersionPickerItem item = harness.ViewModel.DetailGroups[0].Items[0];
            await harness.ViewModel.InstallVersionItemAsync(item);
            await WaitUntilAsync(() => !harness.ViewModel.IsInstalling && Volatile.Read(ref canExecuteChanges) >= 2);

            Assert.True(Volatile.Read(ref canExecuteChanges) >= 2);
            Assert.True(harness.ViewModel.InstallVersionItemCommand.CanExecute(item));

            await harness.ViewModel.InstallVersionItemAsync(item);
            await WaitUntilAsync(() => !harness.ViewModel.IsInstalling && tasks.GetHistory().Count == 2);

            Assert.Equal(2, harness.Installer.Requests.Count);
            Assert.All(harness.Installer.Requests, r => Assert.True(r.CreateInstanceIfMissing));
        }

        [Fact]
        public async Task InstallVersionItemDisabledWhileInstalling()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "pack.mrpack", DisplayName = "Pack", Url = "https://example.com/p.mrpack", Size = 100 },
            };
            var harness = new Harness(provider);
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            await harness.ViewModel.OpenDetailsAsync(new SearchHit { Source = ContentSource.Modrinth, ProjectId = "pack", Name = "Pack" });
            VersionPickerItem item = harness.ViewModel.DetailGroups[0].Items[0];
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            harness.Installer.Gate = gate;

            Task install = harness.ViewModel.InstallVersionItemAsync(item);

            Assert.True(harness.ViewModel.IsInstalling);
            Assert.False(harness.ViewModel.InstallVersionItemCommand.CanExecute(item));

            gate.SetResult(true);
            await install;

            Assert.True(harness.ViewModel.InstallVersionItemCommand.CanExecute(item));
            Assert.Single(harness.Installer.Requests);
        }

        [Fact]
        public async Task DetailFileRowCanInstallFromDetailsPage()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "pack.mrpack", DisplayName = "Pack", Url = "https://example.com/p.mrpack", Size = 100 },
            };
            var harness = new Harness(provider);
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            await harness.ViewModel.OpenDetailsAsync(new SearchHit { Source = ContentSource.Modrinth, ProjectId = "pack", Name = "Pack" });

            DetailFileRow row = harness.ViewModel.DetailFileGroups[0].Items[0];

            Assert.True(harness.ViewModel.InstallVersionItemCommand.CanExecute(row));
        }

        [Fact]
        public async Task DetailVersionRowInstallsChosenFile()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                FileEntry("pack-2.0.mrpack", "Pack 2.0", "1.20.1", "fabric"),
                FileEntry("pack-1.0.mrpack", "Pack 1.0", "1.19.4", "forge"),
            };
            var harness = new Harness(provider);
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            await harness.ViewModel.OpenDetailsAsync(new SearchHit { Source = ContentSource.Modrinth, ProjectId = "pack", Name = "Pack" });

            VersionPickerItem chosen = harness.ViewModel.DetailGroups[1].Items[0];
            await harness.ViewModel.InstallVersionItemAsync(chosen);

            ContentInstallRequest request = Assert.Single(harness.Installer.Requests);
            Assert.Same(provider.Files[1], request.File);
            Assert.Equal(ContentProjectType.Modpack, request.Type);
            Assert.True(request.CreateInstanceIfMissing);
        }

        [Fact]
        public async Task SectionWithoutLoaderResetsFilterAndSearchesOnce()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var harness = new Harness(provider);
            harness.ViewModel.SelectedLoader = harness.ViewModel.Loaders[3];
            await WaitUntilAsync(() => !harness.ViewModel.IsSearching);
            provider.SearchCalls.Clear();

            harness.ViewModel.SelectSection(ContentSection.ResourcePack);
            await WaitUntilAsync(() => !harness.ViewModel.IsSearching);

            Assert.True(harness.ViewModel.SelectedLoader.IsAll);
            SearchCall call = Assert.Single(provider.SearchCalls);
            Assert.Equal(VersionLoader.Vanilla, call.Loader);
            Assert.Equal(ContentProjectType.ResourcePack, call.Type);
        }

        [Fact]
        public async Task ResourcePackDetailsDoNotForceTargetVersion()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var harness = new Harness(provider);
            harness.ViewModel.SelectSection(ContentSection.ResourcePack);
            await WaitUntilAsync(() => !harness.ViewModel.IsSearching);

            await harness.ViewModel.OpenDetailsAsync(Hit(ContentSource.Modrinth, "pack", "Pack", 1));

            Assert.Equal(string.Empty, provider.FilesMcVersion);
            Assert.Equal(VersionLoader.Vanilla, provider.FilesLoader);
        }

        [Fact]
        public async Task IncompatibleVersionItemDoesNotNotifySuccessOrInstall()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var file = FileEntry("forge.jar", "Forge", "1.20.1", "forge");
            provider.Files = new List<ProjectFileEntry> { file };
            var harness = new Harness(provider);
            string toast = null;
            bool drawerOpened = false;
            harness.ViewModel.ToastRequested = message => toast = message;
            harness.ViewModel.OpenTaskDrawerRequested = () => drawerOpened = true;
            await harness.ViewModel.OpenDetailsAsync(Hit(ContentSource.Modrinth, "demo", "Demo", 1));
            VersionPickerItem item = harness.ViewModel.DetailGroups[0].Items[0];

            Assert.False(harness.ViewModel.InstallVersionItemCommand.CanExecute(item));
            Assert.Null(harness.ViewModel.SelectedFile);
            Assert.True(harness.ViewModel.ShowNoCompatibleFiles);
            Assert.Equal(L.ContentUi.NoCompatibleFileTitle, harness.ViewModel.NoCompatibleFileTitleLabel);
            Assert.Equal(L.ContentUi.NoCompatibleFile, harness.ViewModel.NoCompatibleFileLabel);
            await harness.ViewModel.InstallVersionItemAsync(item);

            Assert.Null(toast);
            Assert.False(drawerOpened);
            Assert.Empty(harness.Installer.Requests);
            Assert.Equal(L.Content.Mod.Incompatible, harness.Dialogs.LastMessage);
            harness.ViewModel.CloseDetails();
            Assert.False(harness.ViewModel.ShowNoCompatibleFiles);
        }

        [Fact]
        public void VersionGroupsRecognizeOptiFine()
        {
            ProjectFileEntry file = FileEntry("capes.jar", "Capes", "1.20.1", "optifine");

            IList<VersionGroup> groups = VersionGroup.Build(new List<ProjectFileEntry> { file }, null);

            Assert.Equal(VersionLoader.OptiFine, Assert.Single(groups).Loader);
        }

        [Fact]
        public async Task FirstSelectModSectionTriggersSearch()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Results = new List<SearchHit> { Hit(ContentSource.Modrinth, "m1", "M1", 1) };
            var harness = new Harness(provider);

            harness.ViewModel.SelectSection(ContentSection.Mod);

            await WaitUntilAsync(() => !harness.ViewModel.IsSearching && harness.ViewModel.Results.Count == 1);
            Assert.NotEmpty(provider.SearchCalls);
        }

        [Fact]
        public void WorldSectionFiltersModrinthSource()
        {
            var mr = new FakeProvider(ContentSource.Modrinth);
            var cf = new FakeProvider(ContentSource.CurseForge);
            var harness = new Harness(mr, cf);

            harness.ViewModel.SelectSection(ContentSection.World);

            Assert.True(harness.ViewModel.IsWorldSection);
            Assert.Equal(2, harness.ViewModel.VisibleSources.Count);
            Assert.DoesNotContain(harness.ViewModel.VisibleSources, o => o.Value == "modrinth");

            harness.ViewModel.SelectedSource = harness.ViewModel.Sources.Single(o => o.Value == "modrinth");
            Assert.Equal("curseforge", harness.ViewModel.SelectedSource.Value);
        }

        [Fact]
        public async Task WorldDetailsDoNotFilterFilesByGameVersion()
        {
            var cf = new FakeProvider(ContentSource.CurseForge);
            cf.Results = new List<SearchHit> { Hit(ContentSource.CurseForge, "w1", "Map", 10) };
            cf.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "map.zip" },
            };
            var harness = new Harness(cf);
            harness.ViewModel.SelectSection(ContentSection.World);
            await harness.ViewModel.SearchAsync();
            var versionOption = harness.ViewModel.GameVersions.First(o => !string.IsNullOrEmpty(o.Value));
            harness.ViewModel.SelectedGameVersion = versionOption;

            await harness.ViewModel.OpenDetailsAsync(harness.ViewModel.Results[0].Hit);

            Assert.Equal(string.Empty, cf.FilesMcVersion);
            Assert.Single(harness.ViewModel.Files);
        }

        [Fact]
        public async Task OpenSavesFolderOpensTargetSavesDirectory()
        {
            var harness = new Harness(new FakeProvider(ContentSource.CurseForge));
            harness.ViewModel.SelectSection(ContentSection.World);

            await harness.ViewModel.OpenSavesFolderAsync();

            string folder = Assert.Single(harness.Shell.OpenedFolders);
            Assert.Contains("target-1", folder);
        }

        [Fact]
        public async Task SwitchingBackToCachedSectionRestoresWithoutNetwork()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Results = new List<SearchHit> { Hit(ContentSource.Modrinth, "m1", "M1", 1) };
            var harness = new Harness(provider);
            await harness.ViewModel.SearchAsync();
            Assert.Single(harness.ViewModel.Results);

            harness.ViewModel.SelectSection(ContentSection.Shader);
            await WaitUntilAsync(() => !harness.ViewModel.IsSearching);
            int callsAfterShader = provider.SearchCalls.Count;

            harness.ViewModel.SelectSection(ContentSection.Mod);

            Assert.Single(harness.ViewModel.Results);
            Assert.Equal(callsAfterShader, provider.SearchCalls.Count);
        }

        [Fact]
        public async Task LoadMoreUsesIndependentOffsetForRecoveredSource()
        {
            var mr = new FakeProvider(ContentSource.Modrinth);
            mr.SearchHandler = (q, v, t, l, offset, ct) => Task.FromResult(PagedHits(offset));
            var cf = new FakeProvider(ContentSource.CurseForge);
            bool failFirst = true;
            cf.SearchHandler = (q, v, t, l, offset, ct) =>
            {
                if (failFirst)
                {
                    return Task.FromException<List<SearchHit>>(new InvalidOperationException("down"));
                }
                return Task.FromResult(PagedHits(offset));
            };
            var harness = new Harness(mr, cf);
            harness.ViewModel.SelectedSource = harness.ViewModel.Sources[0];
            mr.SearchCalls.Clear();
            cf.SearchCalls.Clear();
            await harness.ViewModel.SearchAsync();

            failFirst = false;
            await harness.ViewModel.RequestMoreAsync();

            Assert.Equal(new[] { 0, 0 }, new[] { cf.SearchCalls[0].Offset, cf.SearchCalls[1].Offset });
            Assert.Equal(new[] { 0, 50 }, new[] { mr.SearchCalls[0].Offset, mr.SearchCalls[1].Offset });
        }

        [Fact]
        public async Task FastSourceResultsAppearBeforeSlowSourceCompletes()
        {
            var fast = new FakeProvider(ContentSource.Modrinth);
            fast.Results = new List<SearchHit> { Hit(ContentSource.Modrinth, "fast", "Fast", 1) };
            var slow = new FakeProvider(ContentSource.CurseForge);
            var gate = new TaskCompletionSource<List<SearchHit>>(TaskCreationOptions.RunContinuationsAsynchronously);
            slow.SearchHandler = (q, v, t, l, offset, ct) => gate.Task;
            var harness = new Harness(fast, slow);
            harness.ViewModel.SelectedSource = harness.ViewModel.Sources[0];
            try
            {
                Task search = harness.ViewModel.SearchAsync();
                await WaitUntilAsync(() => harness.ViewModel.Results.Count == 1);
                Assert.True(harness.ViewModel.IsSearching);
                Assert.Equal("fast", harness.ViewModel.Results[0].ProjectId);
                gate.SetResult(new List<SearchHit> { Hit(ContentSource.CurseForge, "slow", "Slow", 2) });
                await search;
                Assert.Equal(2, harness.ViewModel.Results.Count);
                Assert.False(harness.ViewModel.IsSearching);
            }
            finally
            {
                gate.TrySetResult(new List<SearchHit>());
            }
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            for (int i = 0; i < 300 && !condition(); i++)
            {
                await Task.Delay(10);
            }

            Assert.True(condition());
        }

        [Fact]
        public async Task SectionSwitchClearsResultsAndShowsLoading()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Results = new List<SearchHit> { Hit(ContentSource.Modrinth, "a", "A", 1) };
            var harness = new Harness(provider);
            await harness.ViewModel.SearchAsync();
            Assert.True(harness.ViewModel.HasResults);

            var gate = new TaskCompletionSource<List<SearchHit>>(TaskCreationOptions.RunContinuationsAsynchronously);
            provider.SearchHandler = (q, v, t, l, offset, ct) => gate.Task;
            harness.ViewModel.SelectSection(ContentSection.ResourcePack);

            Assert.Empty(harness.ViewModel.Results);
            Assert.True(harness.ViewModel.ShowInitialLoading);

            gate.SetResult(new List<SearchHit> { Hit(ContentSource.Modrinth, "b", "B", 1) });
            await WaitUntilAsync(() => !harness.ViewModel.IsSearching);
            Assert.True(harness.ViewModel.HasResults);
        }

        [Fact]
        public async Task InstallFailureAutomaticallyRetriesWithoutPrompt()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "pack.mrpack", DisplayName = "Pack", Url = "https://example.com/p.mrpack", Size = 100 },
            };
            var harness = new Harness(provider);
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "pack", Name = "Pack" };
            await harness.ViewModel.OpenDetailsAsync(hit);
            VersionPickerItem item = harness.ViewModel.DetailGroups[0].Items[0];
            harness.Installer.FirstError = new InvalidOperationException("下载失败：pack.mrpack");

            await harness.ViewModel.InstallVersionItemAsync(item);

            Assert.Equal(2, harness.Installer.Requests.Count);
            Assert.Same(provider.Files[0], harness.Installer.Requests[1].File);
            Assert.True(harness.Installer.Requests[1].CreateInstanceIfMissing);
            Assert.False(harness.ViewModel.IsInstalling);
            Assert.Null(harness.Dialogs.LastRetryMessage);
            Assert.Null(harness.Dialogs.LastMessage);
        }

        [Fact]
        public async Task InstallFailureMessageIncludesInnermostCause()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "pack.mrpack", DisplayName = "Pack", Url = "https://example.com/p.mrpack", Size = 100 },
            };
            var harness = new Harness(provider);
            harness.ViewModel.SelectSection(ContentSection.Modpack);
            await harness.ViewModel.OpenDetailsAsync(new SearchHit { Source = ContentSource.Modrinth, ProjectId = "pack", Name = "Pack" });
            harness.Installer.Handler = _ => Task.FromException(new InvalidOperationException(
                "下载失败：pack.mrpack",
                new IOException("所有下载源都不可用", new System.Net.Http.HttpRequestException("TLS EOF"))));

            await harness.ViewModel.InstallVersionItemAsync(harness.ViewModel.DetailGroups[0].Items[0]);

            Assert.Equal(3, harness.Installer.Requests.Count);
            Assert.Null(harness.Dialogs.LastRetryMessage);
            Assert.NotNull(harness.Dialogs.LastMessage);
            Assert.Contains("下载失败：pack.mrpack", harness.Dialogs.LastMessage);
            Assert.Contains("TLS EOF", harness.Dialogs.LastMessage);
        }

        [Fact]
        public async Task ModInstallWithoutTargetShowsSelectTargetError()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium", Url = "https://example.com/sodium.jar", Size = 100 },
            };
            var harness = new Harness(provider);
            harness.Targets.Result.Clear();
            harness.ViewModel.RefreshTargets();
            harness.ViewModel.SelectSection(ContentSection.Mod);
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "sodium", Name = "Sodium" };

            await harness.ViewModel.OpenDetailsAsync(hit);
            await harness.ViewModel.InstallVersionItemAsync(harness.ViewModel.DetailGroups[0].Items[0]);

            Assert.Equal(MoonLauncher.Core.Localization.L.ContentUi.SelectTarget, harness.Dialogs.LastMessage);
            Assert.Empty(harness.Installer.Requests);
        }

        [Fact]
        public async Task DetailFileRowSelectionUpdatesSelectedFileAndSyncsRows()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var harness = new Harness(provider);
            ContentTarget target = harness.Targets.ListTargets()[0];
            harness.ViewModel.SelectedTarget = target;
            string loaderName = target.Loader.ToString().ToLowerInvariant();
            var first = new ProjectFileEntry
            {
                FileName = "sodium-1.jar",
                DisplayName = "Sodium 1",
                Url = "https://example.com/sodium-1.jar",
                Size = 100,
                GameVersions = { target.McVersion },
                Loaders = { loaderName },
                PublishTime = new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero),
            };
            var second = new ProjectFileEntry
            {
                FileName = "sodium-2.jar",
                DisplayName = "Sodium 2",
                Url = "https://example.com/sodium-2.jar",
                Size = 100,
                GameVersions = { target.McVersion },
                Loaders = { loaderName },
                PublishTime = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero),
            };
            provider.Files = new List<ProjectFileEntry> { first, second };
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "sodium", Name = "Sodium" };

            await harness.ViewModel.OpenDetailsAsync(hit);

            DetailFileGroup group = Assert.Single(harness.ViewModel.DetailFileGroups);
            Assert.Equal(2, group.Items.Count);
            Assert.Same(first, harness.ViewModel.SelectedFile);
            Assert.True(group.Items[0].IsSelected);
            Assert.False(group.Items[1].IsSelected);

            group.Items[1].IsSelected = true;

            Assert.Same(second, harness.ViewModel.SelectedFile);
            Assert.False(group.Items[0].IsSelected);
            Assert.True(group.Items[1].IsSelected);
        }
        [Fact]
        public async Task InstallThroughTasksRegistersCompletedTask()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Files = new List<ProjectFileEntry>
            {
                new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium", Url = "https://example.com/sodium.jar", Size = 100 },
            };
            var harness = new Harness(tasks, provider);
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "sodium", Name = "Sodium" };

            await harness.ViewModel.OpenDetailsAsync(hit);
            await harness.ViewModel.InstallVersionItemAsync(harness.ViewModel.DetailGroups[0].Items[0]);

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
        public async Task DuplicateContentTargetIsRejectedWhileTaskIsActive()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var harness = new Harness(tasks, new FakeProvider(ContentSource.Modrinth));
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            harness.Installer.Gate = gate;
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            var file = new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium" };
            try
            {
                await harness.ViewModel.InstallAsync(file);
                await WaitUntilAsync(() => harness.Installer.Requests.Count == 1);
                await harness.ViewModel.InstallAsync(file);

                Assert.Single(harness.Installer.Requests);
                Assert.Equal(L.Tasks.DuplicateTarget, harness.Dialogs.LastMessage);
                Assert.Single(tasks.GetActiveTasks());
            }
            finally
            {
                gate.TrySetResult(true);
            }

            await WaitUntilAsync(() => tasks.GetHistory().Count == 1);
            Assert.False(harness.ViewModel.IsInstalling);
        }

        [Fact]
        public async Task DifferentContentTargetsRunInParallel()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var harness = new Harness(tasks, new FakeProvider(ContentSource.Modrinth));
            var firstGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            harness.Installer.Handler = request => request.VersionId == "target-1" ? firstGate.Task : secondGate.Task;
            var file = new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium" };
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            await harness.ViewModel.InstallAsync(file);
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[1];
            await harness.ViewModel.InstallAsync(file);

            await WaitUntilAsync(() => harness.Installer.Requests.Count == 2);
            Assert.Equal(2, tasks.GetActiveTasks().Count);
            Assert.True(harness.ViewModel.IsInstalling);

            firstGate.SetResult(true);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 1);
            Assert.True(harness.ViewModel.IsInstalling);
            secondGate.SetResult(true);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 2);
            Assert.False(harness.ViewModel.IsInstalling);
        }

        [Fact]
        public async Task ContentTaskReportsRealTransferMetrics()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var harness = new Harness(tasks, new FakeProvider(ContentSource.Modrinth));
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            harness.Installer.Gate = gate;
            harness.Installer.DetailedHandler = request => new ContentDownloadProgress
            {
                Ratio = 0.5,
                SpeedBytesPerSecond = 4096,
                ReceivedBytes = 1024,
                TotalBytes = 2048,
                SourceName = "cdn.example",
            };
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            var file = new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium" };

            await harness.ViewModel.InstallAsync(file);
            await WaitUntilAsync(() => tasks.GetActiveTasks().Count == 1 && tasks.GetActiveTasks()[0].SpeedBytesPerSecond == 4096);
            TaskSnapshot snapshot = tasks.GetActiveTasks()[0];
            Assert.Equal(50, snapshot.Progress);
            Assert.Equal(1024, snapshot.ReceivedBytes);
            Assert.Equal(2048, snapshot.TotalBytes);
            Assert.Equal("cdn.example", snapshot.Source);

            gate.TrySetResult(true);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 1);
        }

        [Fact]
        public async Task FailedTaskRetryRestoresTrackingAndReleasesTargetAgain()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var harness = new Harness(tasks, new FakeProvider(ContentSource.Modrinth));
            int calls = 0;
            harness.Installer.Handler = _ => Interlocked.Increment(ref calls) <= 3
                ? Task.FromException(new InvalidOperationException("attempt failed"))
                : Task.CompletedTask;
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            var file = new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium" };

            await harness.ViewModel.InstallAsync(file);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 1 && !harness.ViewModel.IsInstalling);
            TaskSnapshot failed = tasks.GetHistory()[0];
            Assert.Equal(TaskState.Failed, failed.State);
            Assert.Equal(3, harness.Installer.Requests.Count);

            tasks.Retry(failed.Id);
            await WaitUntilAsync(() => harness.Installer.Requests.Count == 4 && tasks.GetHistory().Count == 1 && tasks.GetHistory()[0].State == TaskState.Completed);
            await WaitUntilAsync(() => !harness.ViewModel.IsInstalling);

            await harness.ViewModel.InstallAsync(file);
            await WaitUntilAsync(() => harness.Installer.Requests.Count == 5);
        }

        [Fact]
        public async Task PageCancelCancelsTheRealBackgroundTask()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var harness = new Harness(tasks, new FakeProvider(ContentSource.Modrinth));
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            harness.Installer.Gate = gate;
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            var file = new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium" };

            await harness.ViewModel.InstallAsync(file);
            await WaitUntilAsync(() => harness.Installer.Requests.Count == 1);
            harness.ViewModel.CancelInstallCommand.Execute(null);

            Assert.True(harness.Installer.LastCancellationToken.IsCancellationRequested);
            gate.TrySetResult(true);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 1);
            Assert.Equal(TaskState.Cancelled, tasks.GetHistory()[0].State);
            await WaitUntilAsync(() => !harness.ViewModel.IsInstalling);
        }

        [Fact]
        public async Task ParallelContentTasksKeepIndependentProgressAndAggregatePageProgress()
        {
            var tasks = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var harness = new Harness(tasks, new FakeProvider(ContentSource.Modrinth));
            var firstGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            harness.Installer.Handler = request => request.VersionId == "target-1" ? firstGate.Task : secondGate.Task;
            harness.Installer.ProgressHandler = (request, progress) => progress.Report(request.VersionId == "target-1" ? 0.2 : 0.8);
            var file = new ProjectFileEntry { FileName = "sodium.jar", DisplayName = "Sodium" };
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[0];
            await harness.ViewModel.InstallAsync(file);
            harness.ViewModel.SelectedTarget = harness.Targets.ListTargets()[1];
            await harness.ViewModel.InstallAsync(file);

            await WaitUntilAsync(() =>
            {
                IReadOnlyList<TaskSnapshot> active = tasks.GetActiveTasks();
                return harness.ViewModel.InstallPercent == 50
                    && active.Count == 2
                    && active[0].Progress > 0
                    && active[1].Progress > 0;
            });
            Assert.Contains(tasks.GetActiveTasks(), task => task.Progress == 20);
            Assert.Contains(tasks.GetActiveTasks(), task => task.Progress == 80);

            firstGate.TrySetResult(true);
            secondGate.TrySetResult(true);
            await WaitUntilAsync(() => tasks.GetHistory().Count == 2);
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

            Assert.Equal(7, harness.ViewModel.Sections.Count);
            harness.ViewModel.SelectSectionCommand.Execute(ContentSection.Game);
            await harness.ViewModel.SearchAsync();

            Assert.True(harness.ViewModel.IsGameSection);
            Assert.False(harness.ViewModel.IsResourceSection);
            Assert.Empty(provider.SearchCalls);
            harness.ViewModel.SelectSection(ContentSection.ResourcePack);
            Assert.Equal(ContentProjectType.ResourcePack, harness.ViewModel.ProjectType);
            Assert.False(harness.ViewModel.ShowLoaderFilter);
            harness.ViewModel.SelectSection(ContentSection.World);
            Assert.Equal(ContentProjectType.World, harness.ViewModel.ProjectType);
            Assert.False(harness.ViewModel.ShowLoaderFilter);
            Assert.False(harness.ViewModel.SupportsLocalContent);
        }

        private static SearchHit Hit(ContentSource source, string id, string name, long downloads)
        {
            return new SearchHit { Source = source, ProjectId = id, Name = name, Downloads = downloads };
        }

        private static ProjectFileEntry FileEntry(string fileName, string displayName, string mcVersion, string loader)
        {
            var entry = new ProjectFileEntry
            {
                FileName = fileName,
                DisplayName = displayName,
                Url = "https://example.com/" + fileName,
                Size = 100,
            };
            entry.GameVersions.Add(mcVersion);
            entry.Loaders.Add(loader);
            return entry;
        }



        [Fact]
        public async Task OpenDetailsShowsDetailViewAndCloseKeepsResults()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var hit = new SearchHit
            {
                Source = ContentSource.Modrinth,
                ProjectId = "sodium",
                Name = "Sodium",
                Author = "jellysquid3",
                Description = "Rendering engine",
                Downloads = 32800000,
            };
            provider.Results = new List<SearchHit> { hit };
            var harness = new Harness(provider);
            ContentTarget target = harness.Targets.ListTargets()[0];
            harness.ViewModel.SelectedTarget = target;
            harness.ViewModel.SearchText = "sodium";
            await harness.ViewModel.SearchAsync();
            var row = harness.ViewModel.Results[0];

            harness.ViewModel.OpenDetailsCommand.Execute(row);

            Assert.True(harness.ViewModel.IsDetailsOpen);
            Assert.Same(row, harness.ViewModel.SelectedResult);
            Assert.Same(hit, harness.ViewModel.SelectedResult.Hit);
            Assert.Contains(target.McVersion, harness.ViewModel.DetailNoteText);

            harness.ViewModel.CloseDetailsCommand.Execute(null);

            Assert.False(harness.ViewModel.IsDetailsOpen);
            Assert.Equal("sodium", harness.ViewModel.SearchText);
            Assert.Same(row, harness.ViewModel.Results[0]);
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
        public async Task ConfirmImportWithPathCreatesNewInstanceByDefault()
        {
            var harness = new Harness();
            ContentTarget target = harness.Targets.ListTargets()[0];
            harness.ViewModel.SelectedTarget = target;
            harness.Modpacks.NewInstanceResult = new ImportedPack { Name = "Imported", VersionId = target.Id };
            string toast = null;
            bool drawerOpened = false;
            harness.ViewModel.ToastRequested = message => toast = message;
            harness.ViewModel.OpenTaskDrawerRequested = () => drawerOpened = true;
            harness.ViewModel.OpenImportDialog();
            harness.ViewModel.ImportPackPath = "C:/packs/example.mrpack";

            await harness.ViewModel.ConfirmImportAsync();

            Assert.False(harness.ViewModel.IsImportDialogOpen);
            Assert.False(harness.ViewModel.HasImportPathError);
            Assert.Equal("C:/packs/example.mrpack", harness.Modpacks.NewInstancePackPath);
            Assert.Null(harness.Modpacks.ImportTarget);
            Assert.Null(toast);
            Assert.False(drawerOpened);
            Assert.Equal(target.Id, harness.ViewModel.SelectedTarget.Id);
            Assert.Equal(string.Empty, harness.ViewModel.SelectedGameVersion.Value);
        }

        [Fact]
        public async Task ConfirmImportWithUpdateSelectedCheckedImportsIntoTarget()
        {
            var harness = new Harness();
            ContentTarget target = harness.Targets.ListTargets()[0];
            harness.ViewModel.SelectedTarget = target;
            harness.ViewModel.OpenImportDialog();
            harness.ViewModel.ImportPackPath = "C:/packs/example.mrpack";
            harness.ViewModel.ImportIntoSelectedInstance = true;

            await harness.ViewModel.ConfirmImportAsync();

            Assert.False(harness.ViewModel.IsImportDialogOpen);
            Assert.Equal(target.Id, harness.Modpacks.ImportTarget);
            Assert.Null(harness.Modpacks.NewInstancePackPath);
        }

        [Fact]
        public void OnNavigatedToRefreshesTargetsWithoutLockingVersionFilter()
        {
            var harness = new Harness();
            Assert.DoesNotContain(harness.ViewModel.GameVersions, option => option.Value == "1.21.4");
            harness.Targets.Result.Add(new ContentTarget { Id = "new-pack", McVersion = "1.21.4", Loader = VersionLoader.Fabric });

            harness.ViewModel.OnNavigatedTo();

            Assert.Contains(harness.ViewModel.GameVersions, option => option.Value == "1.21.4");
            Assert.Equal(string.Empty, harness.ViewModel.SelectedGameVersion.Value);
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
            var hit = new SearchHit { Source = ContentSource.Modrinth, ProjectId = "sodium", Name = "Sodium" };
            provider.Results = new List<SearchHit> { hit };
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
            await harness.ViewModel.SearchAsync();

            await harness.ViewModel.OpenDetailsAsync(hit);
            await harness.ViewModel.InstallVersionItemAsync(harness.ViewModel.DetailGroups[0].Items[0]);

            Assert.Contains("Sodium", toast);
            Assert.True(drawerOpened);
        }

        [Fact]
        public async Task SearchLoadsRowIconsAndRaisesPropertyChanged()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Results = new List<SearchHit>
            {
                new SearchHit { Source = ContentSource.Modrinth, ProjectId = "a", Name = "A", IconUrl = "https://example.test/a.png" }
            };
            var gate = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var http = new FakeIconHttp { BytesHandler = url => gate.Task };
            var decoder = new FakeImageDecoder();
            var harness = new Harness(null, new ContentIconService(http), decoder, provider);
            await harness.ViewModel.SearchAsync();
            var row = Assert.Single(harness.ViewModel.Results);
            var changed = new List<string>();
            row.PropertyChanged += (sender, args) => changed.Add(args.PropertyName);

            gate.SetResult(new byte[] { 9 });
            for (int i = 0; i < 200 && !row.HasIcon; i++)
            {
                await Task.Delay(10);
            }

            Assert.True(row.HasIcon);
            Assert.Same(decoder.Decoded, row.Icon);
            Assert.Contains("Icon", changed);
            Assert.Contains("HasIcon", changed);
            Assert.Equal(128, decoder.LastMaxWidth);
        }

        [Fact]
        public async Task NewSearchCancelsPreviousRowIconLoad()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Results = new List<SearchHit>
            {
                new SearchHit { Source = ContentSource.Modrinth, ProjectId = "old", Name = "Old", IconUrl = "https://example.test/old.png" }
            };
            var gate = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var http = new FakeIconHttp { BytesHandler = url => gate.Task };
            var harness = new Harness(null, new ContentIconService(http), new FakeImageDecoder(), provider);
            try
            {
                await harness.ViewModel.SearchAsync();
                await WaitUntilAsync(() => http.Calls == 1);
                CancellationToken oldIconToken = http.LastCancellationToken;

                provider.Results = new List<SearchHit>
                {
                    new SearchHit { Source = ContentSource.Modrinth, ProjectId = "new", Name = "New" }
                };
                await harness.ViewModel.SearchAsync();

                await WaitUntilAsync(() => oldIconToken.IsCancellationRequested);
                Assert.False(harness.ViewModel.Results[0].HasIcon);
            }
            finally
            {
                gate.TrySetResult(new byte[] { 1 });
            }
        }

        [Fact]
        public async Task RowWithoutIconUrlKeepsHasIconFalse()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Results = new List<SearchHit>
            {
                new SearchHit { Source = ContentSource.Modrinth, ProjectId = "a", Name = "A" }
            };
            var http = new FakeIconHttp();
            var harness = new Harness(null, new ContentIconService(http), new FakeImageDecoder(), provider);

            await harness.ViewModel.SearchAsync();
            await Task.Delay(50);

            var row = Assert.Single(harness.ViewModel.Results);
            Assert.False(row.HasIcon);
            Assert.Equal(0, http.Calls);
        }

        [Fact]
        public async Task DetailsDialogLoadsDetailsIcon()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Results = new List<SearchHit>
            {
                new SearchHit { Source = ContentSource.Modrinth, ProjectId = "a", Name = "A" }
            };
            provider.Details = new ProjectDetails { Source = ContentSource.Modrinth, ProjectId = "a", Name = "A", IconUrl = "https://example.test/d.png" };
            var gate = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var http = new FakeIconHttp { BytesHandler = url => gate.Task };
            var decoder = new FakeImageDecoder();
            var harness = new Harness(null, new ContentIconService(http), decoder, provider);
            await harness.ViewModel.SearchAsync();
            var row = Assert.Single(harness.ViewModel.Results);
            var changed = new List<string>();
            harness.ViewModel.PropertyChanged += (sender, args) => changed.Add(args.PropertyName);

            Task pending = harness.ViewModel.OpenDetailsAsync(row.Hit);
            gate.SetResult(new byte[] { 7 });
            for (int i = 0; i < 200 && !harness.ViewModel.HasDetailsIcon; i++)
            {
                await Task.Delay(10);
            }

            Assert.True(harness.ViewModel.HasDetailsIcon);
            Assert.Same(decoder.Decoded, harness.ViewModel.DetailsIcon);
            Assert.Contains("DetailsIcon", changed);
            Assert.Contains("HasDetailsIcon", changed);
        }

        [Fact]
        public async Task SearchLoadsOnlyFirstPageUntilMoreRequested()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.SearchHandler = (q, v, t, l, offset, ct) => Task.FromResult(PagedHits(offset));
            var harness = new Harness(provider);

            await harness.ViewModel.SearchAsync();

            Assert.Equal(50, harness.ViewModel.Results.Count);
            Assert.True(harness.ViewModel.CanLoadMore);
            Assert.Single(provider.SearchCalls);

            await harness.ViewModel.RequestMoreAsync();
            Assert.Equal(100, harness.ViewModel.Results.Count);
            Assert.True(harness.ViewModel.CanLoadMore);

            await harness.ViewModel.RequestMoreAsync();
            Assert.Equal(120, harness.ViewModel.Results.Count);
            Assert.False(harness.ViewModel.CanLoadMore);
            Assert.Equal(new[] { 0, 50, 100 }, new[]
            {
                provider.SearchCalls[0].Offset,
                provider.SearchCalls[1].Offset,
                provider.SearchCalls[2].Offset,
            });
            Assert.Equal("p0", harness.ViewModel.Results[0].ProjectId);
            Assert.Equal("p119", harness.ViewModel.Results[119].ProjectId);
        }

        [Fact]
        public async Task ConcurrentRequestMoreTriggersSinglePageFetch()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var gate = new TaskCompletionSource<List<SearchHit>>(TaskCreationOptions.RunContinuationsAsynchronously);
            provider.SearchHandler = (q, v, t, l, offset, ct) =>
                offset == 0 ? Task.FromResult(PagedHits(0)) : gate.Task;
            var harness = new Harness(provider);
            await harness.ViewModel.SearchAsync();

            Task first = harness.ViewModel.RequestMoreAsync();
            Task second = harness.ViewModel.RequestMoreAsync();
            gate.SetResult(PagedHits(50));
            await first;
            await second;

            Assert.Equal(2, provider.SearchCalls.Count);
            Assert.Equal(100, harness.ViewModel.Results.Count);
        }

        [Fact]
        public async Task DefaultSortOrdersByDownloadsDescending()
        {
            var provider = new FakeProvider(ContentSource.Modrinth)
            {
                Results = new List<SearchHit>
                {
                    Hit(ContentSource.Modrinth, "low", "Low", 10),
                    Hit(ContentSource.Modrinth, "high", "High", 500),
                }
            };
            var harness = new Harness(provider);
            Assert.Equal(ContentSort.Downloads, harness.ViewModel.SelectedSort.Value);

            await harness.ViewModel.SearchAsync();

            Assert.Equal("high", harness.ViewModel.Results[0].ProjectId);
        }
        [Fact]
        public async Task StartingNewSearchCancelsInFlightSearch()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            var gate = new TaskCompletionSource<List<SearchHit>>(TaskCreationOptions.RunContinuationsAsynchronously);
            provider.SearchHandler = (q, v, t, l, offset, ct) => gate.Task;
            var harness = new Harness(provider);

            Task first = harness.ViewModel.SearchAsync();
            Task second = harness.ViewModel.SearchAsync();
            gate.SetResult(PagedHits(0));
            await first;
            await second;

            Assert.False(harness.ViewModel.IsSearching);
            Assert.Equal(50, harness.ViewModel.Results.Count);
            Assert.Equal("p0", harness.ViewModel.Results[0].ProjectId);
        }

        private static List<SearchHit> PagedHits(int offset)
        {
            var hits = new List<SearchHit>();
            int count = offset >= 100 ? 20 : 50;
            for (int i = offset; i < offset + count; i++)
            {
                hits.Add(Hit(ContentSource.Modrinth, "p" + i, "P" + i, 1000 - i));
            }

            return hits;
        }

        [Fact]
        public async Task ShortPageDisablesRequestMore()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Results = new List<SearchHit> { Hit(ContentSource.Modrinth, "a", "A", 1) };
            var harness = new Harness(provider);

            await harness.ViewModel.SearchAsync();

            Assert.False(harness.ViewModel.CanLoadMore);
            await harness.ViewModel.RequestMoreAsync();
            Assert.Single(provider.SearchCalls);
        }

        [Fact]
        public async Task FilteredShortPageUsesProviderPaginationMetadata()
        {
            var provider = new FakeProvider(ContentSource.CurseForge);
            provider.Results = new List<SearchHit> { Hit(ContentSource.CurseForge, "a", "A", 1) };
            provider.HasMore = true;
            var harness = new Harness(provider);
            harness.ViewModel.SelectedSource = harness.ViewModel.Sources.Single(o => o.Value == "curseforge");
            provider.SearchCalls.Clear();

            await harness.ViewModel.SearchAsync();

            Assert.Single(harness.ViewModel.Results);
            Assert.True(harness.ViewModel.CanLoadMore);
            await harness.ViewModel.RequestMoreAsync();
            Assert.Equal(new[] { 0, 50 }, new[] { provider.SearchCalls[0].Offset, provider.SearchCalls[1].Offset });
        }

        [Fact]
        public async Task FailedSourceSetsSourceErrorText()
        {
            var provider = new FakeProvider(ContentSource.CurseForge);
            provider.SearchHandler = (q, v, t, l, offset, ct) =>
                Task.FromException<List<SearchHit>>(new InvalidOperationException("down"));
            var harness = new Harness(provider);
            harness.ViewModel.SelectedSource = harness.ViewModel.Sources.Single(o => o.Value == "curseforge");

            await harness.ViewModel.SearchAsync();

            Assert.True(harness.ViewModel.HasSourceError);
            Assert.Contains("CurseForge", harness.ViewModel.SourceErrorText);
        }

        [Fact]
        public async Task UpdatedSortOrdersByUpdatedAtDescending()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Results = new List<SearchHit>
            {
                DatedHit("old", new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc), null),
                DatedHit("new", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), null),
                DatedHit("mid", new DateTime(2023, 6, 1, 0, 0, 0, DateTimeKind.Utc), null),
            };
            var harness = new Harness(provider);
            harness.ViewModel.SelectedSort = harness.ViewModel.Sorts[1];

            await harness.ViewModel.SearchAsync();

            Assert.Equal(new[] { "new", "mid", "old" }, ProjectIds(harness.ViewModel.Results));
        }

        [Fact]
        public async Task NewestSortOrdersByCreatedAtDescending()
        {
            var provider = new FakeProvider(ContentSource.Modrinth);
            provider.Results = new List<SearchHit>
            {
                DatedHit("a", null, new DateTime(2022, 5, 1, 0, 0, 0, DateTimeKind.Utc)),
                DatedHit("b", null, new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Utc)),
                DatedHit("c", null, new DateTime(2023, 5, 1, 0, 0, 0, DateTimeKind.Utc)),
            };
            var harness = new Harness(provider);
            harness.ViewModel.SelectedSort = harness.ViewModel.Sorts[2];

            await harness.ViewModel.SearchAsync();

            Assert.Equal(new[] { "b", "c", "a" }, ProjectIds(harness.ViewModel.Results));
        }

        private static SearchHit DatedHit(string id, DateTime? updated, DateTime? created)
        {
            return new SearchHit
            {
                Source = ContentSource.Modrinth,
                ProjectId = id,
                Name = id,
                UpdatedAtUtc = updated,
                CreatedAtUtc = created,
            };
        }

        private static List<string> ProjectIds(IList<SearchResultRow> rows)
        {
            var ids = new List<string>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                ids.Add(rows[i].ProjectId);
            }

            return ids;
        }

        private sealed class Harness
        {
            public Harness(params FakeProvider[] providers)
                : this(null, null, null, providers)
            {
            }

            public Harness(ITaskService tasks, params FakeProvider[] providers)
                : this(tasks, null, null, providers)
            {
            }

            public Harness(ITaskService tasks, ContentIconService iconService, IImageDecoder imageDecoder, params FakeProvider[] providers)
            {
                Translator = new FakeTranslator();
                Targets = new FakeTargetService();
                Installer = new FakeInstaller();
                Local = new FakeLocalService();
                Modpacks = new FakeModpackService();
                Mcmod = new FakeMcmodService();
                Picker = new FakePicker();
                Dialogs = new FakeDialogs();
                Shell = new FakeShell();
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
                    Shell,
                    Translator,
                    tasks,
                    iconService,
                    imageDecoder);
            }

            public ContentViewModel ViewModel { get; private set; }
            public FakeTranslator Translator { get; private set; }
            public FakeTargetService Targets { get; private set; }
            public FakeInstaller Installer { get; private set; }
            public FakeLocalService Local { get; private set; }
            public FakeModpackService Modpacks { get; private set; }
            public FakeMcmodService Mcmod { get; private set; }
            public FakePicker Picker { get; private set; }
            public FakeShell Shell { get; private set; }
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

            public List<ContentTarget> Result = new List<ContentTarget>
            {
                new ContentTarget { Id = "target-1", McVersion = "1.20.1", Loader = VersionLoader.Fabric },
                new ContentTarget { Id = "target-2", McVersion = "1.21.1", Loader = VersionLoader.Forge },
            };

            public List<ContentTarget> ListTargets()
            {
                return new List<ContentTarget>(Result);
            }

            public List<ContentWorld> ListWorlds(string versionId)
            {
                return new List<ContentWorld>(_worlds);
            }

            public string GetLocalDirectory(ContentProjectType type, string versionId, VersionLoader loader, string worldDirectory)
            {
                return type == ContentProjectType.DataPack ? worldDirectory : Path.Combine("mods", versionId);
            }

            public string GetWorldLevelName(string worldDirectoryPath)
            {
                return Path.GetFileName(worldDirectoryPath);
            }
        }

        private sealed class FakeInstaller : IContentInstaller
        {
            private readonly object _requestsGate = new object();
            private readonly List<ContentInstallRequest> _requests = new List<ContentInstallRequest>();
            public TaskCompletionSource<bool> Gate;
            public Func<ContentInstallRequest, Task> Handler;
            public Action<ContentInstallRequest, IProgress<double>> ProgressHandler;
            public Func<ContentInstallRequest, ContentDownloadProgress> DetailedHandler { get; set; }
            public Exception FirstError;
            public CancellationToken LastCancellationToken;

            public IReadOnlyList<ContentInstallRequest> Requests
            {
                get
                {
                    lock (_requestsGate)
                    {
                        return new List<ContentInstallRequest>(_requests);
                    }
                }
            }

            public async Task<string> InstallAsync(
                ContentInstallRequest request,
                IProgress<double> progress,
                CancellationToken cancellationToken,
                Action checkpoint = null,
                IProgress<ContentDownloadProgress> detailedProgress = null)
            {
                lock (_requestsGate)
                {
                    _requests.Add(request);
                }

                LastCancellationToken = cancellationToken;
                IProgress<double> relay = new ProgressRelay(progress, detailedProgress);
                if (ProgressHandler != null)
                {
                    ProgressHandler(request, relay);
                }
                if (DetailedHandler != null && detailedProgress != null)
                {
                    detailedProgress.Report(DetailedHandler(request));
                }
                if (Handler != null)
                {
                    await Handler(request);
                }

                if (FirstError != null)
                {
                    Exception error = FirstError;
                    FirstError = null;
                    throw error;
                }

                if (Gate != null)
                {
                    await Gate.Task;
                }

                relay.Report(1.0);
                return "installed";
            }

            private sealed class ProgressRelay : IProgress<double>
            {
                private readonly IProgress<double> _progress;
                private readonly IProgress<ContentDownloadProgress> _detailed;

                public ProgressRelay(IProgress<double> progress, IProgress<ContentDownloadProgress> detailed)
                {
                    _progress = progress;
                    _detailed = detailed;
                }

                public void Report(double value)
                {
                    if (_detailed != null)
                    {
                        _detailed.Report(new ContentDownloadProgress { Ratio = value });
                    }

                    _progress.Report(value);
                }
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
            public Func<string, CancellationToken, Task<ImportedPack>> NewInstanceHandler;
            public string ImportTarget { get; private set; }
            public string NewInstancePackPath { get; private set; }
            public CancellationToken NewInstanceToken { get; private set; }
            public ImportedPack NewInstanceResult { get; set; }
            public string ExportTarget { get; private set; }
            public string ExportOutput { get; private set; }
            public ModpackInfo ExportInfo { get; private set; }
            public MrpackExportResult ExportResult { get; set; }

            public Task<ImportedPack> ImportAsync(string packPath, string targetVersionId, IProgress<string> progress, CancellationToken cancellationToken)
            {
                ImportTarget = targetVersionId;
                return Task.FromResult(new ImportedPack { Name = "Imported" });
            }

            public Task<ImportedPack> ImportAsNewInstanceAsync(string packPath, string preferredName, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null)
            {
                NewInstancePackPath = packPath;
                NewInstanceToken = cancellationToken;
                if (NewInstanceHandler != null)
                {
                    return NewInstanceHandler(packPath, cancellationToken);
                }

                return Task.FromResult(NewInstanceResult ?? new ImportedPack { Name = "NewPack", VersionId = "NewPack" });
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
            public string LastRetryMessage { get; private set; }
            public bool ConfirmResult { get; set; }
            public bool RetryResult { get; set; }

            public Task ShowMessageAsync(string title, string message)
            {
                LastMessage = message;
                return Task.CompletedTask;
            }

            public Task<bool> ShowRetryAsync(string title, string message, string retryText)
            {
                LastRetryMessage = message;
                return Task.FromResult(RetryResult);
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
            public List<string> OpenedUrls { get; } = new List<string>();

            public void OpenUrl(string url)
            {
                OpenedUrls.Add(url);
            }

            public List<string> OpenedFolders { get; } = new List<string>();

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

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class FakeImageDecoder : IImageDecoder
        {
            public byte[] Decoded { get; private set; }
            public int LastMaxWidth { get; private set; }

            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
            {
                LastMaxWidth = maxWidth;
                Decoded = new byte[] { (byte)(source == null || source.Length == 0 ? 0 : source[0]) };
                return Task.FromResult(Decoded);
            }

            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
            {
                return Task.FromResult(source);
            }
        }

        private sealed class FakeIconHttp : MoonLauncher.Core.Http.IHttpClient
        {
            public Func<string, Task<byte[]>> BytesHandler;
            public int Calls { get; private set; }
            public CancellationToken LastCancellationToken { get; private set; }

            public Task<byte[]> GetBytesAsync(string url)
            {
                return GetBytesAsync(url, CancellationToken.None);
            }

            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken)
            {
                Calls++;
                LastCancellationToken = cancellationToken;
                return BytesHandler(url);
            }

            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url)
            {
                throw new NotSupportedException();
            }

            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<string> GetStringAsync(string url)
            {
                throw new NotSupportedException();
            }

            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<MoonLauncher.Core.Http.RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<MoonLauncher.Core.Json.JNode> PostJsonAsync(string url, MoonLauncher.Core.Json.JNode body, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<MoonLauncher.Core.Json.JNode> PostJsonAsync(string url, MoonLauncher.Core.Json.JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<MoonLauncher.Core.Json.JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<MoonLauncher.Core.Json.JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }
        }

        private sealed class SearchCall
        {
            public string Query;
            public string McVersion;
            public ContentProjectType Type;
            public VersionLoader Loader;
            public string Sort;
            public string Category;
            public int Offset;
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
            public Func<string, string, ContentProjectType, VersionLoader, int, CancellationToken, Task<List<SearchHit>>> SearchHandler;
            public bool? HasMore { get; set; }
            public string DetailsProjectId { get; private set; }
            public string FilesMcVersion { get; private set; }
            public VersionLoader FilesLoader { get; private set; }

            public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, int offset, CancellationToken cancellationToken)
            {
                return SearchAsync(query, mcVersion, type, VersionLoader.Vanilla, offset, cancellationToken);
            }

            public Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, int offset, CancellationToken cancellationToken)
            {
                return SearchAsync(query, mcVersion, type, loader, null, offset, cancellationToken);
            }

            public async Task<List<SearchHit>> SearchAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, int offset, CancellationToken cancellationToken)
            {
                ContentSearchPage page = await SearchPageAsync(query, mcVersion, type, loader, sort, offset, cancellationToken);
                return page.Hits;
            }

            public Task<ContentSearchPage> SearchPageAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, int offset, CancellationToken cancellationToken)
            {
                return SearchPageAsync(query, mcVersion, type, loader, sort, null, offset, cancellationToken);
            }

            public async Task<ContentSearchPage> SearchPageAsync(string query, string mcVersion, ContentProjectType type, VersionLoader loader, string sort, string category, int offset, CancellationToken cancellationToken)
            {
                SearchCalls.Add(new SearchCall { Query = query, McVersion = mcVersion, Type = type, Loader = loader, Sort = sort, Category = category, Offset = offset });
                List<SearchHit> hits = SearchHandler == null
                    ? Results
                    : await SearchHandler(query, mcVersion, type, loader, offset, cancellationToken);
                return new ContentSearchPage { Hits = hits, HasMore = HasMore ?? hits.Count >= 50 };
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
