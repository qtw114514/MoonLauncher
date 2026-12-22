using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Game
{
    // authlib-injector：外置登录进游戏用的 javaagent。官方站国内不稳，BMCLAPI 镜像优先、官方源兜底；
    // 两处的 artifact/latest.json 内容一致（BMCLAPI 是全站镜像），download_url 各指各的域
    public sealed class AuthlibInjector
    {
        private const string OfficialBase = "https://authlib-injector.yushi.moe/artifact/";

        private readonly IHttpClient _http;
        private readonly Downloader _downloader;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly string _directory;
        private readonly object _gate = new object();
        private string _jarPath;

        public AuthlibInjector(IHttpClient http, Downloader downloader, string gameDir, MoonLauncher.Core.Settings.Settings settings = null)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            if (downloader == null)
            {
                throw new ArgumentNullException("downloader");
            }

            if (string.IsNullOrEmpty(gameDir))
            {
                throw new ArgumentNullException("gameDir");
            }

            _http = http;
            _downloader = downloader;
            _settings = settings;
            _directory = Path.Combine(gameDir, "authlib-injector");
        }

        // 启动参数拼装是同步的，只能读这个结果；未下载过为 null
        public string ExistingJarPath
        {
            get
            {
                string path;
                lock (_gate)
                {
                    path = _jarPath;
                }

                if (path == null)
                {
                    path = FindCachedJar();
                }

                return path != null && File.Exists(path) ? path : null;
            }
        }

        public async Task<string> EnsureJarAsync(CancellationToken cancellationToken)
        {
            JNode latest;
            try
            {
                latest = await FetchLatestAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 版本清单拉不到时用手头已有的 jar，不能因为查不到新版就不让进游戏
                string cached = ExistingJarPath;
                if (cached != null)
                {
                    Log.Warn("authlib-injector version check failed, using cached jar: " + ex.Message);
                    return cached;
                }

                throw new IOException(string.Format(L.Accounts.Yggdrasil.AuthlibFailed, ex.Message), ex);
            }

            string version = JsonFields.String(latest, "version");
            long buildNumber = JsonFields.Long(latest, "build_number", -1);
            string sha256 = JsonFields.String(JsonFields.Nav(latest, "checksums"), "sha256");
            if (!IsValidVersion(version) || buildNumber < 0)
            {
                throw new IOException(string.Format(L.Accounts.Yggdrasil.AuthlibFailed, "latest.json missing or invalid version"));
            }

            if (!IsHexSha256(sha256))
            {
                throw new IOException(string.Format(L.Accounts.Yggdrasil.AuthlibFailed, "latest.json missing or invalid sha256"));
            }

            string path = Path.Combine(_directory, "authlib-injector-" + version + ".jar");
            if (!MatchesSha256(path, sha256))
            {
                string fileName = "authlib-injector-" + version + ".jar";
                var item = new DownloadItem { LocalPath = path };
                var mirrors = new MirrorRules(_settings);
                foreach (string url in mirrors.Expand(OfficialBase + buildNumber + "/" + fileName))
                {
                    item.Urls.Add(url);
                }

                try
                {
                    await _downloader.RunAsync(new[] { item }, GameDownloadOptions.Create(_settings), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    throw new IOException(string.Format(L.Accounts.Yggdrasil.AuthlibFailed, ex.Message), ex);
                }

                if (!MatchesSha256(path, sha256))
                {
                    TryDelete(path);
                    throw new IOException(string.Format(L.Accounts.Yggdrasil.AuthlibFailed, "sha256 mismatch"));
                }

                DeleteOtherVersions(path);
            }

            lock (_gate)
            {
                _jarPath = path;
            }

            return path;
        }

        private async Task<JNode> FetchLatestAsync(CancellationToken cancellationToken)
        {
            Exception lastError = null;
            var mirrors = new MirrorRules(_settings);
            foreach (string url in mirrors.Expand(OfficialBase + "latest.json"))
            {
                try
                {
                    return await _http.GetJsonAsync(url, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    Log.Warn("authlib-injector latest.json failed: " + url + " " + ex.Message);
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        private string FindCachedJar()
        {
            try
            {
                if (!Directory.Exists(_directory))
                {
                    return null;
                }

                string[] jars = Directory.GetFiles(_directory, "authlib-injector-*.jar");
                return jars.Length == 0 ? null : jars[jars.Length - 1];
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool MatchesSha256(string path, string sha256)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return false;
                }

                if (!IsHexSha256(sha256))
                {
                    return false;
                }

                using (var sha = SHA256.Create())
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, true))
                {
                    byte[] hash = sha.ComputeHash(stream);
                    var builder = new StringBuilder(hash.Length * 2);
                    foreach (byte b in hash)
                    {
                        builder.Append(b.ToString("x2"));
                    }

                    return string.Equals(builder.ToString(), sha256, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool IsValidVersion(string version)
        {
            return !string.IsNullOrEmpty(version)
                && version.IndexOf('/') < 0
                && version.IndexOf('\\') < 0
                && version.IndexOf(':') < 0
                && version.IndexOf("..", StringComparison.Ordinal) < 0;
        }

        private static bool IsHexSha256(string sha256)
        {
            if (sha256 == null || sha256.Length != 64)
            {
                return false;
            }

            for (int i = 0; i < sha256.Length; i++)
            {
                char c = sha256[i];
                if ((c < '0' || c > '9') && (c < 'a' || c > 'f') && (c < 'A' || c > 'F'))
                {
                    return false;
                }
            }

            return true;
        }

        private void DeleteOtherVersions(string keepPath)
        {
            try
            {
                foreach (string jar in Directory.GetFiles(_directory, "authlib-injector-*.jar"))
                {
                    if (!string.Equals(jar, keepPath, StringComparison.OrdinalIgnoreCase))
                    {
                        TryDelete(jar);
                    }
                }
            }
            catch (Exception)
            {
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
            catch
            {
            }
        }
    }
}
