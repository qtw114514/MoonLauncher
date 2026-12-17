using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Game;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class LoaderSelectionViewModelTests
    {
        [Fact]
        public async Task VersionsCollapseToEightAndExpandOrSearch()
        {
            var versions = new List<LoaderVersionInfo>();
            for (int i = 1; i <= 12; i++)
            {
                versions.Add(new LoaderVersionInfo { Version = "0." + i + ".0", Label = "0." + i + ".0", IsStable = true });
            }

            var service = new StubInstallService(versions);
            var vm = new LoaderSelectionViewModel(service);
            await vm.LoadAsync("1.20.1", VersionLoader.Fabric, null, false, null);

            Assert.True(vm.HasExpandedCard);
            Assert.Equal(8, vm.VisibleVersions.Count);
            Assert.Contains("13", vm.ToggleShowAllText);

            vm.ShowAllVersions = true;
            Assert.Equal(13, vm.VisibleVersions.Count);

            vm.VersionSearchText = "0.3.0";
            Assert.Single(vm.VisibleVersions);
            Assert.Equal("0.3.0", vm.SelectedVersion.Value);
        }

        [Fact]
        public async Task OptiFineVersionsPrioritizeSelectedForgeCompatibility()
        {
            var service = new StubInstallService(new List<LoaderVersionInfo>
            {
                new LoaderVersionInfo { Version = "47.2.0", Label = "47.2.0", IsStable = true },
            });
            service.OptiFineVersions = new List<LoaderVersionInfo>
            {
                new LoaderVersionInfo { Version = "HD_U_I5", Label = "HD_U_I5", IsStable = true },
                new LoaderVersionInfo { Version = "HD_U_I6", Label = "HD_U_I6", IsStable = true, CompatibleForgeVersion = "47.2.0" },
            };

            var vm = new LoaderSelectionViewModel(service);
            await vm.LoadAsync("1.20.1", VersionLoader.Forge, new LoaderInstallOptions { WithOptiFine = true }, false, null);
            vm.SelectedVersion = vm.VisibleVersions[1];

            Assert.Equal("47.2.0", vm.SelectedLoaderVersionValue);
            Assert.Equal("HD_U_I6", vm.OptiFineVersions[0].Version);
            Assert.True(vm.OptiFineVersions[0].IsCompatibleWithForge);
            Assert.Equal("HD_U_I6", vm.BuildOptions().OptiFineVersion);
            var only = Assert.Single(vm.VisibleOptiFineVersions);
            Assert.Equal("HD_U_I6", only.Version);
            Assert.Equal(L.Versions.BadgeCompatibleForge, only.BadgeText);

            vm.OptiFineSearchText = "I5";
            Assert.Empty(vm.VisibleOptiFineVersions);
        }

        [Fact]
        public async Task LegacyForgeBuildNumberMatchesOptiFineAndAutoAligns()
        {
            var service = new StubInstallService(new List<LoaderVersionInfo>
            {
                new LoaderVersionInfo { Version = "11.15.1.2318-1.8.9", Label = "11.15.1.2318-1.8.9", IsStable = true },
                new LoaderVersionInfo { Version = "11.15.1.1902-1.8.9", Label = "11.15.1.1902-1.8.9", IsStable = true },
            });
            service.OptiFineVersions = new List<LoaderVersionInfo>
            {
                new LoaderVersionInfo { Version = "HD_U_H6", Label = "HD_U_H6", IsStable = true, CompatibleForgeVersion = "Forge #1902" },
            };

            var vm = new LoaderSelectionViewModel(service);
            await vm.LoadAsync("1.8.9", VersionLoader.Forge, new LoaderInstallOptions { WithOptiFine = true }, false, null);

            Assert.Equal("11.15.1.1902-1.8.9", vm.SelectedLoaderVersionValue);
            var only = Assert.Single(vm.VisibleOptiFineVersions);
            Assert.True(only.IsCompatibleWithForge);
        }

        [Fact]
        public async Task ModernVanillaAndNeoForgeDisableOptiFineAndFabricComboWarns()
        {
            var service = new StubInstallService(new List<LoaderVersionInfo>
            {
                new LoaderVersionInfo { Version = "1.0.0", Label = "1.0.0", IsStable = true },
            });

            var vm = new LoaderSelectionViewModel(service);
            await vm.LoadAsync("1.20.1", VersionLoader.Vanilla, null, false, null);

            Assert.False(vm.Cards[0].IsFailed);
            Assert.False(vm.Cards[0].CanOptiFine);
            Assert.False(vm.Cards[2].CanOptiFine);
            Assert.True(vm.Cards[3].CanOptiFine);
            Assert.True(vm.Cards[6].IsAddOnRow);

            vm.SelectLoaderCommand.Execute(vm.Cards[3]);
            vm.SelectLoaderCommand.Execute(vm.Cards[6]);

            Assert.True(vm.Cards[6].IsSelected);
            Assert.Same(vm.Cards[6], vm.ExpandedCard);
            Assert.True(vm.HasWarning);
            Assert.True(vm.BuildOptions().WithOptiFine);
            Assert.Equal("1.20.1 Fabric OptiFine", vm.BuildInstanceName());
        }

        [Fact]
        public async Task FetchFailureExposesCardErrorMessage()
        {
            var service = new StubInstallService(new List<LoaderVersionInfo>())
            {
                ListError = new InvalidOperationException("HTTP 429 from mirror"),
            };
            var vm = new LoaderSelectionViewModel(service);

            await vm.LoadAsync("1.20.1", VersionLoader.Fabric, null, false, null);

            LoaderCardViewModel fabric = vm.Cards.Single(c => c.Loader == VersionLoader.Fabric);
            Assert.True(vm.HasLoadFailure);
            Assert.True(fabric.IsFailed);
            Assert.Equal("HTTP 429 from mirror", fabric.FailureMessage);
            Assert.Contains(L.Versions.VersionsLoadFailed, fabric.FailureDisplayText);
            Assert.Contains("HTTP 429 from mirror", fabric.FailureDisplayText);
        }

        private sealed class StubInstallService : IInstallService
        {
            private readonly List<LoaderVersionInfo> _versions;

            public StubInstallService(List<LoaderVersionInfo> versions)
            {
                _versions = versions;
            }

            public List<LoaderVersionInfo> OptiFineVersions { get; set; } = new List<LoaderVersionInfo>();

            public Exception ListError { get; set; }

            public Task<List<LoaderVersionInfo>> ListLoaderVersionDetailsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                if (ListError != null)
                {
                    return Task.FromException<List<LoaderVersionInfo>>(ListError);
                }

                return Task.FromResult(loader == VersionLoader.OptiFine ? OptiFineVersions : _versions);
            }

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null)
            {
                return Task.FromResult(mcVersion);
            }

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, bool withOptiFine = false)
            {
                return Task.FromResult(mcVersion);
            }

            public Task<string> InstallWithOptionsAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, LoaderInstallOptions options = null)
            {
                return Task.FromResult(mcVersion);
            }

            public Task RepairVersionAsync(string versionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                return Task.FromResult(new List<string>());
            }

            public Task InstallFabricApiAsync(string mcVersion, string versionId, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task InstallModDependencyAsync(string projectId, string mcVersion, string versionId, VersionLoader loader, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public void RemoveOptiFineMod(string versionId, VersionLoader loader)
            {
            }

            public Task DeleteVersionAsync(string versionId)
            {
                return Task.CompletedTask;
            }
        }
    }
}
