using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Settings;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.Plugins.L1
{
    internal sealed class PluginHostRuntimeDownloader
    {
        private const long MaximumArchiveBytes = 300L * 1024 * 1024;
        private static readonly SemaphoreSlim DownloadLock = new SemaphoreSlim(1, 1);
        private readonly Settings _settings;
        private readonly string _cacheDirectory;

        public PluginHostRuntimeDownloader(Settings settings, string cacheDirectory = null)
        {
            _settings = settings;
            _cacheDirectory = cacheDirectory ?? PluginHostOptions.RuntimeCacheDirectory;
        }

        public async Task<string> EnsureAvailableAsync(CancellationToken cancellationToken)
        {
            try
            {
                return PluginHostOptions.ResolveDefaultHostPath(_settings);
            }
            catch (FileNotFoundException)
            {
                return await DownloadConfiguredAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task<string> DownloadConfiguredAsync(CancellationToken cancellationToken)
        {
            string url = _settings != null ? _settings.GetString("plugins.pluginHostDownloadUrl", string.Empty) : string.Empty;
            string expectedSha = _settings != null ? _settings.GetString("plugins.pluginHostDownloadSha256", string.Empty) : string.Empty;
            Uri uri;
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(expectedSha)
                || !Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps
                || !IsHexSha256(expectedSha))
            {
                throw MissingRuntime();
            }

            expectedSha = expectedSha.Trim().ToLowerInvariant();
            await DownloadLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            string staging = Path.Combine(_cacheDirectory, ".tmp-" + Guid.NewGuid().ToString("N"));
            string zipPath = staging + ".zip";
            try
            {
                string targetDirectory = Path.Combine(_cacheDirectory, expectedSha.Substring(0, 16));
                string existing = LocateHost(targetDirectory);
                if (existing != null)
                {
                    return existing;
                }

                Directory.CreateDirectory(_cacheDirectory);
                using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
                using (HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    if (response.Content.Headers.ContentLength.HasValue
                        && response.Content.Headers.ContentLength.Value > MaximumArchiveBytes)
                    {
                        throw MissingRuntime();
                    }

                    using (Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[81920];
                        long total = 0;
                        int read;
                        while ((read = await input.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
                        {
                            total += read;
                            if (total > MaximumArchiveBytes)
                            {
                                throw MissingRuntime();
                            }

                            output.Write(buffer, 0, read);
                        }
                    }
                }

                string actualSha;
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(zipPath))
                {
                    actualSha = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
                }

                if (!string.Equals(actualSha, expectedSha, StringComparison.Ordinal))
                {
                    throw MissingRuntime();
                }

                new ArchiveUpdateExtractor().Extract(zipPath, staging, "zip");
                string extractedHost = LocateHost(staging);
                if (extractedHost == null)
                {
                    throw MissingRuntime();
                }

                string relativeHost = extractedHost.Substring(staging.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (Directory.Exists(targetDirectory))
                {
                    Directory.Delete(targetDirectory, true);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(targetDirectory));
                Directory.Move(staging, targetDirectory);
                return Path.Combine(targetDirectory, relativeHost);
            }
            catch (InvalidOperationException ex) when (ex.Message == MissingRuntime().Message)
            {
                throw;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new InvalidOperationException(MissingRuntime().Message, ex);
            }
            finally
            {
                DownloadLock.Release();
                TryDelete(zipPath);
                TryDeleteDirectory(staging);
            }
        }

        private static InvalidOperationException MissingRuntime()
        {
            return new InvalidOperationException(MoonLauncher.Core.Localization.L.Widgets.ErrorRuntimeMissing);
        }

        private static string LocateHost(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                return null;
            }

            string direct = Path.Combine(root, "MoonLauncher.PluginHost.dll");
            if (File.Exists(direct))
            {
                return direct;
            }

            string[] matches = Directory.GetFiles(root, "MoonLauncher.PluginHost.dll", SearchOption.AllDirectories);
            return matches.Length == 0 ? null : matches.OrderBy(p => p.Length).First();
        }

        private static bool IsHexSha256(string value)
        {
            string trimmed = value.Trim();
            if (trimmed.Length != 64)
            {
                return false;
            }

            foreach (char c in trimmed)
            {
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex)
                {
                    return false;
                }
            }

            return true;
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
            catch
            {
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }
    }
}
