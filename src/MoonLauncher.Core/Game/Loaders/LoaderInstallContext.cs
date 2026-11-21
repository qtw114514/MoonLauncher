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
    // 一次加载器安装的共享输入；NewVersionId 允许实现解析出最新版本后再定
    internal sealed class LoaderInstallContext
    {
        public LoaderInstallContext(
            IHttpClient http,
            RacingDownloader downloader,
            MoonLauncher.Core.Settings.Settings settings,
            GameRepo repo,
            string mcVersion,
            string loaderVersion,
            IProgress<InstallProgress> progress,
            CancellationToken cancellationToken)
        {
            Http = http;
            Downloader = downloader;
            Settings = settings;
            Repo = repo;
            McVersion = mcVersion;
            LoaderVersion = loaderVersion;
            Progress = progress;
            CancellationToken = cancellationToken;
            ProcessorRunner = new JavaProcessorRunner();
        }

        internal IProcessorRunner ProcessorRunner { get; set; }

        public IHttpClient Http { get; private set; }

        public RacingDownloader Downloader { get; private set; }

        public MoonLauncher.Core.Settings.Settings Settings { get; private set; }

        public GameRepo Repo { get; private set; }

        public string McVersion { get; private set; }

        // null = 装最新
        public string LoaderVersion { get; set; }

        public string NewVersionId { get; set; }

        public IProgress<InstallProgress> Progress { get; private set; }

        public CancellationToken CancellationToken { get; private set; }

        public async Task<string> GetStringFirstWorkingAsync(IList<string> urls)
        {
            Exception lastError = null;
            foreach (string url in urls)
            {
                CancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return await Http.GetStringAsync(url).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        public async Task<JNode> GetJsonFirstWorkingAsync(IList<string> urls)
        {
            return JNode.Parse(await GetStringFirstWorkingAsync(urls).ConfigureAwait(false));
        }

        public void Report(string stage, double ratio)
        {
            if (Progress != null)
            {
                Progress.Report(new InstallProgress { Stage = stage, Ratio = ratio });
            }
        }

        // 有校验值才校验；sha1 与 size 都缺省时（官网直链没有副车）拿到即算数
        public async Task DownloadFileAsync(RemoteFile file)
        {
            if (FileHash.Matches(file.LocalPath, file.Sha1, file.Size))
            {
                return;
            }

            // 本地已有且无从校验：旧版 Forge universal 这类文件由安装器落盘，不重复下载
            if (File.Exists(file.LocalPath) && string.IsNullOrEmpty(file.Sha1) && file.Size < 0)
            {
                return;
            }

            if (file.Urls.Count == 0)
            {
                throw new IOException(L.Game.NoDownloadSource + " (" + Path.GetFileName(file.LocalPath) + ")");
            }

            if (!string.IsNullOrEmpty(file.Sha1) || file.Size >= 0)
            {
                await Downloader.DownloadAsync(file.Urls, file.LocalPath, file.Sha1, file.Size, null, CancellationToken).ConfigureAwait(false);
            }
            else
            {
                await Downloader.DownloadAsync(file.Urls, file.LocalPath, null, CancellationToken).ConfigureAwait(false);
            }
        }

        // 定稿 version json（id / inheritsFrom）并写盘，随后拉取合并继承链后的 libraries
        public async Task WriteVersionJsonAsync(JNode json)
        {
            json["id"] = JNode.CreateString(NewVersionId);
            json["inheritsFrom"] = JNode.CreateString(McVersion);
            json.Remove("jar");
            string versionDir = Repo.VersionDir(NewVersionId);
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Repo.VersionJsonPath(NewVersionId), json.Serialize());

            VersionInfo merged = VersionInfo.Load(Repo.VersionsDir, NewVersionId);
            var installer = new GameInstaller(Http, Downloader, Repo.GameDir, Settings);
            await installer.InstallLoaderLibrariesAsync(merged, Progress, CancellationToken).ConfigureAwait(false);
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
