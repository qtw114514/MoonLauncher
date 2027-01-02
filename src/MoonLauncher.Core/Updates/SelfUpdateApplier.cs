using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Updates
{
    public sealed class SelfUpdateRequest
    {
        public string Mode { get; set; }
        public string SourcePath { get; set; }
        public string TargetPath { get; set; }
        public string BackupPath { get; set; }
        public string LaunchExecutable { get; set; }
        public string StagingDirectory { get; set; }
        public string PackagePath { get; set; }
        public string Token { get; set; }
        public string PackageSha256 { get; set; }
        public long PackageSize { get; set; } = -1;
        public int ParentProcessId { get; set; }
        public int ConfirmSeconds { get; set; } = UpdateCleanup.DefaultStartupConfirmSeconds;
        public string LogPath { get; set; }
        public string RevisionsPath { get; set; }
        public string Channel { get; set; }
        public long Revision { get; set; }
        public string[] ApplicationArguments { get; set; } = new string[0];
    }

    public static class SelfUpdateApplier
    {
        public const string ApplyFlag = "--apply-update";
        public const string ModeFile = "file";
        public const string ModeDirectory = "directory";
        public const string TokenFileName = ".moonlauncher-update-token";

        private const string ModeOption = "--mode";
        private const string SourceOption = "--source";
        private const string TargetOption = "--target";
        private const string BackupOption = "--backup";
        private const string LaunchOption = "--launch";
        private const string StagingOption = "--staging";
        private const string PackageOption = "--package";
        private const string TokenOption = "--token";
        private const string PackageSha256Option = "--package-sha256";
        private const string PackageSizeOption = "--package-size";
        private const string ParentPidOption = "--parent-pid";
        private const string ConfirmSecondsOption = "--confirm-seconds";
        private const string LogOption = "--log";
        private const string RevisionsOption = "--revisions";
        private const string ChannelOption = "--channel";
        private const string RevisionOption = "--revision";
        private const string ArgumentsSeparator = "--";

        private const int ParentExitTimeoutMs = 30000;
        private const int FileRetryAttempts = 20;
        private const int FileRetryDelayMs = 250;
        private const int HandshakePollIntervalMs = 200;
        private const int ChildTerminateWaitMs = 5000;

        private static readonly string[] PreservedMacDataDirs = { ".minecraft", "MoonLauncher-data" };

        public static bool IsPreservedMacDataPath(string appBundleRoot, string path)
        {
            if (string.IsNullOrEmpty(appBundleRoot) || string.IsNullOrEmpty(path))
            {
                return false;
            }

            string macOsDir = Path.GetFullPath(Path.Combine(appBundleRoot, "Contents", "MacOS"));
            string fullPath = Path.GetFullPath(path);
            for (int i = 0; i < PreservedMacDataDirs.Length; i++)
            {
                string preserved = Path.Combine(macOsDir, PreservedMacDataDirs[i]);
                if (string.Equals(fullPath, preserved, PlatformInfo.PathComparison))
                {
                    return true;
                }
            }

            return false;
        }

        public static string BuildArguments(SelfUpdateRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException("request");
            }

            var builder = new StringBuilder();
            builder.Append(ApplyFlag);
            AppendOption(builder, ModeOption, request.Mode);
            AppendOption(builder, SourceOption, request.SourcePath);
            AppendOption(builder, TargetOption, request.TargetPath);
            AppendOption(builder, BackupOption, request.BackupPath);
            AppendOption(builder, LaunchOption, request.LaunchExecutable);
            AppendOption(builder, StagingOption, request.StagingDirectory);
            if (!string.IsNullOrEmpty(request.PackagePath))
            {
                AppendOption(builder, PackageOption, request.PackagePath);
            }

            AppendOption(builder, TokenOption, request.Token);
            if (!string.IsNullOrEmpty(request.PackageSha256))
            {
                AppendOption(builder, PackageSha256Option, request.PackageSha256);
                AppendOption(builder, PackageSizeOption, request.PackageSize.ToString(CultureInfo.InvariantCulture));
            }

            AppendOption(builder, ParentPidOption, request.ParentProcessId.ToString(CultureInfo.InvariantCulture));
            AppendOption(builder, ConfirmSecondsOption, Math.Max(1, request.ConfirmSeconds).ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(request.LogPath))
            {
                AppendOption(builder, LogOption, request.LogPath);
            }

            if (!string.IsNullOrEmpty(request.RevisionsPath) && !string.IsNullOrEmpty(request.Channel) && request.Revision > 0)
            {
                AppendOption(builder, RevisionsOption, request.RevisionsPath);
                AppendOption(builder, ChannelOption, request.Channel);
                AppendOption(builder, RevisionOption, request.Revision.ToString(CultureInfo.InvariantCulture));
            }

            if (request.ApplicationArguments != null && request.ApplicationArguments.Length > 0)
            {
                builder.Append(' ').Append(ArgumentsSeparator);
                builder.Append(SelfUpdateStager.JoinArguments(request.ApplicationArguments, true));
            }

            return builder.ToString();
        }

        public static bool TryParse(string[] args, out SelfUpdateRequest request)
        {
            request = null;
            if (args == null || args.Length == 0 || !string.Equals(args[0], ApplyFlag, StringComparison.Ordinal))
            {
                return false;
            }

            var parsed = new SelfUpdateRequest();
            var appArgs = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                string token = args[i];
                if (string.Equals(token, ArgumentsSeparator, StringComparison.Ordinal))
                {
                    for (int j = i + 1; j < args.Length; j++)
                    {
                        appArgs.Add(args[j]);
                    }

                    break;
                }

                if (i + 1 >= args.Length)
                {
                    return false;
                }

                string value = args[++i];
                if (string.Equals(token, ModeOption, StringComparison.Ordinal)) parsed.Mode = value;
                else if (string.Equals(token, SourceOption, StringComparison.Ordinal)) parsed.SourcePath = value;
                else if (string.Equals(token, TargetOption, StringComparison.Ordinal)) parsed.TargetPath = value;
                else if (string.Equals(token, BackupOption, StringComparison.Ordinal)) parsed.BackupPath = value;
                else if (string.Equals(token, LaunchOption, StringComparison.Ordinal)) parsed.LaunchExecutable = value;
                else if (string.Equals(token, StagingOption, StringComparison.Ordinal)) parsed.StagingDirectory = value;
                else if (string.Equals(token, PackageOption, StringComparison.Ordinal)) parsed.PackagePath = value;
                else if (string.Equals(token, TokenOption, StringComparison.Ordinal)) parsed.Token = value;
                else if (string.Equals(token, PackageSha256Option, StringComparison.Ordinal)) parsed.PackageSha256 = value;
                else if (string.Equals(token, LogOption, StringComparison.Ordinal)) parsed.LogPath = value;
                else if (string.Equals(token, RevisionsOption, StringComparison.Ordinal)) parsed.RevisionsPath = value;
                else if (string.Equals(token, ChannelOption, StringComparison.Ordinal)) parsed.Channel = value;
                else if (string.Equals(token, ParentPidOption, StringComparison.Ordinal))
                {
                    int pid;
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out pid))
                    {
                        return false;
                    }

                    parsed.ParentProcessId = pid;
                }
                else if (string.Equals(token, ConfirmSecondsOption, StringComparison.Ordinal))
                {
                    int seconds;
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds))
                    {
                        return false;
                    }

                    parsed.ConfirmSeconds = Math.Max(1, seconds);
                }
                else if (string.Equals(token, PackageSizeOption, StringComparison.Ordinal))
                {
                    long size;
                    if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out size))
                    {
                        return false;
                    }

                    parsed.PackageSize = size;
                }
                else if (string.Equals(token, RevisionOption, StringComparison.Ordinal))
                {
                    long revision;
                    if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out revision))
                    {
                        return false;
                    }

                    parsed.Revision = revision;
                }
            }

            if (string.IsNullOrEmpty(parsed.Mode)
                || string.IsNullOrEmpty(parsed.SourcePath)
                || string.IsNullOrEmpty(parsed.TargetPath)
                || string.IsNullOrEmpty(parsed.BackupPath)
                || string.IsNullOrEmpty(parsed.LaunchExecutable)
                || string.IsNullOrEmpty(parsed.StagingDirectory)
                || !IsHexToken(parsed.Token)
                || parsed.ParentProcessId <= 0)
            {
                return false;
            }

            if (parsed.PackageSha256 != null || parsed.PackageSize >= 0)
            {
                if (!IsHexToken(parsed.PackageSha256)
                    || parsed.PackageSize < 0
                    || string.IsNullOrEmpty(parsed.PackagePath))
                {
                    return false;
                }
            }

            parsed.ApplicationArguments = appArgs.ToArray();
            request = parsed;
            return true;
        }

        public static bool TryRun(string[] args, out int exitCode)
        {
            exitCode = 0;
            SelfUpdateRequest request;
            if (!TryParse(args, out request))
            {
                if (args != null && args.Length > 0 && string.Equals(args[0], ApplyFlag, StringComparison.Ordinal))
                {
                    exitCode = 2;
                    return true;
                }

                return false;
            }

            try
            {
                exitCode = Execute(request);
            }
            catch (InvalidDataException ex)
            {
                Console.Error.WriteLine("self-update request rejected: " + ex.Message);
                exitCode = 2;
            }

            return true;
        }

        public static int Execute(SelfUpdateRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException("request");
            }

            ValidateAndConsumeRequest(request);
            if (!WaitForParentExit(request.ParentProcessId, ParentExitTimeoutMs))
            {
                throw new InvalidOperationException("parent process did not exit before timeout");
            }
            OpenLog(request.LogPath);
            Log.Info("self-update apply started: mode=" + request.Mode + ", target=" + request.TargetPath);

            bool isDirectory = string.Equals(request.Mode, ModeDirectory, StringComparison.Ordinal);
            string readyFile = Path.Combine(request.StagingDirectory, UpdateCleanup.ReadyMarkerFileName);
            string retired = Path.Combine(request.StagingDirectory, "retired");
            string failed = Path.Combine(request.StagingDirectory, "failed");
            var movedPreserved = new List<string>();
            bool replaced = false;
            string failureReason = null;

            try
            {
                if (isDirectory)
                {
                    Log.CloseFile();
                    ApplyDirectoryUpdate(request, retired, movedPreserved);
                    replaced = true;
                    OpenLog(request.LogPath);
                }
                else
                {
                    ApplyFileUpdate(request);
                    replaced = true;
                }

                Log.Info("self-update files replaced, starting updated launcher");
                using (Process child = StartLauncher(request, readyFile, null))
                {
                    if (!WaitForStartupConfirmation(child, readyFile, request.ConfirmSeconds))
                    {
                        failureReason = L.Updates.StartupConfirmFailed;
                        throw new IOException(failureReason);
                    }
                }

                CommitRevisionIfConfigured(request);
                Log.Info("self-update startup confirmed");
                Log.CloseFile();
                CleanupAfterSuccess(request);
                return 0;
            }
            catch (Exception ex)
            {
                string reason = string.IsNullOrEmpty(failureReason)
                    ? UpdateErrorMessage.Describe(ex)
                    : failureReason;
                OpenLog(request.LogPath);
                Log.Error("self-update failed, rolling back: " + ex);
                try
                {
                    if (replaced)
                    {
                        if (isDirectory)
                        {
                            Log.CloseFile();
                            RollbackDirectoryUpdate(request, retired, failed, movedPreserved);
                            OpenLog(request.LogPath);
                        }
                        else
                        {
                            RollbackFileUpdate(request);
                        }
                    }

                    Log.Info("self-update rollback complete, restarting previous launcher");
                    Log.CloseFile();
                    using (Process restored = StartLauncher(request, null, reason))
                    {
                    }
                }
                catch (Exception rollbackEx)
                {
                    OpenLog(request.LogPath);
                    Log.Error("self-update rollback failed: " + rollbackEx);
                    Log.CloseFile();
                }

                return 1;
            }
        }

        private static void ApplyFileUpdate(SelfUpdateRequest request)
        {
            RetryIo(() => ReplaceFileAtomically(request.SourcePath, request.TargetPath));
        }

        private static void RollbackFileUpdate(SelfUpdateRequest request)
        {
            if (!File.Exists(request.BackupPath))
            {
                return;
            }

            RetryIo(() => ReplaceFileAtomically(request.BackupPath, request.TargetPath));
        }

        internal static void ReplaceFileAtomically(string source, string target)
        {
            string fullTarget = Path.GetFullPath(target);
            string directory = Path.GetDirectoryName(fullTarget);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string temp = Path.Combine(directory, ".moonlauncher-swap-" + Guid.NewGuid().ToString("N"));
            try
            {
                File.Copy(source, temp, true);
                if (!PlatformInfo.IsWindows)
                {
                    PlatformInfo.SetExecutable(temp);
                }

                if (File.Exists(fullTarget))
                {
                    try
                    {
                        File.Replace(temp, fullTarget, null, true);
                    }
                    catch (FileNotFoundException)
                    {
                        File.Move(temp, fullTarget);
                    }
                }
                else
                {
                    File.Move(temp, fullTarget);
                }

                if (!PlatformInfo.IsWindows)
                {
                    PlatformInfo.SetExecutable(fullTarget);
                }
            }
            catch
            {
                TryDeleteFile(temp);
                throw;
            }
        }

        private static void ApplyDirectoryUpdate(SelfUpdateRequest request, string retired, List<string> movedPreserved)
        {
            RetryIo(() => Directory.Move(request.TargetPath, retired));
            try
            {
                RetryIo(() => Directory.Move(request.SourcePath, request.TargetPath));
                MovePreservedMacData(retired, request.TargetPath, movedPreserved);
                PlatformInfo.SetExecutable(request.LaunchExecutable);
            }
            catch
            {
                RestorePreservedMacData(request.TargetPath, retired, movedPreserved);
                if (Directory.Exists(request.TargetPath))
                {
                    string failed = Path.Combine(request.StagingDirectory, "failed");
                    TryMoveDirectory(request.TargetPath, failed);
                }

                if (Directory.Exists(retired) && !Directory.Exists(request.TargetPath))
                {
                    RetryIo(() => Directory.Move(retired, request.TargetPath));
                }

                throw;
            }
        }

        private static void RollbackDirectoryUpdate(SelfUpdateRequest request, string retired, string failed, List<string> movedPreserved)
        {
            string preservedDestination = Directory.Exists(retired) ? retired : request.BackupPath;
            RestorePreservedMacData(request.TargetPath, preservedDestination, movedPreserved);

            if (Directory.Exists(request.TargetPath))
            {
                RetryIo(() =>
                {
                    if (Directory.Exists(failed))
                    {
                        Directory.Delete(failed, true);
                    }

                    Directory.Move(request.TargetPath, failed);
                });
            }

            if (Directory.Exists(retired))
            {
                RetryIo(() => Directory.Move(retired, request.TargetPath));
            }
            else if (Directory.Exists(request.BackupPath))
            {
                DirectoryUpdateStager.CopyDirectory(request.BackupPath, request.TargetPath);
            }

            PlatformInfo.SetExecutable(request.LaunchExecutable);
        }

        private static void MovePreservedMacData(string sourceApp, string destinationApp, List<string> movedPreserved)
        {
            if (!PlatformInfo.IsMac)
            {
                return;
            }

            string sourceMacOs = Path.Combine(sourceApp, "Contents", "MacOS");
            string destinationMacOs = Path.Combine(destinationApp, "Contents", "MacOS");
            Directory.CreateDirectory(destinationMacOs);

            for (int i = 0; i < PreservedMacDataDirs.Length; i++)
            {
                string name = PreservedMacDataDirs[i];
                string from = Path.Combine(sourceMacOs, name);
                if (!Directory.Exists(from))
                {
                    continue;
                }

                string to = Path.Combine(destinationMacOs, name);
                if (Directory.Exists(to))
                {
                    Directory.Delete(to, true);
                }

                RetryIo(() => DirectoryUpdateStager.CopyDirectory(from, to));
                movedPreserved.Add(name);
            }
        }

        private static void RestorePreservedMacData(string currentApp, string restoreApp, List<string> movedPreserved)
        {
            if (!PlatformInfo.IsMac || movedPreserved.Count == 0 || string.IsNullOrEmpty(restoreApp) || !Directory.Exists(restoreApp))
            {
                return;
            }

            string currentMacOs = Path.Combine(currentApp, "Contents", "MacOS");
            string restoreMacOs = Path.Combine(restoreApp, "Contents", "MacOS");
            Directory.CreateDirectory(restoreMacOs);

            for (int i = movedPreserved.Count - 1; i >= 0; i--)
            {
                string name = movedPreserved[i];
                string from = Path.Combine(currentMacOs, name);
                string to = Path.Combine(restoreMacOs, name);
                if (!Directory.Exists(from) || Directory.Exists(to))
                {
                    continue;
                }

                try
                {
                    RetryIo(() => Directory.Move(from, to));
                }
                catch
                {
                }
            }
        }

        private static Process StartLauncher(SelfUpdateRequest request, string readyFile, string rollbackReason)
        {
            string launchPath = Path.GetFullPath(request.LaunchExecutable);
            string workingDir = Path.GetDirectoryName(launchPath);
            if (string.IsNullOrEmpty(workingDir) || !Directory.Exists(workingDir))
            {
                workingDir = Path.GetDirectoryName(Path.GetFullPath(request.TargetPath));
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = launchPath,
                Arguments = SelfUpdateStager.JoinArguments(request.ApplicationArguments, true).TrimStart(),
                UseShellExecute = false,
                WorkingDirectory = workingDir,
            };

            if (!string.IsNullOrEmpty(readyFile))
            {
                TryDeleteFile(readyFile);
                startInfo.Environment[UpdateCleanup.ReadyFileEnvVar] = readyFile;
                startInfo.Environment[UpdateCleanup.CleanupStagingEnvVar] = request.StagingDirectory;
                startInfo.Environment[UpdateCleanup.CleanupPackageEnvVar] = request.PackagePath ?? string.Empty;
                startInfo.Environment[UpdateCleanup.HelperPidEnvVar] = Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture);
                startInfo.Environment.Remove(UpdateCleanup.RollbackReasonEnvVar);
            }
            else
            {
                startInfo.Environment.Remove(UpdateCleanup.ReadyFileEnvVar);
                startInfo.Environment.Remove(UpdateCleanup.CleanupStagingEnvVar);
                startInfo.Environment.Remove(UpdateCleanup.CleanupPackageEnvVar);
                startInfo.Environment.Remove(UpdateCleanup.HelperPidEnvVar);
                if (!string.IsNullOrEmpty(rollbackReason))
                {
                    startInfo.Environment[UpdateCleanup.RollbackReasonEnvVar] = rollbackReason;
                }
                else
                {
                    startInfo.Environment.Remove(UpdateCleanup.RollbackReasonEnvVar);
                }
            }

            Process process = Process.Start(startInfo);
            if (process == null)
            {
                throw new InvalidOperationException(L.Updates.HelperStartFailed);
            }

            return process;
        }

        private static bool WaitForStartupConfirmation(Process child, string readyFile, int confirmSeconds)
        {
            int maxTicks = Math.Max(1, confirmSeconds) * (1000 / HandshakePollIntervalMs);
            for (int i = 0; i < maxTicks; i++)
            {
                if (File.Exists(readyFile))
                {
                    return true;
                }

                if (HasProcessExited(child))
                {
                    return File.Exists(readyFile);
                }

                Thread.Sleep(HandshakePollIntervalMs);
            }

            if (File.Exists(readyFile))
            {
                return true;
            }

            PlatformInfo.TerminateProcessTree(child);
            WaitForProcessExit(child, ChildTerminateWaitMs);
            return false;
        }

        private static void CommitRevisionIfConfigured(SelfUpdateRequest request)
        {
            if (string.IsNullOrEmpty(request.RevisionsPath) || string.IsNullOrEmpty(request.Channel) || request.Revision <= 0)
            {
                return;
            }

            try
            {
                var store = new UpdateRevisionStore(request.RevisionsPath);
                store.Commit(new UpdateFeed
                {
                    Channel = request.Channel,
                    Revision = request.Revision,
                });
            }
            catch (Exception ex)
            {
                Log.Warn("self-update revision commit failed: " + ex.Message);
            }
        }

        private static void CleanupAfterSuccess(SelfUpdateRequest request)
        {
            if (!string.IsNullOrEmpty(request.PackagePath))
            {
                TryDeleteFile(request.PackagePath);
            }

            if (!PlatformInfo.IsWindows && !string.IsNullOrEmpty(request.StagingDirectory))
            {
                TryDeleteDirectory(request.StagingDirectory);
            }
        }

        private static bool WaitForParentExit(int parentPid, int timeoutMs)
        {
            try
            {
                using (Process parent = Process.GetProcessById(parentPid))
                {
                    return parent.WaitForExit(timeoutMs);
                }
            }
            catch (ArgumentException)
            {
                return true;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                int waited = 0;
                while (waited < timeoutMs)
                {
                    try
                    {
                        using (Process check = Process.GetProcessById(parentPid))
                        {
                            if (check.HasExited)
                            {
                                return true;
                            }
                        }
                    }
                    catch
                    {
                        return true;
                    }

                    Thread.Sleep(FileRetryDelayMs);
                    waited += FileRetryDelayMs;
                }

                return false;
            }
        }

        private static bool HasProcessExited(Process process)
        {
            try
            {
                return process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }

        private static void WaitForProcessExit(Process process, int timeoutMs)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.WaitForExit(timeoutMs);
                }
            }
            catch
            {
            }
        }

        private static void RetryIo(Action action)
        {
            Exception lastError = null;
            for (int attempt = 0; attempt < FileRetryAttempts; attempt++)
            {
                try
                {
                    action();
                    return;
                }
                catch (IOException ex)
                {
                    lastError = ex;
                }
                catch (UnauthorizedAccessException ex)
                {
                    lastError = ex;
                }

                if (attempt + 1 < FileRetryAttempts)
                {
                    Thread.Sleep(FileRetryDelayMs);
                }
            }

            throw new IOException(L.Updates.ReplaceFailed, lastError);
        }

        private static void ValidateAndConsumeRequest(SelfUpdateRequest request)
        {
            string staging = Path.GetFullPath(request.StagingDirectory);
            string target = Path.GetFullPath(request.TargetPath);
            string launch = Path.GetFullPath(request.LaunchExecutable);
            bool isDirectory = string.Equals(request.Mode, ModeDirectory, StringComparison.Ordinal);
            if (!isDirectory && !string.Equals(request.Mode, ModeFile, StringComparison.Ordinal))
            {
                throw new InvalidDataException("unsupported self-update mode: " + request.Mode);
            }

            string trimmedStaging = staging.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string stagingName = Path.GetFileName(trimmedStaging);
            if (!stagingName.StartsWith(UpdateCleanup.StagingPrefix, StringComparison.Ordinal)
                || stagingName.Length == UpdateCleanup.StagingPrefix.Length)
            {
                throw new InvalidDataException("invalid self-update staging directory: " + staging);
            }

            string targetParent = Path.GetDirectoryName(target);
            string stagingParent = Path.GetDirectoryName(trimmedStaging);
            if (string.IsNullOrEmpty(targetParent)
                || !string.Equals(targetParent, stagingParent, PlatformInfo.PathComparison))
            {
                throw new InvalidDataException("self-update staging directory must be a sibling of the installation target");
            }

            if (isDirectory)
            {
                if (!IsWithinDirectory(target, launch))
                {
                    throw new InvalidDataException("self-update launch executable is outside the installation target");
                }
            }
            else if (!string.Equals(target, launch, PlatformInfo.PathComparison))
            {
                throw new InvalidDataException("self-update launch executable does not match the installation target");
            }

            RequireInsideStaging(staging, request.SourcePath);
            RequireInsideStaging(staging, request.BackupPath);

            string tokenPath = Path.Combine(staging, TokenFileName);
            if (!File.Exists(tokenPath)
                || (File.GetAttributes(tokenPath) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("self-update token file is missing");
            }

            string expectedToken = File.ReadAllText(tokenPath).Trim();
            if (!FixedTimeEquals(expectedToken, request.Token))
            {
                throw new InvalidDataException("self-update token mismatch");
            }

            File.Delete(tokenPath);

            if (request.PackageSha256 != null)
            {
                if (string.IsNullOrEmpty(request.PackagePath) || !File.Exists(request.PackagePath))
                {
                    TryRelaunchTargetOnPreApplyFailure(request);
                    throw new InvalidDataException("self-update package is missing");
                }

                try
                {
                    UpdateDownloader.VerifyFile(Path.GetFullPath(request.PackagePath), request.PackageSize, request.PackageSha256);
                }
                catch
                {
                    TryRelaunchTargetOnPreApplyFailure(request);
                    throw;
                }
            }
        }

        private static void TryRelaunchTargetOnPreApplyFailure(SelfUpdateRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.TargetPath) || !File.Exists(request.TargetPath))
            {
                return;
            }

            try
            {
                if (!WaitForParentExit(request.ParentProcessId, ParentExitTimeoutMs))
                {
                    return;
                }

                using (Process restored = StartLauncher(request, null, "update package verification failed"))
                {
                }
            }
            catch
            {
            }
        }

        private static void RequireInsideStaging(string staging, string path)
        {
            if (string.IsNullOrEmpty(path) || !IsWithinDirectory(staging, Path.GetFullPath(path)))
            {
                throw new InvalidDataException("self-update path is outside the staging directory: " + path);
            }
        }

        private static bool IsWithinDirectory(string root, string path)
        {
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            return path.StartsWith(prefix, PlatformInfo.PathComparison);
        }

        private static bool IsHexToken(string value)
        {
            if (value == null || value.Length != 64)
            {
                return false;
            }

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool FixedTimeEquals(string left, string right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            int diff = 0;
            for (int i = 0; i < left.Length; i++)
            {
                diff |= left[i] ^ right[i];
            }

            return diff == 0;
        }

        private static void OpenLog(string logPath)
        {
            if (!string.IsNullOrEmpty(logPath))
            {
                Log.UseFile(logPath);
            }
        }

        private static void AppendOption(StringBuilder builder, string option, string value)
        {
            builder.Append(' ').Append(option).Append(' ').Append(SelfUpdateStager.QuoteWindows(value));
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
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
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }

        private static void TryMoveDirectory(string source, string destination)
        {
            try
            {
                if (Directory.Exists(destination))
                {
                    Directory.Delete(destination, true);
                }

                Directory.Move(source, destination);
            }
            catch
            {
            }
        }
    }
}
