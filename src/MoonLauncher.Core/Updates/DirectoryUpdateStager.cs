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
        public int StartupConfirmSeconds { get; set; } = UpdateCleanup.DefaultStartupConfirmSeconds;

        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments)
        {
            string current = Path.GetFullPath(currentExecutable);
            string container = ReplacesWholeDirectory ? FindTargetDirectory(currentExecutable) : current;
            string staging = Path.Combine(
                Path.GetDirectoryName(container),
                UpdateCleanup.StagingPrefix + Guid.NewGuid().ToString("N"));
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
            string current = Path.GetFullPath(currentExecutable);
            bool wholeDirectory = ReplacesWholeDirectory;
            string target = wholeDirectory ? FindTargetDirectory(currentExecutable) : current;
            RequireSameParent(staging, target);
            if (Directory.Exists(staging) || File.Exists(staging)) throw new IOException(L.Updates.StagingExists);
            Directory.CreateDirectory(staging);
            try
            {
                string extracted = Path.Combine(staging, "extracted");
                new ArchiveUpdateExtractor().Extract(downloadedPackage, extracted, package);
                if (!wholeDirectory)
                {
                    return PrepareFileSwap(downloadedPackage, current, extracted, staging, parentProcessId, applicationArguments, StartupConfirmSeconds);
                }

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
                    File.WriteAllText(script, WindowsScript(StartupConfirmSeconds), new UTF8Encoding(false));
                    return new SelfUpdatePlan
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoLogo -NoProfile -ExecutionPolicy Bypass -File " + SelfUpdateStager.QuoteWindows(script)
                            + " " + SelfUpdateStager.QuoteWindows(payload) + " " + SelfUpdateStager.QuoteWindows(target)
                            + " " + SelfUpdateStager.QuoteWindows(previous) + " " + SelfUpdateStager.QuoteWindows(retired)
                            + " " + SelfUpdateStager.QuoteWindows(failed) + " " + SelfUpdateStager.QuoteWindows(launch)
                            + " " + SelfUpdateStager.QuoteWindows(Path.GetFullPath(downloadedPackage)) + " " + SelfUpdateStager.QuoteWindows(staging)
                            + " " + parentProcessId + SelfUpdateStager.JoinArguments(applicationArguments, true),
                        StagingDirectory = staging,
                    };
                }

                string shell = Path.Combine(staging, "apply-directory.sh");
                File.WriteAllText(shell, UnixScript(StartupConfirmSeconds), new UTF8Encoding(false));
                return new SelfUpdatePlan
                {
                    FileName = "/bin/sh",
                    Arguments = SelfUpdateStager.QuoteWindows(shell) + " " + SelfUpdateStager.QuoteWindows(payload)
                        + " " + SelfUpdateStager.QuoteWindows(target) + " " + SelfUpdateStager.QuoteWindows(previous)
                        + " " + SelfUpdateStager.QuoteWindows(retired) + " " + SelfUpdateStager.QuoteWindows(failed)
                        + " " + SelfUpdateStager.QuoteWindows(launch)
                        + " " + SelfUpdateStager.QuoteWindows(Path.GetFullPath(downloadedPackage)) + " " + SelfUpdateStager.QuoteWindows(staging)
                        + " " + parentProcessId
                        + SelfUpdateStager.JoinArguments(applicationArguments, true),
                    StagingDirectory = staging,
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
            get { return PlatformInfo.IsMac || PlatformInfo.IsWindows; }
        }

        private static SelfUpdatePlan PrepareFileSwap(
            string downloadedPackage,
            string current,
            string extracted,
            string staging,
            int parentProcessId,
            string[] applicationArguments,
            int confirmSeconds)
        {
            string payload = FindPayloadExecutable(extracted, current);
            string previous = Path.Combine(staging, "previous");
            File.Copy(current, previous);
            string script = Path.Combine(staging, "apply-file.sh");
            File.WriteAllText(script, UnixFileScript(confirmSeconds), new UTF8Encoding(false));
            return new SelfUpdatePlan
            {
                FileName = "/bin/sh",
                Arguments = SelfUpdateStager.QuoteWindows(script) + " " + SelfUpdateStager.QuoteWindows(payload)
                    + " " + SelfUpdateStager.QuoteWindows(current) + " " + SelfUpdateStager.QuoteWindows(previous)
                    + " " + SelfUpdateStager.QuoteWindows(Path.GetFullPath(downloadedPackage)) + " " + SelfUpdateStager.QuoteWindows(staging)
                    + " " + parentProcessId + SelfUpdateStager.JoinArguments(applicationArguments, true),
                StagingDirectory = staging,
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

        private static string WindowsScript(int confirmSeconds)
        {
            int maxTicks = Math.Max(1, confirmSeconds) * 4;
            return string.Join("\r\n", new[]
            {
                "param([string]$NewDirectory, [string]$TargetDirectory, [string]$BackupDirectory, [string]$RetiredDirectory, [string]$FailedDirectory, [string]$LaunchExecutable, [string]$Package, [string]$Staging, [int]$ParentPid, [string[]]$AppArguments)",
                "$ErrorActionPreference = 'Stop'",
                "$ReadyFile = Join-Path $Staging '" + UpdateCleanup.ReadyMarkerFileName + "'",
                "$ConfirmTicks = " + maxTicks,
                "function Start-Launcher([bool]$AwaitHandshake) {",
                "    if ($AwaitHandshake) {",
                "        Remove-Item -LiteralPath $ReadyFile -Force -ErrorAction SilentlyContinue",
                "        $env:" + UpdateCleanup.ReadyFileEnvVar + " = $ReadyFile",
                "    } else {",
                "        Remove-Item Env:" + UpdateCleanup.ReadyFileEnvVar + " -ErrorAction SilentlyContinue",
                "    }",
                "    if ($null -eq $AppArguments -or $AppArguments.Count -eq 0) { return Start-Process -FilePath $LaunchExecutable -PassThru -ErrorAction Stop }",
                "    return Start-Process -FilePath $LaunchExecutable -ArgumentList $AppArguments -PassThru -ErrorAction Stop",
                "}",
                "function Wait-StartupConfirm($Process) {",
                "    for ($i = 0; $i -lt $ConfirmTicks; $i++) {",
                "        if (Test-Path -LiteralPath $ReadyFile) { return $true }",
                "        if ($Process.HasExited) { return (Test-Path -LiteralPath $ReadyFile) }",
                "        Start-Sleep -Milliseconds 250",
                "    }",
                "    if (Test-Path -LiteralPath $ReadyFile) { return $true }",
                "    if (-not $Process.HasExited) { Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue }",
                "    $Process.WaitForExit()",
                "    return $false",
                "}",
                "function Remove-Staging {",
                "    try {",
                "        Set-Location $env:TEMP",
                "        Remove-Item -LiteralPath $Package -Force -ErrorAction SilentlyContinue",
                "        Remove-Item -LiteralPath $Staging -Recurse -Force -ErrorAction SilentlyContinue",
                "    } catch {}",
                "}",
                "while (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 250 }",
                "$MovedOld = $false",
                "try {",
                "    Move-Item -LiteralPath $TargetDirectory -Destination $RetiredDirectory -ErrorAction Stop",
                "    $MovedOld = $true",
                "    Move-Item -LiteralPath $NewDirectory -Destination $TargetDirectory -ErrorAction Stop",
                "    $child = Start-Launcher $true",
                "    if (-not (Wait-StartupConfirm $child)) { throw 'startup confirmation failed' }",
                "    Remove-Staging",
                "    exit 0",
                "} catch {",
                "    if ($MovedOld) {",
                "        if (Test-Path -LiteralPath $TargetDirectory) { Move-Item -LiteralPath $TargetDirectory -Destination $FailedDirectory -Force }",
                "        if (Test-Path -LiteralPath $RetiredDirectory) { Move-Item -LiteralPath $RetiredDirectory -Destination $TargetDirectory }",
                "        else { Copy-Item -LiteralPath $BackupDirectory -Destination $TargetDirectory -Recurse }",
                "    }",
                "    $null = Start-Launcher $false",
                "    exit 1",
                "}",
                "",
            });
        }

        private static string UnixScript(int confirmSeconds)
        {
            int maxChecks = Math.Max(1, confirmSeconds) * 5;
            return string.Join("\n", new[]
            {
                "#!/bin/sh",
                "NEW=$1",
                "TARGET=$2",
                "BACKUP=$3",
                "RETIRED=$4",
                "FAILED=$5",
                "LAUNCH=$6",
                "PACKAGE=$7",
                "STAGING=$8",
                "PARENT_PID=$9",
                "shift 9",
                "READY_FILE=\"$STAGING/" + UpdateCleanup.ReadyMarkerFileName + "\"",
                "while kill -0 \"$PARENT_PID\" 2>/dev/null; do sleep 1; done",
                "if ! mv \"$TARGET\" \"$RETIRED\"; then",
                "    unset " + UpdateCleanup.ReadyFileEnvVar,
                "    nohup \"$LAUNCH\" \"$@\" >/dev/null 2>&1 &",
                "    exit 1",
                "fi",
                "if mv \"$NEW\" \"$TARGET\"; then",
                "    rm -f \"$READY_FILE\"",
                "    " + UpdateCleanup.ReadyFileEnvVar + "=\"$READY_FILE\" nohup \"$LAUNCH\" \"$@\" </dev/null >/dev/null 2>&1 &",
                "    CHILD_PID=$!",
                "    CONFIRMED=0",
                "    I=0",
                "    while [ \"$I\" -lt " + maxChecks + " ]; do",
                "        if [ -f \"$READY_FILE\" ]; then CONFIRMED=1; break; fi",
                "        STATE=$(ps -o stat= -p \"$CHILD_PID\" 2>/dev/null | tr -d ' ')",
                "        if [ -z \"$STATE\" ] || [ \"${STATE#Z}\" != \"$STATE\" ]; then",
                "            if [ -f \"$READY_FILE\" ]; then CONFIRMED=1; fi",
                "            break",
                "        fi",
                "        sleep 0.2 2>/dev/null || sleep 1",
                "        I=$((I + 1))",
                "    done",
                "    if [ \"$CONFIRMED\" -eq 1 ]; then",
                "        cd /",
                "        rm -f \"$PACKAGE\"",
                "        rm -rf \"$STAGING\"",
                "        exit 0",
                "    fi",
                "    if kill -0 \"$CHILD_PID\" 2>/dev/null; then",
                "        kill \"$CHILD_PID\" 2>/dev/null || true",
                "        sleep 1",
                "        kill -9 \"$CHILD_PID\" 2>/dev/null || true",
                "    fi",
                "    wait \"$CHILD_PID\" 2>/dev/null || true",
                "fi",
                "if [ -e \"$TARGET\" ]; then mv \"$TARGET\" \"$FAILED\" || exit 1; fi",
                "mv \"$RETIRED\" \"$TARGET\" || cp -R \"$BACKUP\" \"$TARGET\" || exit 1",
                "unset " + UpdateCleanup.ReadyFileEnvVar,
                "nohup \"$LAUNCH\" \"$@\" >/dev/null 2>&1 &",
                "exit 1",
                "",
            });
        }

        private static string UnixFileScript(int confirmSeconds)
        {
            int maxChecks = Math.Max(1, confirmSeconds) * 5;
            return string.Join("\n", new[]
            {
                "#!/bin/sh",
                "NEW=$1",
                "TARGET=$2",
                "BACKUP=$3",
                "PACKAGE=$4",
                "STAGING=$5",
                "PARENT_PID=$6",
                "shift 6",
                "READY_FILE=\"$STAGING/" + UpdateCleanup.ReadyMarkerFileName + "\"",
                "while kill -0 \"$PARENT_PID\" 2>/dev/null; do sleep 1; done",
                "if cp \"$NEW\" \"$TARGET\" && chmod +x \"$TARGET\"; then",
                "    rm -f \"$READY_FILE\"",
                "    " + UpdateCleanup.ReadyFileEnvVar + "=\"$READY_FILE\" nohup \"$TARGET\" \"$@\" </dev/null >/dev/null 2>&1 &",
                "    CHILD_PID=$!",
                "    CONFIRMED=0",
                "    I=0",
                "    while [ \"$I\" -lt " + maxChecks + " ]; do",
                "        if [ -f \"$READY_FILE\" ]; then CONFIRMED=1; break; fi",
                "        STATE=$(ps -o stat= -p \"$CHILD_PID\" 2>/dev/null | tr -d ' ')",
                "        if [ -z \"$STATE\" ] || [ \"${STATE#Z}\" != \"$STATE\" ]; then",
                "            if [ -f \"$READY_FILE\" ]; then CONFIRMED=1; fi",
                "            break",
                "        fi",
                "        sleep 0.2 2>/dev/null || sleep 1",
                "        I=$((I + 1))",
                "    done",
                "    if [ \"$CONFIRMED\" -eq 1 ]; then",
                "        cd /",
                "        rm -f \"$PACKAGE\"",
                "        rm -rf \"$STAGING\"",
                "        exit 0",
                "    fi",
                "    if kill -0 \"$CHILD_PID\" 2>/dev/null; then",
                "        kill \"$CHILD_PID\" 2>/dev/null || true",
                "        sleep 1",
                "        kill -9 \"$CHILD_PID\" 2>/dev/null || true",
                "    fi",
                "    wait \"$CHILD_PID\" 2>/dev/null || true",
                "fi",
                "cp \"$BACKUP\" \"$TARGET\" || exit 1",
                "chmod +x \"$TARGET\" || exit 1",
                "unset " + UpdateCleanup.ReadyFileEnvVar,
                "nohup \"$TARGET\" \"$@\" >/dev/null 2>&1 &",
                "exit 1",
                "",
            });
        }
    }
}
