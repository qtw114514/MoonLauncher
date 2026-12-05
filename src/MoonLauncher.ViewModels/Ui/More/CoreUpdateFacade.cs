using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Updates;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Ui.More
{
    public sealed class CoreUpdateFacade : IUpdateFacade
    {
        public const string DefaultSource = "https://github.com/qtw114514/MoonLauncher/releases/latest/download/feed.json";
        public const string StableChannel = "stable";

        private static readonly SemaphoreSlim ApplyGate = new SemaphoreSlim(1, 1);
        private readonly IHttpClient _http;
        private readonly CoreSettings _settings;
        private readonly string _dataDirectory;
        private readonly string _currentVersion;
        private readonly UpdateIdentity _identity;
        private readonly Action _requestShutdown;

        public CoreUpdateFacade(
            IHttpClient http,
            CoreSettings settings,
            string dataDirectory,
            string currentVersion,
            UpdateIdentity identity,
            Action requestShutdown)
        {
            if (http == null) throw new ArgumentNullException("http");
            if (settings == null) throw new ArgumentNullException("settings");
            if (identity == null) throw new ArgumentNullException("identity");
            _http = http;
            _settings = settings;
            _dataDirectory = Path.GetFullPath(dataDirectory);
            _currentVersion = currentVersion;
            _identity = identity;
            _requestShutdown = requestShutdown;
            var ignored = Task.Run(() => UpdateCleanup.Sweep(CurrentExecutablePath(), _dataDirectory));
        }

        public static string CurrentVersionText
        {
            get
            {
                Version version = typeof(CoreUpdateFacade).GetTypeInfo().Assembly.GetName().Version;
                return string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}", version.Major, version.Minor, version.Build);
            }
        }

        public static UpdateIdentity DetectIdentity(string ui)
        {
            string os = PlatformInfo.IsWindows ? "windows" : PlatformInfo.IsMac ? "macos" : "linux";
            return new UpdateIdentity(os, PlatformInfo.Arch, ui);
        }

        public static string TrustedKeysFile(string dataDirectory)
        {
            return Path.Combine(dataDirectory, "updates", "trusted-keys.json");
        }

        public static string RevisionsFile(string dataDirectory)
        {
            return Path.Combine(dataDirectory, "updates", "revisions.json");
        }

        public static IList<string> ResolveSources(string configured)
        {
            var sources = new List<string>();
            if (!string.IsNullOrWhiteSpace(configured))
            {
                string[] parts = configured.Split(new[] { ';', ',', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string source = parts[i].Trim();
                    if (source.Length != 0 && !sources.Contains(source))
                    {
                        sources.Add(source);
                    }
                }
            }

            if (sources.Count == 0)
            {
                sources.Add(DefaultSource);
            }

            return sources;
        }

        public Task<UpdateCheckResult> CheckForUpdateAsync()
        {
            return CheckForUpdateAsync(CancellationToken.None);
        }

        public Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken)
        {
            var revisions = new UpdateRevisionStore(RevisionsFile(_dataDirectory));
            return CreateChecker(revisions).CheckAsync(
                ResolveSources(_settings.GetString("updates.sources", string.Empty)),
                StableChannel,
                _identity,
                _currentVersion,
                cancellationToken);
        }

        public async Task<bool> DownloadAndApplyAsync(UpdateCheckResult result, IProgress<double> progress, CancellationToken cancellationToken)
        {
            if (result == null || result.Artifact == null)
            {
                return false;
            }

            await ApplyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var revisions = new UpdateRevisionStore(RevisionsFile(_dataDirectory));
                var checker = CreateChecker(revisions);
                string destination = Path.Combine(_dataDirectory, "updates", "download", PackageFileName(result.Artifact.Package));
                string package = await checker.DownloadAndCommitAsync(
                    result,
                    destination,
                    revisions,
                    WrapProgress(progress, result.Artifact.Size),
                    cancellationToken).ConfigureAwait(false);

                var stager = new SelfUpdateStager();
                SelfUpdatePlan plan = stager.Prepare(
                    package,
                    CurrentExecutablePath(),
                    result.Artifact.Package,
                    Process.GetCurrentProcess().Id,
                    ApplicationArguments());
                stager.Launch(plan);
                if (_requestShutdown != null)
                {
                    _requestShutdown();
                }

                return true;
            }
            finally
            {
                ApplyGate.Release();
            }
        }

        private UpdateChecker CreateChecker(UpdateRevisionStore revisions)
        {
            return new UpdateChecker(_http, new Downloader(_http, _settings), CreateKeyStore(), revisions);
        }

        private ITrustedKeyStore CreateKeyStore()
        {
            return new TrustedKeyStore(TrustedKeysFile(_dataDirectory), BuiltinUpdateKeys.Keys);
        }

        private static string PackageFileName(string package)
        {
            return package == "tar.gz" ? "update.tar.gz" : "update." + package;
        }

        private static string CurrentExecutablePath()
        {
            using (Process process = Process.GetCurrentProcess())
            {
                return process.MainModule.FileName;
            }
        }

        private static string[] ApplicationArguments()
        {
            string[] args = Environment.GetCommandLineArgs();
            var rest = new string[args.Length - 1];
            Array.Copy(args, 1, rest, 0, rest.Length);
            return rest;
        }

        private static IProgress<long> WrapProgress(IProgress<double> progress, long totalSize)
        {
            if (progress == null)
            {
                return null;
            }

            return new Progress<long>(downloaded =>
            {
                double fraction = totalSize > 0 ? (double)downloaded / totalSize : 0.0;
                progress.Report(Math.Min(1.0, fraction));
            });
        }
    }
}
