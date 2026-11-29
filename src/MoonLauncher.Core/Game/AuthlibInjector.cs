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
        private const string BmclapiBase = "https://bmclapi2.bangbang93.com/mirrors/authlib-injector/artifact/";
        private const string OfficialBase = "https://authlib-injector.yushi.moe/artifact/";

        private readonly IHttpClient _http;
        private readonly Downloader _downloader;
        private readonly string _directory;
        private readonly object _gate = new object();
        private string _jarPath;

        public AuthlibInjector(IHttpClient http, Downloader downloader, string gameDir)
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
            if (string.IsNullOrEmpty(version) || buildNumber < 0)
            {
                throw new IOException(string.Format(L.Accounts.Yggdrasil.AuthlibFailed, "latest.json missing version"));
            }

            string path = Path.Combine(_directory, "authlib-injector-" + version + ".jar");
            if (!MatchesSha256(path, sha256))
            {
                string fileName = "authlib-injector-" + version + ".jar";
                var item = new DownloadItem { LocalPath = path };
                item.Urls.Add(BmclapiBase + buildNumber + "/" + fileName);
                item.Urls.Add(OfficialBase + buildNumber + "/" + fileName);
                try
                {
                    await _downloader.RunAsync(new[] { item }, null, cancellationToken).ConfigureAwait(false);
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
            try
            {
                return await _http.GetJsonAsync(BmclapiBase + "latest.json").ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException && cancellationToken.IsCancellationRequested))
            {
                Log.Warn("bmclapi authlib-injector latest.json failed, trying official: " + ex.Message);
                return await _http.GetJsonAsync(OfficialBase + "latest.json").ConfigureAwait(false);
            }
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

                if (string.IsNullOrEmpty(sha256))
                {
                    return new FileInfo(path).Length > 0;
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
