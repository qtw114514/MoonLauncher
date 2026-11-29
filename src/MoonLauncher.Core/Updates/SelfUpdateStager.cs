using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Updates
{
    public sealed class SelfUpdatePlan
    {
        public string FileName { get; set; }
        public string Arguments { get; set; }
        public string StagingDirectory { get; set; }
    }

    public sealed class SelfUpdateStager
    {
        public SelfUpdatePlan Prepare(
            string downloadedPackage,
            string currentExecutable,
            string package,
            int parentProcessId,
            string[] applicationArguments)
        {
            if (package != "exe")
            {
                return new DirectoryUpdateStager().Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments);
            }

            string staging = Path.Combine(
                Path.GetDirectoryName(Path.GetFullPath(currentExecutable)),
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
            if (package != "exe")
            {
                return new DirectoryUpdateStager().Prepare(downloadedPackage, currentExecutable, package, parentProcessId, applicationArguments, stagingDirectory);
            }
            if (!File.Exists(downloadedPackage)) throw new FileNotFoundException("downloaded package not found", downloadedPackage);
            if (!File.Exists(currentExecutable)) throw new FileNotFoundException("current executable not found", currentExecutable);
            if (parentProcessId <= 0) throw new ArgumentOutOfRangeException("parentProcessId");

            string staging = Path.GetFullPath(stagingDirectory);
            if (Directory.Exists(staging) || File.Exists(staging)) throw new IOException("staging path already exists");
            Directory.CreateDirectory(staging);
            string update = Path.Combine(staging, "update.exe");
            string backup = Path.Combine(staging, "previous.exe");
            string target = Path.GetFullPath(currentExecutable);
            File.Copy(Path.GetFullPath(downloadedPackage), update);
            File.Copy(target, backup);

            if (PlatformInfo.IsWindows)
            {
                string powershell = Path.Combine(staging, "apply.ps1");
                File.WriteAllText(powershell, WindowsPowerShellScript(), new UTF8Encoding(false));
                return new SelfUpdatePlan
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoLogo -NoProfile -ExecutionPolicy Bypass -File " + QuoteWindows(powershell)
                        + " " + QuoteWindows(update) + " " + QuoteWindows(target) + " " + QuoteWindows(backup)
                        + " " + QuoteWindows(Path.GetFullPath(downloadedPackage)) + " " + QuoteWindows(staging)
                        + " " + parentProcessId + JoinArguments(applicationArguments, true),
                    StagingDirectory = staging,
                };
            }

            string shellScript = Path.Combine(staging, "apply.sh");
            File.WriteAllText(shellScript, UnixScript(), new UTF8Encoding(false));
            return new SelfUpdatePlan
            {
                FileName = "/bin/sh",
                Arguments = QuoteShell(shellScript) + " " + QuoteShell(update) + " " + QuoteShell(target) + " " + QuoteShell(backup)
                    + " " + QuoteShell(Path.GetFullPath(downloadedPackage)) + " " + QuoteShell(staging)
                    + " " + parentProcessId + JoinArguments(applicationArguments, false),
                StagingDirectory = staging,
            };
        }

        public Process Launch(SelfUpdatePlan plan)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            var start = new ProcessStartInfo
            {
                FileName = plan.FileName,
                Arguments = plan.Arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = plan.StagingDirectory,
            };
            Process process = Process.Start(start);
            if (process == null) throw new InvalidOperationException(L.Updates.HelperStartFailed);
            return process;
        }

        public static void SwapWithRollback(string update, string target, string backup)
        {
            try
            {
                File.Copy(update, target, true);
            }
            catch
            {
                if (File.Exists(backup)) File.Copy(backup, target, true);
                throw;
            }
        }

        internal static string JoinArguments(string[] arguments, bool windows)
        {
            if (arguments == null) return string.Empty;
            var builder = new StringBuilder();
            for (int i = 0; i < arguments.Length; i++)
            {
                builder.Append(' ').Append(windows ? QuoteWindows(arguments[i]) : QuoteShell(arguments[i]));
            }

            return builder.ToString();
        }

        internal static string QuoteShell(string value)
        {
            return "'" + (value ?? string.Empty).Replace("'", "'\"'\"'") + "'";
        }

        internal static string QuoteWindows(string value)
        {
            var builder = new StringBuilder();
            builder.Append('"');
            int backslashes = 0;
            value = value ?? string.Empty;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (c == '"')
                {
                    builder.Append('\\', backslashes * 2 + 1).Append('"');
                }
                else
                {
                    builder.Append('\\', backslashes).Append(c);
                }

                backslashes = 0;
            }

            builder.Append('\\', backslashes * 2).Append('"');
            return builder.ToString();
        }

        // 只有成功分支清理暂存目录：失败分支留下备份供排查，残留由下次启动的 UpdateCleanup.Sweep 兜底
        private static string WindowsPowerShellScript()
        {
            return string.Join("\r\n", new[]
            {
                "param([string]$NewFile, [string]$Target, [string]$Backup, [string]$Package, [string]$Staging, [int]$ParentPid, [string[]]$AppArguments)",
                "function Start-Launcher {",
                "    if ($null -eq $AppArguments -or $AppArguments.Count -eq 0) { Start-Process -FilePath $Target -ErrorAction Stop }",
                "    else { Start-Process -FilePath $Target -ArgumentList $AppArguments -ErrorAction Stop }",
                "}",
                "function Remove-Staging {",
                "    try {",
                "        Set-Location $env:TEMP",
                "        Remove-Item -LiteralPath $Package -Force -ErrorAction SilentlyContinue",
                "        Remove-Item -LiteralPath $Staging -Recurse -Force -ErrorAction SilentlyContinue",
                "    } catch {}",
                "}",
                "while (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 250 }",
                "try {",
                "    Copy-Item -LiteralPath $NewFile -Destination $Target -Force -ErrorAction Stop",
                "    Start-Launcher",
                "    Remove-Staging",
                "    exit 0",
                "} catch {",
                "    Copy-Item -LiteralPath $Backup -Destination $Target -Force -ErrorAction Stop",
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
                "PACKAGE=$4",
                "STAGING=$5",
                "PARENT_PID=$6",
                "shift 6",
                "while kill -0 \"$PARENT_PID\" 2>/dev/null; do sleep 1; done",
                "if cp \"$NEW\" \"$TARGET\"; then",
                "    chmod +x \"$TARGET\" || exit 1",
                "    nohup \"$TARGET\" \"$@\" >/dev/null 2>&1 &",
                "    cd /",
                "    rm -f \"$PACKAGE\"",
                "    rm -rf \"$STAGING\"",
                "    exit 0",
                "fi",
                "cp \"$BACKUP\" \"$TARGET\" || exit 1",
                "chmod +x \"$TARGET\" || exit 1",
                "nohup \"$TARGET\" \"$@\" >/dev/null 2>&1 &",
                "exit 1",
                "",
            });
        }
    }
}
