using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.Core.Game
{
    internal sealed class ZuluJavaDownloader
    {
        internal const string ApiBase = "https://api.azul.com/metadata/v1/zulu/packages/";
        internal const string CompletionMarker = ".moonlauncher-zulu-complete";

        private readonly IHttpClient _http;
        private readonly Downloader _downloader;
        private readonly Settings.Settings _settings;
        private readonly string _javaRoot;

        public ZuluJavaDownloader(IHttpClient http, Downloader downloader, Settings.Settings settings, string javaRoot)
        {
            _http = http;
            _downloader = downloader;
            _settings = settings;
            _javaRoot = Path.GetFullPath(javaRoot);
        }

        internal static string BuildListUrl(int major)
        {
            string os = PlatformInfo.IsWindows ? "windows" : (PlatformInfo.IsMac ? "macos" : "linux");
            string arch = PlatformInfo.Arch == "arm64" ? "arm64" : (PlatformInfo.Is64Bit ? "x64" : "x86");
            return ApiBase + "?os=" + os
                + "&arch=" + arch
                + "&java_version=" + major
                + "&archive_type=zip&java_package_type=jdk&javafx_bundled=false&crac_supported=false"
                + "&release_status=ga&availability_types=ca&page=1&page_size=1";
        }

        public async Task<string> DownloadAsync(
            int major,
            IProgress<string> stageProgress,
            IProgress<DownloadProgress> downloadProgress,
            Action checkpoint,
            CancellationToken cancellationToken)
        {
            if (major <= 0)
            {
                throw new ArgumentOutOfRangeException("major");
            }

            if (stageProgress != null)
            {
                stageProgress.Report(L.Game.JavaStageIndex);
            }

            JNode list = await _http.GetJsonAsync(BuildListUrl(major), cancellationToken).ConfigureAwait(false);
            JNode first = list != null && list.Type == JNodeType.Array && list.Count > 0 ? list.Get(0) : null;
            string uuid = JsonFields.String(first, "package_uuid");
            if (string.IsNullOrEmpty(uuid))
            {
                throw new InvalidDataException("no zulu package for java " + major);
            }

            JNode detail = await _http.GetJsonAsync(ApiBase + uuid + "/", cancellationToken).ConfigureAwait(false);
            string url = JsonFields.String(detail, "download_url");
            string sha256 = JsonFields.String(detail, "sha256_hash");
            long size = JsonFields.Long(detail, "size", -1);
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(sha256))
            {
                throw new InvalidDataException("zulu package metadata incomplete");
            }

            if (stageProgress != null)
            {
                stageProgress.Report(L.Game.JavaStageDownload);
            }

            Directory.CreateDirectory(_javaRoot);
            string tempZip = Path.Combine(_javaRoot, ".zulu-" + major + "-" + Guid.NewGuid().ToString("N") + ".zip");
            string runtimeDir = Path.Combine(_javaRoot, "zulu-" + major);
            string stagingDir = runtimeDir + ".mltmp";
            try
            {
                var item = new DownloadItem { LocalPath = tempZip, Size = size, UseMirror = false };
                item.Urls.Add(url);
                DownloadOptions options = GameDownloadOptions.Create(_settings);
                options.Checkpoint = checkpoint;
                Downloader downloader = _downloader.CreateIsolated();
                Action<DownloadProgress> forward = downloadProgress == null ? (Action<DownloadProgress>)null : downloadProgress.Report;
                if (forward != null)
                {
                    downloader.ProgressChanged += forward;
                }

                try
                {
                    await downloader.RunAsync(new System.Collections.Generic.List<DownloadItem> { item }, options, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    if (forward != null)
                    {
                        downloader.ProgressChanged -= forward;
                    }
                }

                UpdateDownloader.VerifyFile(tempZip, size, sha256);

                if (Directory.Exists(stagingDir))
                {
                    Directory.Delete(stagingDir, true);
                }

                Directory.CreateDirectory(stagingDir);
                using (var stream = new FileStream(tempZip, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    JavaRuntime.ExtractZip(stream, stagingDir);
                }

                string executable = JavaRuntime.FindExecutable(stagingDir);
                if (executable == null)
                {
                    throw new InvalidDataException("zulu archive has no java executable");
                }

                if (!PlatformInfo.IsWindows)
                {
                    string binDir = Path.GetDirectoryName(executable);
                    foreach (string file in Directory.GetFiles(binDir))
                    {
                        PlatformInfo.SetExecutable(file);
                    }
                }

                File.WriteAllText(Path.Combine(stagingDir, CompletionMarker), "ok");
                if (Directory.Exists(runtimeDir))
                {
                    Directory.Delete(runtimeDir, true);
                }

                Directory.Move(stagingDir, runtimeDir);
                string relative = executable.Substring(stagingDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return Path.Combine(runtimeDir, relative);
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch (Exception) { }
                try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true); } catch (Exception) { }
            }
        }

        public string FindReusableExecutable(int major)
        {
            string runtimeDir = Path.Combine(_javaRoot, "zulu-" + major);
            if (!File.Exists(Path.Combine(runtimeDir, CompletionMarker)))
            {
                return null;
            }

            return JavaRuntime.FindExecutable(runtimeDir);
        }
    }
}
