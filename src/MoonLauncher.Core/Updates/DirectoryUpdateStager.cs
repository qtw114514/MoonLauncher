using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Updates
{
    public sealed class DirectoryUpdateStager
    {
        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments)
        {
            string target = FindTargetDirectory(currentExecutable);
            string staging = Path.Combine(
                Path.GetDirectoryName(target),
                ".moonlauncher-update-" + Guid.NewGuid().ToString("N"));
            return Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments, staging);
        }

        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments,
            string stagingDirectory)
        {
            if (package != "zip" && package != "tar.gz") throw new NotSupportedException(L.Updates.UnsupportedArchive);
            if (!File.Exists(downloadedPackage)) throw new FileNotFoundException("downloaded package not found", downloadedPackage);
            if (!File.Exists(currentExecutable)) throw new FileNotFoundException("current executable not found", currentExecutable);
            if (parentProcessId <= 0) throw new ArgumentOutOfRangeException("parentProcessId");
            string staging = Path.GetFullPath(stagingDirectory);
            string target = FindTargetDirectory(currentExecutable);
            string current = Path.GetFullPath(currentExecutable);
            RequireSameParent(staging, target);
            if (Directory.Exists(staging) || File.Exists(staging)) throw new IOException(L.Updates.StagingExists);
            Directory.CreateDirectory(staging);
            try
            {
                string extracted = Path.Combine(staging, "extracted");
                new ArchiveUpdateExtractor().Extract(downloadedPackage, extracted, package);
                string payload = FindPayload(extracted, current, target);
                string previous = Path.Combine(staging, "previous");
                CopyDirectory(target, previous);
                string retired = Path.Combine(staging, "retired");
                string failed = Path.Combine(staging, "failed");
                string relativeExecutable = Relative(target, current);
                string launch = Path.Combine(target, relativeExecutable);
                if (PlatformInfo.IsWindows)
                {
                    string script = Path.Combine(staging, "apply-directory.ps1");
                    File.WriteAllText(script, WindowsScript(), new UTF8Encoding(false));
                    return new SelfUpdatePlan
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoLogo -NoProfile -ExecutionPolicy Bypass -File " + SelfUpdateStager.QuoteWindows(script)
                            + " " + SelfUpdateStager.QuoteWindows(payload) + " " + SelfUpdateStager.QuoteWindows(target)
                            + " " + SelfUpdateStager.QuoteWindows(previous) + " " + SelfUpdateStager.QuoteWindows(retired)
                            + " " + SelfUpdateStager.QuoteWindows(failed) + " " + SelfUpdateStager.QuoteWindows(launch)
                            + " " + parentProcessId + SelfUpdateStager.JoinArguments(applicationArguments, true),
                        StagingDirectory = staging,
                    };
                }

                string shell = Path.Combine(staging, "apply-directory.sh");
                File.WriteAllText(shell, UnixScript(), new UTF8Encoding(false));
                return new SelfUpdatePlan
                {
                    FileName = "/bin/sh",
                    Arguments = SelfUpdateStager.QuoteShell(shell) + " " + SelfUpdateStager.QuoteShell(payload)
                        + " " + SelfUpdateStager.QuoteShell(target) + " " + SelfUpdateStager.QuoteShell(previous)
                        + " " + SelfUpdateStager.QuoteShell(retired) + " " + SelfUpdateStager.QuoteShell(failed)
                        + " " + SelfUpdateStager.QuoteShell(launch) + " " + parentProcessId
                        + SelfUpdateStager.JoinArguments(applicationArguments, false),
                    StagingDirectory = staging,
                };
            }
            catch
            {
                TryDelete(staging);
                throw;
            }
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
            string fullSource = Path.GetFullPath(source);
            if (!Directory.Exists(fullSource)) throw new DirectoryNotFoundException(source);
            if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException(L.Updates.StagingExists);
            Directory.CreateDirectory(destination);
            CopyDirectoryContents(fullSource, destination);
        }

        private static void CopyDirectoryContents(string source, string destination)
        {
            for (int i = 0; i < Directory.GetFiles(source).Length; i++)
            {
                string file = Directory.GetFiles(source)[i];
                RejectReparsePoint(file);
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            }

            for (int i = 0; i < Directory.GetDirectories(source).Length; i++)
            {
                string directory = Directory.GetDirectories(source)[i];
                RejectReparsePoint(directory);
                string target = Path.Combine(destination, Path.GetFileName(directory));
                Directory.CreateDirectory(target);
                CopyDirectoryContents(directory, target);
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

        private static string WindowsScript()
        {
            return string.Join("\r\n", new[]
            {
                "param([string]$NewDirectory, [string]$TargetDirectory, [string]$BackupDirectory, [string]$RetiredDirectory, [string]$FailedDirectory, [string]$LaunchExecutable, [int]$ParentPid, [string[]]$AppArguments)",
                "$ErrorActionPreference = 'Stop'",
                "function Start-Launcher {",
                "    if ($null -eq $AppArguments -or $AppArguments.Count -eq 0) { Start-Process -FilePath $LaunchExecutable -ErrorAction Stop }",
                "    else { Start-Process -FilePath $LaunchExecutable -ArgumentList $AppArguments -ErrorAction Stop }",
                "}",
                "while (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 250 }",
                "$MovedOld = $false",
                "try {",
                "    Move-Item -LiteralPath $TargetDirectory -Destination $RetiredDirectory -ErrorAction Stop",
                "    $MovedOld = $true",
                "    Move-Item -LiteralPath $NewDirectory -Destination $TargetDirectory -ErrorAction Stop",
                "    Start-Launcher",
                "    exit 0",
                "} catch {",
                "    if ($MovedOld) {",
                "        if (Test-Path -LiteralPath $TargetDirectory) { Move-Item -LiteralPath $TargetDirectory -Destination $FailedDirectory -Force }",
                "        if (Test-Path -LiteralPath $RetiredDirectory) { Move-Item -LiteralPath $RetiredDirectory -Destination $TargetDirectory }",
                "        else { Copy-Item -LiteralPath $BackupDirectory -Destination $TargetDirectory -Recurse }",
                "    }",
                "    Start-Launcher",
                "    exit 1",
                "}",
                "",
            });
        }

        private static string UnixScript()
        {
            return string.Join("\n", new[]
            {
                "#!/bin/sh",
                "NEW=$1",
                "TARGET=$2",
                "BACKUP=$3",
                "RETIRED=$4",
                "FAILED=$5",
                "LAUNCH=$6",
                "PARENT_PID=$7",
                "shift 7",
                "while kill -0 \"$PARENT_PID\" 2>/dev/null; do sleep 1; done",
                "if ! mv \"$TARGET\" \"$RETIRED\"; then",
                "    nohup \"$LAUNCH\" \"$@\" >/dev/null 2>&1 &",
                "    exit 1",
                "fi",
                "if mv \"$NEW\" \"$TARGET\"; then",
                "    nohup \"$LAUNCH\" \"$@\" >/dev/null 2>&1 &",
                "    exit 0",
                "fi",
                "if [ -e \"$TARGET\" ]; then mv \"$TARGET\" \"$FAILED\" || exit 1; fi",
                "mv \"$RETIRED\" \"$TARGET\" || cp -R \"$BACKUP\" \"$TARGET\" || exit 1",
                "nohup \"$LAUNCH\" \"$@\" >/dev/null 2>&1 &",
                "exit 1",
                "",
            });
        }
    }
}
