using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using SettingsStore = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Updates
{
    public sealed class UpdateDownloader
    {
        private static readonly TimeSpan PackageSlowWindow = TimeSpan.FromSeconds(30);
        private const long PackageSlowMinBytes = 16L * 1024;

        private readonly Downloader _downloader;

        public UpdateDownloader(Downloader downloader)
        {
            if (downloader == null) throw new ArgumentNullException("downloader");
            _downloader = downloader;
        }

        public static Downloader CreateDownloader(IHttpClient http, SettingsStore settings)
        {
            return new Downloader(http, settings, PackageSlowWindow, PackageSlowMinBytes);
        }

        public async Task<string> DownloadAsync(
            UpdateArtifact artifact,
            string destinationPath,
            IProgress<long> progress,
            CancellationToken cancellationToken)
        {
            if (artifact == null) throw new ArgumentNullException("artifact");
            string fullPath = Path.GetFullPath(destinationPath);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            Exception lastError = null;
            for (int i = 0; i < artifact.Urls.Count; i++)
            {
                string temp = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await DownloadOneAsync(artifact, artifact.Urls[i], temp, progress, cancellationToken).ConfigureAwait(false);
                    VerifyFile(temp, artifact.Size, artifact.Sha256);
                    if (File.Exists(fullPath)) File.Delete(fullPath);
                    File.Move(temp, fullPath);
                    return fullPath;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    TryDelete(temp);
                    TryDelete(temp + ".mltmp");
                    TryDelete(temp + ".mltmp.seg");
                    if (cancellationToken.IsCancellationRequested) throw;
                }
            }

            throw new InvalidDataException(L.Updates.DownloadValidationFailed, lastError);
        }

        public static void VerifyFile(string path, long expectedSize, string expectedSha256)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length != expectedSize) throw new InvalidDataException(L.Updates.SizeMismatch);
                using (var sha = SHA256.Create())
                {
                    string actual = FeedSignature.Hex(sha.ComputeHash(stream));
                    if (!string.Equals(actual, expectedSha256, StringComparison.Ordinal))
                    {
                        throw new InvalidDataException(L.Updates.HashMismatch);
                    }
                }
            }
        }

        // 更新地址来自签名清单，UseMirror=false 不做镜像展开；SHA-256 由外层 VerifyFile 把关
        private async Task DownloadOneAsync(UpdateArtifact artifact, string url, string temp, IProgress<long> progress, CancellationToken cancellationToken)
        {
            var item = new DownloadItem
            {
                LocalPath = temp,
                Size = artifact.Size,
                UseMirror = false,
            };
            item.Urls.Add(url);

            Action<DownloadProgress> forward = progress == null
                ? (Action<DownloadProgress>)null
                : p => progress.Report(p.ReceivedBytes);
            if (forward != null)
            {
                _downloader.ProgressChanged += forward;
            }

            try
            {
                await _downloader.DownloadFileAsync(item, null, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (forward != null)
                {
                    _downloader.ProgressChanged -= forward;
                }
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }
    }
}
