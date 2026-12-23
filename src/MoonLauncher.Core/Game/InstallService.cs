using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game
{
    public sealed class InstallService : IInstallService
    {
        private readonly GameInstaller _gameInstaller;
        private readonly LoaderInstaller _loaderInstaller;
        private readonly FabricApiInstaller _fabricApiInstaller;
        private readonly GameRepo _repo;
        private readonly Func<string, bool> _recycle;

        public InstallService(
            IHttpClient http,
            RacingDownloader racingDownloader,
            Downloader downloader,
            string gameDir,
            MoonLauncher.Core.Settings.Settings settings,
            Func<string, bool> recycle)
        {
            _gameInstaller = new GameInstaller(http, racingDownloader, downloader, gameDir, settings);
            _loaderInstaller = new LoaderInstaller(http, racingDownloader, downloader, gameDir, settings);
            _fabricApiInstaller = new FabricApiInstaller(http, downloader, gameDir, settings);
            _repo = new GameRepo(gameDir);
            _recycle = recycle;
        }

        public Func<string, bool> IsVersionRunning { get; set; }

        public Task<string> InstallAsync(
            VersionLoader loader,
            string mcVersion,
            string loaderVersion,
            IProgress<InstallProgressInfo> progress,
            CancellationToken cancellationToken,
            Action checkpoint = null)
        {
            return InstallAsync(loader, mcVersion, loaderVersion, null, progress, cancellationToken, checkpoint);
        }

        public async Task<string> InstallAsync(
            VersionLoader loader,
            string mcVersion,
            string loaderVersion,
            string customVersionId,
            IProgress<InstallProgressInfo> progress,
            CancellationToken cancellationToken,
            Action checkpoint = null,
            bool allowExisting = false,
            bool withOptiFine = false)
        {
            string safeCustomId = SanitizeCustomVersionId(customVersionId);
            if (loader != VersionLoader.Vanilla
                && string.Equals(safeCustomId, mcVersion, Platform.PlatformInfo.PathComparison))
            {
                throw new InvalidOperationException(L.Game.LoaderTargetMatchesVanilla);
            }

            if (!allowExisting
                && !string.IsNullOrEmpty(customVersionId)
                && safeCustomId != null
                && Directory.Exists(_repo.VersionDir(safeCustomId)))
            {
                throw new InvalidOperationException(string.Format(L.Game.VersionAlreadyExists, safeCustomId));
            }

            IProgress<InstallProgress> coreProgress = ToCoreProgress(progress);
            if (loader == VersionLoader.Vanilla)
            {
                string targetId = string.IsNullOrEmpty(safeCustomId) ? mcVersion : safeCustomId;
                await _gameInstaller.InstallAsync(mcVersion, targetId, coreProgress, cancellationToken, checkpoint).ConfigureAwait(false);
                _repo.SetInternalDependency(targetId, false);
                return targetId;
            }

            return await _loaderInstaller.InstallAsync(loader, mcVersion, loaderVersion, safeCustomId, coreProgress, cancellationToken, checkpoint, allowExisting, withOptiFine).ConfigureAwait(false);
        }

        public async Task<string> InstallWithOptionsAsync(
            VersionLoader loader,
            string mcVersion,
            string loaderVersion,
            string customVersionId,
            IProgress<InstallProgressInfo> progress,
            CancellationToken cancellationToken,
            Action checkpoint = null,
            bool allowExisting = false,
            LoaderInstallOptions options = null)
        {
            string safeCustomId = SanitizeCustomVersionId(customVersionId);
            if (loader != VersionLoader.Vanilla
                && string.Equals(safeCustomId, mcVersion, Platform.PlatformInfo.PathComparison))
            {
                throw new InvalidOperationException(L.Game.LoaderTargetMatchesVanilla);
            }

            if (!allowExisting
                && !string.IsNullOrEmpty(customVersionId)
                && safeCustomId != null
                && Directory.Exists(_repo.VersionDir(safeCustomId)))
            {
                throw new InvalidOperationException(string.Format(L.Game.VersionAlreadyExists, safeCustomId));
            }

            IProgress<InstallProgress> coreProgress = ToCoreProgress(progress);
            if (loader == VersionLoader.Vanilla && (options == null || !options.WithOptiFine))
            {
                string targetId = string.IsNullOrEmpty(safeCustomId) ? mcVersion : safeCustomId;
                await _gameInstaller.InstallAsync(mcVersion, targetId, coreProgress, cancellationToken, checkpoint).ConfigureAwait(false);
                _repo.SetInternalDependency(targetId, false);
                return targetId;
            }

            return await _loaderInstaller.InstallAsync(loader, mcVersion, loaderVersion, safeCustomId, coreProgress, cancellationToken, checkpoint, allowExisting, options).ConfigureAwait(false);
        }

        public Task<List<LoaderVersionInfo>> ListLoaderVersionDetailsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
        {
            return _loaderInstaller.ListVersionDetailsAsync(loader, mcVersion, cancellationToken);
        }

        public Task InstallModDependencyAsync(string projectId, string mcVersion, string versionId, VersionLoader loader, CancellationToken cancellationToken)
        {
            return _loaderInstaller.InstallModDependencyAsync(projectId, mcVersion, versionId, loader, cancellationToken);
        }

        public void RemoveOptiFineMod(string versionId, VersionLoader loader)
        {
            _loaderInstaller.RemoveOptiFineMod(versionId, loader);
        }

        public Task RepairVersionAsync(string versionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(versionId))
            {
                return Task.CompletedTask;
            }

            GameRepo.ValidateVersionId(versionId);
            VersionInfo info = VersionInfo.Load(_repo.VersionsDir, versionId);
            string versionDir = _repo.VersionDir(versionId);
            bool verifyExistingContent = File.Exists(Path.Combine(versionDir, GameRepo.InstallingMarker))
                || !File.Exists(Path.Combine(versionDir, GameRepo.CompletionMarker));
            if (!verifyExistingContent && info.Chain != null)
            {
                for (int i = 1; i < info.Chain.Count; i++)
                {
                    if (!GameRepo.IsValidVersionId(info.Chain[i]))
                    {
                        continue;
                    }

                    string ancestorDir = _repo.VersionDir(info.Chain[i]);
                    if (File.Exists(Path.Combine(ancestorDir, GameRepo.InstallingMarker))
                        || !File.Exists(Path.Combine(ancestorDir, GameRepo.CompletionMarker)))
                    {
                        verifyExistingContent = true;
                        break;
                    }
                }
            }

            return _gameInstaller.EnsureVersionFilesAsync(info, ToCoreProgress(progress), cancellationToken, verifyExistingContent);
        }

        public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
        {
            return _loaderInstaller.ListVersionsAsync(loader, mcVersion, cancellationToken);
        }

        public Task InstallFabricApiAsync(string mcVersion, string versionId, CancellationToken cancellationToken)
        {
            return _fabricApiInstaller.InstallAsync(mcVersion, versionId, cancellationToken);
        }

        public Task DeleteVersionAsync(string versionId)
        {
            if (string.IsNullOrWhiteSpace(versionId) || Path.GetFileName(versionId) != versionId)
            {
                throw new ArgumentException("Invalid version id", "versionId");
            }

            if (IsVersionOrAncestorRunning(versionId))
            {
                throw new InvalidOperationException(L.Launch.InstanceRunning);
            }

            string root = Path.GetFullPath(_repo.VersionsDir);
            string directory = Path.GetFullPath(_repo.VersionDir(versionId));
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!directory.StartsWith(prefix, Platform.PlatformInfo.PathComparison) || !Directory.Exists(directory))
            {
                return Task.CompletedTask;
            }

            return Task.Run(() =>
            {
                if (_recycle != null)
                {
                    bool recycled = false;
                    try
                    {
                        recycled = _recycle(directory);
                    }
                    catch (Exception)
                    {
                    }

                    if (recycled)
                    {
                        return;
                    }
                }

                Directory.Delete(directory, true);
            });
        }

        public bool IsVersionOrAncestorRunning(string versionId)
        {
            if (IsVersionRunning == null)
            {
                return false;
            }

            foreach (InstalledVersion installed in _repo.ListInstalled())
            {
                if (!IsVersionRunning(installed.Id))
                {
                    continue;
                }

                string current = installed.Id;
                var seen = new HashSet<string>(Platform.PlatformInfo.PathComparer);
                while (GameRepo.IsValidVersionId(current) && seen.Add(current))
                {
                    if (string.Equals(current, versionId, Platform.PlatformInfo.PathComparison))
                    {
                        return true;
                    }

                    string path = _repo.VersionJsonPath(current);
                    if (!File.Exists(path))
                    {
                        break;
                    }

                    Json.JNode json;
                    try
                    {
                        json = Json.JNode.Parse(File.ReadAllText(path));
                    }
                    catch (Exception)
                    {
                        break;
                    }

                    current = JsonFields.String(json, "inheritsFrom");
                }
            }

            return false;
        }

        public static string SanitizeCustomVersionId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            string trimmed = raw.Trim();
            var chars = new char[trimmed.Length];
            int count = 0;
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                chars[count++] = char.IsControl(c) || "<>:\"/\\|?*".IndexOf(c) >= 0 ? '-' : c;
            }

            string cleaned = new string(chars, 0, count).TrimEnd(' ', '.');
            if (cleaned.Length == 0)
            {
                return null;
            }

            return IsReservedFileName(cleaned) ? "_" + cleaned : cleaned;
        }

        private static bool IsReservedFileName(string value)
        {
            int dot = value.IndexOf('.');
            string baseName = (dot < 0 ? value : value.Substring(0, dot)).ToUpperInvariant();
            if (baseName == "CON" || baseName == "PRN" || baseName == "AUX" || baseName == "NUL")
            {
                return true;
            }

            return baseName.Length == 4
                && (baseName.StartsWith("COM", StringComparison.Ordinal) || baseName.StartsWith("LPT", StringComparison.Ordinal))
                && baseName[3] >= '1' && baseName[3] <= '9';
        }

        private static IProgress<InstallProgress> ToCoreProgress(IProgress<InstallProgressInfo> progress)
        {
            if (progress == null)
            {
                return null;
            }

            return new Progress<InstallProgress>(p =>
                progress.Report(new InstallProgressInfo
                {
                    Stage = p.Stage,
                    Ratio = p.Ratio,
                    SpeedBytesPerSecond = p.SpeedBytesPerSecond,
                    ReceivedBytes = p.ReceivedBytes,
                    TotalBytes = p.TotalBytes,
                    SourceName = p.SourceName,
                }));
        }
    }
}
