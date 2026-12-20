using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Updates
{
    public sealed class DirectoryUpdateStager
    {
        public int StartupConfirmSeconds { get; set; } = UpdateCleanup.DefaultStartupConfirmSeconds;
        public string LogPath { get; set; }
        public string RevisionsPath { get; set; }
        public string Channel { get; set; }
        public long Revision { get; set; }

        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments)
        {
            return Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments, null, -1);
        }

        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments,
            string expectedSha256,
            long expectedSize)
        {
            SelfUpdateStager.EnsureNotDevelopmentHost(currentExecutable);
            string current = Path.GetFullPath(currentExecutable);
            string container = ReplacesWholeDirectory ? FindTargetDirectory(currentExecutable) : current;
            string staging = Path.Combine(
                Path.GetDirectoryName(container),
                UpdateCleanup.StagingPrefix + Guid.NewGuid().ToString("N"));
            return Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments, staging, expectedSha256, expectedSize);
        }

        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments,
            string stagingDirectory)
        {
            return Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments, stagingDirectory, null, -1);
        }

        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments,
            string stagingDirectory,
            string expectedSha256,
            long expectedSize)
        {
            if (package != "zip" && package != "tar.gz") throw new NotSupportedException(L.Updates.UnsupportedArchive);
            if (!File.Exists(downloadedPackage)) throw new FileNotFoundException("downloaded package not found", downloadedPackage);
            if (!File.Exists(currentExecutable)) throw new FileNotFoundException("current executable not found", currentExecutable);
            if (parentProcessId <= 0) throw new ArgumentOutOfRangeException("parentProcessId");
            SelfUpdateStager.EnsureNotDevelopmentHost(currentExecutable);

            string staging = Path.GetFullPath(stagingDirectory);
            string current = Path.GetFullPath(currentExecutable);
            string fullPackage = Path.GetFullPath(downloadedPackage);
            bool wholeDirectory = ReplacesWholeDirectory;
            string target = wholeDirectory ? FindTargetDirectory(currentExecutable) : current;
            RequireSameParent(staging, target);
            if (Directory.Exists(staging) || File.Exists(staging)) throw new IOException(L.Updates.StagingExists);
            Directory.CreateDirectory(staging);
            PlatformInfo.RestrictToCurrentUser(staging);

            try
            {
                string extracted = Path.Combine(staging, "extracted");
                new ArchiveUpdateExtractor().Extract(fullPackage, extracted, package);
                if (!wholeDirectory)
                {
                    return PrepareFileSwap(fullPackage, current, extracted, staging, parentProcessId, applicationArguments, expectedSha256, expectedSize);
                }

                string payload = FindPayload(extracted, current, target);
                string previous = Path.Combine(staging, "previous");
                CopyDirectory(target, previous, path => SelfUpdateApplier.IsPreservedMacDataPath(target, path));

                string relativeExecutable = Relative(target, current);
                string stagedExecutable = Path.Combine(payload, relativeExecutable);
                string launch = Path.Combine(target, relativeExecutable);
                PlatformInfo.SetExecutable(stagedExecutable);
                string token = SelfUpdateStager.WriteUpdateToken(staging);

                var request = new SelfUpdateRequest
                {
                    Mode = SelfUpdateApplier.ModeDirectory,
                    SourcePath = payload,
                    TargetPath = target,
                    BackupPath = previous,
                    LaunchExecutable = launch,
                    StagingDirectory = staging,
                    PackagePath = fullPackage,
                    Token = token,
                    PackageSha256 = expectedSha256,
                    PackageSize = expectedSize,
                    ParentProcessId = parentProcessId,
                    ConfirmSeconds = StartupConfirmSeconds,
                    LogPath = LogPath,
                    RevisionsPath = RevisionsPath,
                    Channel = Channel,
                    Revision = Revision,
                    ApplicationArguments = applicationArguments ?? new string[0],
                };

                return new SelfUpdatePlan
                {
                    FileName = stagedExecutable,
                    Arguments = SelfUpdateApplier.BuildArguments(request),
                    StagingDirectory = staging,
                    WorkingDirectory = Path.GetDirectoryName(target),
                };
            }
            catch
            {
                TryDelete(staging);
                throw;
            }
        }

        private static bool ReplacesWholeDirectory
        {
            get { return PlatformInfo.IsMac; }
        }

        private SelfUpdatePlan PrepareFileSwap(
            string downloadedPackage,
            string current,
            string extracted,
            string staging,
            int parentProcessId,
            string[] applicationArguments,
            string expectedSha256,
            long expectedSize)
        {
            string payload = FindPayloadExecutable(extracted, current);
            PlatformInfo.SetExecutable(payload);
            string previous = Path.Combine(staging, "previous");
            File.Copy(current, previous);
            string token = SelfUpdateStager.WriteUpdateToken(staging);

            var request = new SelfUpdateRequest
            {
                Mode = SelfUpdateApplier.ModeFile,
                SourcePath = payload,
                TargetPath = current,
                BackupPath = previous,
                LaunchExecutable = current,
                StagingDirectory = staging,
                PackagePath = downloadedPackage,
                Token = token,
                PackageSha256 = expectedSha256,
                PackageSize = expectedSize,
                ParentProcessId = parentProcessId,
                ConfirmSeconds = StartupConfirmSeconds,
                LogPath = LogPath,
                RevisionsPath = RevisionsPath,
                Channel = Channel,
                Revision = Revision,
                ApplicationArguments = applicationArguments ?? new string[0],
            };

            return new SelfUpdatePlan
            {
                FileName = payload,
                Arguments = SelfUpdateApplier.BuildArguments(request),
                StagingDirectory = staging,
                WorkingDirectory = Path.GetDirectoryName(current),
            };
        }

        private static string FindPayloadExecutable(string extracted, string currentExecutable)
        {
            string fileName = Path.GetFileName(currentExecutable);
            string[] files = Directory.GetFiles(extracted, "*", SearchOption.AllDirectories);
            string match = null;
            for (int i = 0; i < files.Length; i++)
            {
                if (!string.Equals(Path.GetFileName(files[i]), fileName, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null) throw new InvalidDataException(L.Updates.PayloadExecutableMismatch);
                match = files[i];
            }

            if (match == null) throw new InvalidDataException(L.Updates.PayloadExecutableMismatch);
            return match;
        }

        public static void SwapWithRollback(string updateDirectory, string targetDirectory, string backupDirectory, string retiredDirectory)
        {
            bool movedOld = false;
            try
            {
                Directory.Move(targetDirectory, retiredDirectory);
                movedOld = true;
                Directory.Move(updateDirectory, targetDirectory);
            }
            catch
            {
                if (movedOld)
                {
                    if (Directory.Exists(targetDirectory)) Directory.Delete(targetDirectory, true);
                    if (Directory.Exists(retiredDirectory)) Directory.Move(retiredDirectory, targetDirectory);
                    else CopyDirectory(backupDirectory, targetDirectory);
                }
                else if (!Directory.Exists(targetDirectory))
                {
                    CopyDirectory(backupDirectory, targetDirectory);
                }

                throw;
            }
        }

        public static void CopyDirectory(string source, string destination)
        {
            CopyDirectory(source, destination, null);
        }

        public static void CopyDirectory(string source, string destination, Func<string, bool> skipPath)
        {
            string fullSource = Path.GetFullPath(source);
            if (!Directory.Exists(fullSource)) throw new DirectoryNotFoundException(source);
            if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException(L.Updates.StagingExists);
            Directory.CreateDirectory(destination);
            CopyDirectoryContents(fullSource, destination, skipPath);
        }

        private static void CopyDirectoryContents(string source, string destination, Func<string, bool> skipPath)
        {
            string[] files = Directory.GetFiles(source);
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                if (skipPath != null && skipPath(file))
                {
                    continue;
                }

                RejectReparsePoint(file);
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            }

            string[] directories = Directory.GetDirectories(source);
            for (int i = 0; i < directories.Length; i++)
            {
                string directory = directories[i];
                if (skipPath != null && skipPath(directory))
                {
                    continue;
                }

                RejectReparsePoint(directory);
                string target = Path.Combine(destination, Path.GetFileName(directory));
                Directory.CreateDirectory(target);
                CopyDirectoryContents(directory, target, skipPath);
            }
        }

        private static string FindPayload(string extracted, string currentExecutable, string target)
        {
            string[] files = Directory.GetFiles(extracted, "*", SearchOption.AllDirectories);
            string fileName = Path.GetFileName(currentExecutable);
            string expectedAppRelative = PlatformInfo.IsMac ? Relative(target, currentExecutable) : null;
            var matches = new List<string>();
            for (int i = 0; i < files.Length; i++)
            {
                if (!string.Equals(Path.GetFileName(files[i]), fileName, StringComparison.OrdinalIgnoreCase)) continue;
                if (expectedAppRelative != null)
                {
                    string app = FindAppBundle(files[i], extracted);
                    if (app == null || !string.Equals(Relative(app, files[i]), expectedAppRelative, StringComparison.OrdinalIgnoreCase)) continue;
                    matches.Add(app);
                }
                else
                {
                    matches.Add(Path.GetDirectoryName(files[i]));
                }
            }

            var distinct = new List<string>();
            for (int i = 0; i < matches.Count; i++)
            {
                string full = Path.GetFullPath(matches[i]);
                if (!distinct.Contains(full)) distinct.Add(full);
            }

            if (distinct.Count != 1) throw new InvalidDataException(L.Updates.PayloadExecutableMismatch);
            return distinct[0];
        }

        private static string FindTargetDirectory(string currentExecutable)
        {
            string current = Path.GetFullPath(currentExecutable);
            if (PlatformInfo.IsMac)
            {
                string app = FindAppBundle(current, null);
                if (app == null) throw new InvalidDataException(L.Updates.MacAppRequired);
                return app;
            }

            return Path.GetDirectoryName(current);
        }

        private static string FindAppBundle(string path, string stopAt)
        {
            var directory = new DirectoryInfo(File.Exists(path) ? Path.GetDirectoryName(path) : path);
            while (directory != null)
            {
                if (directory.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) return directory.FullName;
                if (stopAt != null && string.Equals(directory.FullName, Path.GetFullPath(stopAt), StringComparison.Ordinal)) break;
                directory = directory.Parent;
            }

            return null;
        }

        private static string Relative(string root, string path)
        {
            string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(path);
            if (!full.StartsWith(prefix, PlatformInfo.PathComparison)) throw new InvalidDataException(L.Updates.PayloadExecutableMismatch);
            return full.Substring(prefix.Length);
        }

        private static void RequireSameParent(string staging, string target)
        {
            string parent = Path.GetDirectoryName(target);
            if (!string.Equals(Path.GetFullPath(parent), Path.GetFullPath(Path.GetDirectoryName(staging)), PlatformInfo.PathComparison))
            {
                throw new IOException(L.Updates.StagingVolumeMismatch);
            }
        }

        private static void RejectReparsePoint(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException(L.Updates.ArchiveLinksRejected);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch
            {
            }
        }
    }
}
