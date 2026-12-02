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
        // 写在版本 json 里的 loader 产品版本字段：FML 库版本与 NeoForge 产品版本是两套编号，
        // 整合包导入的版本比对只认这个产品版本
        internal const string LoaderVersionField = "moonlauncher:loaderVersion";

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
        }

        internal IProcessorRunner ProcessorRunner { get; set; }

        internal DownloadOptions Options { get; private set; }

        public IHttpClient Http { get; private set; }

        // 元数据竞速用
        public RacingDownloader RacingDownloader { get; private set; }

        public Downloader Downloader { get; private set; }

        public MoonLauncher.Core.Settings.Settings Settings { get; private set; }

        public GameRepo Repo { get; private set; }

        public string McVersion { get; private set; }

        // null = 装最新
        public string LoaderVersion { get; set; }

        public string NewVersionId { get; set; }

        // 安装器解析出的产品版本（裸号），随版本 json 落盘
        public string ResolvedLoaderVersion { get; set; }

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
                    return await Http.GetStringAsync(url, CancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (CancellationToken.IsCancellationRequested)
                {
                    throw;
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
            Exception lastError = null;
            foreach (string url in urls)
            {
                CancellationToken.ThrowIfCancellationRequested();
                try
                {
                    string text = await Http.GetStringAsync(url, CancellationToken).ConfigureAwait(false);
                    return JNode.Parse(text);
                }
                catch (OperationCanceledException) when (CancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        public void Report(string stage, double ratio)
        {
            if (Progress != null)
            {
                Progress.Report(new InstallProgress { Stage = stage, Ratio = ratio });
            }
        }

        // IsValid(false) 与旧跳过语义等价：有校验值才校验；sha1 与 size 都缺省时（官网直链没有副车）拿到即算数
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

        // 定稿 version json（id / inheritsFrom）并写盘，随后拉取合并继承链后的 libraries
        public async Task WriteVersionJsonAsync(JNode json)
        {
            json["id"] = JNode.CreateString(NewVersionId);
            json["inheritsFrom"] = JNode.CreateString(McVersion);
            if (!string.IsNullOrEmpty(ResolvedLoaderVersion))
            {
                json[LoaderVersionField] = JNode.CreateString(ResolvedLoaderVersion);
            }

            json.Remove("jar");
            string versionDir = Repo.VersionDir(NewVersionId);
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Repo.VersionJsonPath(NewVersionId), json.Serialize());

            VersionInfo merged = VersionInfo.Load(Repo.VersionsDir, NewVersionId);
            var installer = new GameInstaller(Http, RacingDownloader, Downloader, Repo.GameDir, Settings);
            await installer.InstallLoaderLibrariesAsync(merged, Progress, CancellationToken, Options).ConfigureAwait(false);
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
