using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Updates
{
    public sealed class UpdateDownloader
    {
        private readonly IHttpClient _http;

        public UpdateDownloader(IHttpClient http)
        {
            _http = http;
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
                    await _http.DownloadFileAsync(artifact.Urls[i], temp, progress, cancellationToken).ConfigureAwait(false);
                    VerifyFile(temp, artifact.Size, artifact.Sha256);
                    if (File.Exists(fullPath)) File.Delete(fullPath);
                    File.Move(temp, fullPath);
                    return fullPath;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    TryDelete(temp);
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
