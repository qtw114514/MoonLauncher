using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public sealed class LatestWidget : WidgetCore
    {
        private static readonly TimeSpan NormalInterval = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);

        private readonly Func<CancellationToken, Task<List<VersionEntry>>> _fetchVersions;
        private readonly IInstallService _installService;
        private VersionEntry _latestVersion;
        private string _statusText = string.Empty;
        private string _installStage = string.Empty;
        private int _installPercent;
        private bool _isInstalling;
        private int _fetchRunning;

        public LatestWidget(VersionList versionList, IInstallService installService)
            : this(FetchVersions(versionList), installService)
        {
        }

        public LatestWidget(
            Func<CancellationToken, Task<List<VersionEntry>>> fetchVersions,
            IInstallService installService)
            : base(WidgetRegistry.LatestId, NormalInterval)
        {
            if (fetchVersions == null)
            {
                throw new ArgumentNullException("fetchVersions");
            }

            if (installService == null)
            {
                throw new ArgumentNullException("installService");
            }

            _fetchVersions = fetchVersions;
            _installService = installService;
            InstallCommand = new AsyncRelayCommand(InstallAsync, () => CanInstall);
        }

        public override string Title
        {
            get { return L.Widgets.LatestTitle; }
        }

        public AsyncRelayCommand InstallCommand { get; private set; }

        public string VersionId
        {
            get { return _latestVersion == null ? null : _latestVersion.Id; }
        }

        public string DisplayText
        {
            get { return VersionId ?? L.Widgets.LatestUnavailable; }
        }

        public string StatusText
        {
            get { return _statusText; }
        }

        public string InstallStage
        {
            get { return _installStage; }
        }

        public int InstallPercent
        {
            get { return _installPercent; }
        }

        public bool IsInstalling
        {
            get { return _isInstalling; }
        }

        public string InstallLabel
        {
            get { return IsInstalling ? L.Widgets.LatestInstalling : L.Widgets.LatestInstall; }
        }

        public bool CanInstall
        {
            get { return _latestVersion != null && !IsInstalling; }
        }

        public override async Task TickAsync()
        {
            if (Interlocked.CompareExchange(ref _fetchRunning, 1, 0) != 0)
            {
                return;
            }

            try
            {
                List<VersionEntry> entries = await _fetchVersions(CancellationToken.None).ConfigureAwait(false);
                _latestVersion = SelectLatestRelease(entries);
                _statusText = _latestVersion == null ? L.Widgets.LatestUnavailable : string.Empty;
                Interval = NormalInterval;
            }
            catch (Exception)
            {
                _statusText = L.Widgets.LatestLoadFailed;
                Interval = RetryInterval;
            }
            finally
            {
                Interlocked.Exchange(ref _fetchRunning, 0);
            }

            NotifyChanged();
        }

        internal override void RefreshView()
        {
            base.RefreshView();
            InstallCommand.RaiseCanExecuteChanged();
        }

        public async Task InstallAsync()
        {
            VersionEntry version = _latestVersion;
            if (version == null || IsInstalling)
            {
                return;
            }

            _isInstalling = true;
            _installPercent = 0;
            _installStage = string.Empty;
            InstallCommand.RaiseCanExecuteChanged();
            NotifyChanged();
            try
            {
                var progress = new Progress<InstallProgressInfo>(OnInstallProgress);
                await _installService.InstallAsync(
                    VersionLoader.Vanilla,
                    version.Id,
                    null,
                    progress,
                    CancellationToken.None).ConfigureAwait(false);
                _statusText = string.Format(L.Widgets.LatestInstallDone, version.Id);
            }
            catch (Exception ex)
            {
                _statusText = string.Format(L.Widgets.LatestInstallFailed, ex.Message);
            }
            finally
            {
                _isInstalling = false;
                InstallCommand.RaiseCanExecuteChanged();
                NotifyChanged();
            }
        }

        public static VersionEntry SelectLatestRelease(IList<VersionEntry> entries)
        {
            VersionEntry latest = null;
            if (entries == null)
            {
                return null;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                VersionEntry entry = entries[i];
                if (entry == null
                    || string.IsNullOrEmpty(entry.Id)
                    || !string.Equals(entry.Type, "release", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (latest == null || entry.ReleaseTime > latest.ReleaseTime)
                {
                    latest = entry;
                }
            }

            return latest;
        }

        private static Func<CancellationToken, Task<List<VersionEntry>>> FetchVersions(VersionList versionList)
        {
            if (versionList == null)
            {
                throw new ArgumentNullException("versionList");
            }

            return versionList.FetchAsync;
        }

        private void OnInstallProgress(InstallProgressInfo progress)
        {
            if (progress == null)
            {
                return;
            }

            _installStage = progress.Stage ?? string.Empty;
            double clamped = progress.Ratio < 0 ? 0 : (progress.Ratio > 1 ? 1 : progress.Ratio);
            _installPercent = (int)Math.Round(clamped * 100);
            NotifyChanged();
        }
    }
}
