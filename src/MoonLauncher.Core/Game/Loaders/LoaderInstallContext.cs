using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game.Loaders
{
    internal sealed class LoaderInstallContext
    {
        internal const string LoaderVersionField = "moonlauncher:loaderVersion";

        private readonly object _progressSync = new object();
        private string _lastStage;
        private double _lastRatio;

        public LoaderInstallContext(
            IHttpClient http,
            RacingDownloader racingDownloader,
            Downloader downloader,
            MoonLauncher.Core.Settings.Settings settings,
            GameRepo repo,
            string mcVersion,
            string loaderVersion,
            IProgress<InstallProgress> progress,
            CancellationToken cancellationToken)
        {
            Http = http;
            RacingDownloader = racingDownloader;
            Downloader = downloader;
            Settings = settings;
            Repo = repo;
            McVersion = mcVersion;
            LoaderVersion = loaderVersion;
            Progress = progress;
            CancellationToken = cancellationToken;
            ProcessorRunner = new JavaProcessorRunner();
            Options = GameDownloadOptions.Create(settings);
            Action<bool> existingOfflineWaitChanged = Options.OnOfflineWaitChanged;
            Options.OnOfflineWaitChanged = waiting =>
            {
                if (existingOfflineWaitChanged != null)
                {
                    existingOfflineWaitChanged(waiting);
                }

                string stage;
                double ratio;
                lock (_progressSync)
                {
                    if (!waiting && _lastStage == null)
                    {
                        return;
                    }

                    stage = waiting ? L.Game.StageWaitingNetwork : _lastStage;
                    ratio = _lastRatio;
                }

                ReportProgress(stage, ratio);
            };
        }

        internal IProcessorRunner ProcessorRunner { get; set; }

        internal DownloadOptions Options { get; private set; }

        public IHttpClient Http { get; private set; }

        public RacingDownloader RacingDownloader { get; private set; }

        public Downloader Downloader { get; private set; }

        public MoonLauncher.Core.Settings.Settings Settings { get; private set; }

        public GameRepo Repo { get; private set; }

        public string McVersion { get; private set; }

        public string LoaderVersion { get; set; }

        public string CustomVersionId { get; set; }

        public string BaseVersionId { get; set; }

        public bool AllowExisting { get; set; }

        public string NewVersionId { get; set; }

        public string ResolvedLoaderVersion { get; set; }

        public IProgress<InstallProgress> Progress { get; private set; }

        public CancellationToken CancellationToken { get; private set; }

        public async Task<string> GetStringFirstWorkingAsync(IList<string> urls)
        {
            try
            {
                return await SourceRacer.GetStringAsync(Http, urls, CancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (CancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new IOException(L.Http.AllSourcesFailed, ex);
            }
        }

        public async Task<JNode> GetJsonFirstWorkingAsync(IList<string> urls, Func<JNode, bool> validator = null)
        {
            var netHttp = Http as NetHttpClient;
            try
            {
                return await SourceRacer.RaceAsync(
                    urls,
                    async (url, ct) =>
                    {
                        string text = netHttp != null
                            ? await netHttp.GetStringOnceAsync(url, ct).ConfigureAwait(false)
                            : await Http.GetStringAsync(url, ct).ConfigureAwait(false);
                        JNode root = JNode.Parse(text);
                        if (validator != null && !validator(root))
                        {
                            throw new FormatException(L.Loaders.ProfileMissing);
                        }

                        return root;
                    },
                    CancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (CancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new IOException(L.Http.AllSourcesFailed, ex);
            }
        }

        public void Report(string stage, double ratio)
        {
            lock (_progressSync)
            {
                _lastStage = stage;
                _lastRatio = ratio;
            }

            ReportProgress(stage, ratio);
        }

        private void ReportProgress(string stage, double ratio)
        {
            if (Progress != null)
            {
                Progress.Report(new InstallProgress { Stage = stage, Ratio = ratio });
            }
        }

        public async Task DownloadFileAsync(RemoteFile file)
        {
            DownloadItem item = GameDownloadOptions.ToItem(file);
            if (item.IsValid(false))
            {
                return;
            }

            if (item.Urls.Count == 0)
            {
                throw new IOException(L.Game.NoDownloadSource + " (" + Path.GetFileName(file.LocalPath) + ")");
            }

            await Downloader.DownloadFileAsync(item, Options, CancellationToken).ConfigureAwait(false);
        }

        public async Task WriteVersionJsonAsync(JNode json)
        {
            if (!string.IsNullOrWhiteSpace(CustomVersionId))
            {
                NewVersionId = CustomVersionId.Trim();
            }

            GameRepo.ValidateVersionId(NewVersionId);
            GameRepo.ValidateVersionId(BaseVersionId ?? McVersion);
            if (string.Equals(NewVersionId, McVersion, Platform.PlatformInfo.PathComparison))
            {
                throw new InvalidOperationException(L.Game.LoaderTargetMatchesVanilla);
            }

            if (!AllowExisting && !string.IsNullOrWhiteSpace(CustomVersionId) && Directory.Exists(Repo.VersionDir(NewVersionId)))
            {
                throw new InvalidOperationException(string.Format(L.Game.VersionAlreadyExists, NewVersionId));
            }

            json["id"] = JNode.CreateString(NewVersionId);
            json["inheritsFrom"] = JNode.CreateString(BaseVersionId ?? McVersion);
            if (!string.IsNullOrEmpty(ResolvedLoaderVersion))
            {
                json[LoaderVersionField] = JNode.CreateString(ResolvedLoaderVersion);
            }

            json.Remove("jar");

            VersionInfo merged = VersionInfo.LoadWithChild(Repo.VersionsDir, NewVersionId, json);
            var installer = new GameInstaller(Http, RacingDownloader, Downloader, Repo.GameDir, Settings);
            await installer.InstallLoaderLibrariesAsync(merged, Progress, CancellationToken, Options).ConfigureAwait(false);

            string versionDir = Repo.VersionDir(NewVersionId);
            string jsonPath = Repo.VersionJsonPath(NewVersionId);
            string tempJsonPath = jsonPath + ".mltmp";
            Directory.CreateDirectory(versionDir);
            try
            {
                File.WriteAllText(tempJsonPath, json.Serialize());
                if (File.Exists(jsonPath))
                {
                    File.Replace(tempJsonPath, jsonPath, null);
                }
                else
                {
                    File.Move(tempJsonPath, jsonPath);
                }

                File.WriteAllText(Path.Combine(versionDir, GameRepo.CompletionMarker), string.Empty);
                TryDelete(Path.Combine(versionDir, GameRepo.InstallingMarker));
            }
            catch
            {
                TryDelete(tempJsonPath);
                throw;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
