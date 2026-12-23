using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Game
{
    public sealed class LaunchOptions
    {
        // 0 表示用默认值 4096
        public int MemoryMb { get; set; }

        // 0 表示不指定窗口分辨率
        public int WindowWidth { get; set; }

        public int WindowHeight { get; set; }

        public bool Fullscreen { get; set; }

        // 可选：游戏窗口标题，空表示使用游戏默认标题
        public string WindowTitle { get; set; }

        public string ExtraJvmArgs { get; set; }

        public string ExtraGameArgs { get; set; }

        // 垃圾回收器（空值默认 G1GC）；ExtraJvmArgs 中显式指定的 Use*GC 优先
        public string Gc { get; set; }

        // 由 QuickPlayService 校验后传入；BuildArguments 作为独立参数追加到游戏参数中
        public string QuickPlayMode { get; set; }

        public string QuickPlayTarget { get; set; }

        public string LauncherName { get; set; }

        public string LauncherVersion { get; set; }
    }

    // 已启动的游戏进程；ExitCode 在进程退出后完成
    public sealed class RunningGame
    {
        private readonly Process _process;

        internal RunningGame(Process process, Task<int> exitCode, DateTime startTime, string logPath)
        {
            _process = process;
            ExitCode = exitCode;
            StartTime = startTime;
            LogPath = logPath;
        }

        public string LogPath { get; private set; }

        public Process Process
        {
            get { return _process; }
        }

        public DateTime StartTime { get; private set; }

        public Task<int> ExitCode { get; private set; }

        // 用户主动结束的游戏，退出码非 0 也不算崩溃
        public bool UserKilled { get; private set; }

        public event Action<string> OutputLine;

        public void Kill()
        {
            try
            {
                if (!_process.HasExited)
                {
                    UserKilled = true;
                    _process.Kill();
                }
            }
            catch (Exception ex)
            {
                Log.Warn("kill game failed: " + ex.Message);
            }
        }

        internal void RaiseOutputLine(string line)
        {
            var handler = OutputLine;
            if (handler != null)
            {
                handler(line);
            }
        }
    }

    // version json 的 arguments / minecraftArguments 到完整命令行的拼装；natives 解压由安装阶段负责
    public sealed class LaunchService
    {
        public const string GcDefault = "";
        public const string GcG1 = "g1gc";
        public const string GcZ = "zgc";
        public const string GcShenandoah = "shenandoahgc";

        private const int DefaultMemoryMb = 4096;
        private const int MinimumZgcJavaMajor = 15;
        private static readonly Regex ExplicitGcPattern = new Regex(@"^-XX:[+-]Use[A-Za-z0-9]+GC$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly HashSet<string> ActiveWorkingDirectories = new HashSet<string>(PlatformInfo.PathComparer);
        private static readonly object ActiveWorkingDirectoriesLock = new object();

        private readonly MoonLauncher.Core.Settings.Settings _settings;

        public LaunchService(string gameDir)
            : this(gameDir, null)
        {
        }

        public LaunchService(string gameDir, MoonLauncher.Core.Settings.Settings settings)
        {
            if (string.IsNullOrEmpty(gameDir))
            {
                throw new ArgumentNullException("gameDir");
            }

            GameDir = Path.GetFullPath(gameDir);
            _settings = settings;
        }

        public string GameDir { get; private set; }

        // 外置登录会话需要 authlib-injector；未注入时不加 javaagent
        public AuthlibInjector AuthlibInjector { get; set; }

        // jvm 参数 + mainClass + 游戏参数，按最终顺序排列
        public List<string> BuildArguments(VersionInfo info, IGameSession session, LaunchOptions options)
        {
            Log.Info("launch: building arguments");
            if (info == null)
            {
                throw new ArgumentNullException("info");
            }

            if (session == null)
            {
                throw new ArgumentNullException("session");
            }

            if (options == null)
            {
                options = new LaunchOptions();
            }

            var repo = new GameRepo(GameDir);
            string nativesDir = repo.NativesDir(info.Id);
            string classpath = BuildClasspath(repo, info);
            var vars = BuildVariables(repo, info, session, options, nativesDir, classpath);
            var features = new Dictionary<string, bool>
            {
                { "has_custom_resolution", !options.Fullscreen && options.WindowWidth > 0 && options.WindowHeight > 0 },
                { "is_demo_user", false },
            };

            var arguments = new List<string>();
            List<string> extraJvmArgs = SplitArguments(options.ExtraJvmArgs);
            int memoryMb = options.MemoryMb > 0 ? options.MemoryMb : DefaultMemoryMb;
            arguments.Add("-Xmx" + memoryMb + "m");
            arguments.Add("-XX:+UnlockExperimentalVMOptions");
            if (!HasExplicitGc(extraJvmArgs))
            {
                arguments.Add(ResolveGcArgument(options.Gc));
            }

            arguments.Add("-Dfile.encoding=UTF-8");
            AddExtraJvmArguments(arguments, extraJvmArgs);

            var authServer = session as IAuthServerSession;
            if (authServer != null && !string.IsNullOrEmpty(authServer.AuthServerUrl))
            {
                string agentJar = AuthlibInjector == null ? null : AuthlibInjector.ExistingJarPath;
                if (!string.IsNullOrEmpty(agentJar))
                {
                    arguments.Add("-javaagent:" + agentJar + "=" + authServer.AuthServerUrl);
                }
            }

            if (info.UsesLegacyArguments)
            {
                arguments.Add(Substitute("-Djava.library.path=${natives_directory}", vars));
                arguments.Add(Substitute("-Dminecraft.launcher.brand=${launcher_name}", vars));
                arguments.Add(Substitute("-Dminecraft.launcher.version=${launcher_version}", vars));
                arguments.Add("-cp");
                arguments.Add(classpath);
            }
            else
            {
                ExpandArgumentArray(arguments, JsonFields.Nav(info.Arguments, "jvm"), features, vars);
            }

            var gameArguments = new List<string>();
            if (info.UsesLegacyArguments)
            {
                var legacyTokens = new List<string>();
                AddSplitArguments(legacyTokens, info.LegacyArguments);
                for (int i = 0; i < legacyTokens.Count; i++)
                {
                    gameArguments.Add(Substitute(legacyTokens[i], vars));
                }
            }
            else
            {
                ExpandArgumentArray(gameArguments, JsonFields.Nav(info.Arguments, "game"), features, vars);
            }

            AddSplitArguments(gameArguments, options.ExtraGameArgs);
            if (!string.IsNullOrEmpty(options.QuickPlayTarget) && QuickPlayService.IsSupportedRelease(info))
            {
                if (string.Equals(options.QuickPlayMode, QuickPlayService.ModeSingleplayer, StringComparison.Ordinal))
                {
                    gameArguments.Add("--quickPlaySingleplayer");
                    gameArguments.Add(options.QuickPlayTarget);
                }
                else if (string.Equals(options.QuickPlayMode, QuickPlayService.ModeMultiplayer, StringComparison.Ordinal))
                {
                    gameArguments.Add("--quickPlayMultiplayer");
                    gameArguments.Add(options.QuickPlayTarget);
                }
            }

            if (!string.IsNullOrEmpty(options.WindowTitle) && !gameArguments.Contains("--title"))
            {
                gameArguments.Add("--title");
                gameArguments.Add(options.WindowTitle);
            }

            if (options.Fullscreen)
            {
                gameArguments.Add("--fullscreen");
            }
            else if (options.WindowWidth > 0 && options.WindowHeight > 0 && !gameArguments.Contains("--width"))
            {
                gameArguments.Add("--width");
                gameArguments.Add(options.WindowWidth.ToString());
                gameArguments.Add("--height");
                gameArguments.Add(options.WindowHeight.ToString());
            }

            arguments.Add(info.MainClass);
            arguments.AddRange(gameArguments);
            Log.Info("launch: arguments built");
            return arguments;
        }

        private const int WindowsCommandLineArgFileThreshold = 30000;

        public ProcessStartInfo BuildStartInfo(VersionInfo info, IGameSession session, string javaPath, LaunchOptions options)
        {
            string ignoredArgFile;
            return BuildStartInfo(info, session, javaPath, options, out ignoredArgFile);
        }

        private ProcessStartInfo BuildStartInfo(VersionInfo info, IGameSession session, string javaPath, LaunchOptions options, out string argFilePath)
        {
            if (string.IsNullOrEmpty(javaPath))
            {
                throw new ArgumentNullException("javaPath");
            }

            argFilePath = null;
            List<string> arguments = BuildArguments(info, session, options);
            var quoted = new List<string>(arguments.Count);
            for (int i = 0; i < arguments.Count; i++)
            {
                quoted.Add(QuoteArg(arguments[i]));
            }

            string workingDirectory = ResolveGameDirectory(new GameRepo(GameDir), info);
            string argumentString = string.Join(" ", quoted);
            if (PlatformInfo.IsWindows && argumentString.Length > WindowsCommandLineArgFileThreshold && info.JavaMajor >= 9)
            {
                argumentString = WriteArgFile(quoted, out argFilePath);
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = javaPath,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                Arguments = argumentString,
            };

            startInfo.EnvironmentVariables.Remove("JAVA_TOOL_OPTIONS");
            startInfo.EnvironmentVariables.Remove("_JAVA_OPTIONS");
            startInfo.EnvironmentVariables.Remove("JDK_JAVA_OPTIONS");
            return startInfo;
        }

        private static string WriteArgFile(List<string> quotedArguments, out string argFilePath)
        {
            argFilePath = Path.Combine(Path.GetTempPath(), "ml-args-" + Guid.NewGuid().ToString("N") + ".txt");
            var content = new StringBuilder();
            for (int i = 0; i < quotedArguments.Count; i++)
            {
                content.AppendLine(quotedArguments[i].Replace("\\", "\\\\"));
            }

            try
            {
                File.WriteAllText(argFilePath, content.ToString(), new UTF8Encoding(false));
                PrivateFileAcl.RestrictToCurrentUser(argFilePath);
                return "@" + QuoteArg(argFilePath);
            }
            catch
            {
                TryDeleteArgFile(argFilePath);
                argFilePath = null;
                throw;
            }
        }

        private static void TryDeleteArgFile(string argFilePath)
        {
            if (string.IsNullOrEmpty(argFilePath))
            {
                return;
            }

            try
            {
                if (File.Exists(argFilePath))
                {
                    File.Delete(argFilePath);
                }
            }
            catch (Exception ex)
            {
                Log.Warn("delete argfile failed: " + ex.Message);
            }
        }

        private static void EnsureZgcSupported(VersionInfo info, LaunchOptions options)
        {
            if (info == null || info.JavaMajor >= MinimumZgcJavaMajor)
            {
                return;
            }

            List<string> extraJvmArgs = SplitArguments(options == null ? null : options.ExtraJvmArgs);
            bool selectedZgc = !HasExplicitGc(extraJvmArgs)
                && string.Equals(NormalizeGc(options == null ? null : options.Gc), GcZ, StringComparison.Ordinal);
            for (int i = 0; !selectedZgc && i < extraJvmArgs.Count; i++)
            {
                selectedZgc = string.Equals(extraJvmArgs[i], "-XX:+UseZGC", StringComparison.OrdinalIgnoreCase);
            }

            if (selectedZgc)
            {
                throw new InvalidOperationException("-XX:+UseZGC: " + L.VersionSettings.GcHintZ);
            }
        }

        public RunningGame Launch(VersionInfo info, IGameSession session, string javaPath, LaunchOptions options)
        {
            return Launch(info, session, javaPath, options, CancellationToken.None);
        }

        public RunningGame Launch(VersionInfo info, IGameSession session, string javaPath, LaunchOptions options, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureZgcSupported(info, options);
            Log.Info("launch: extracting natives");
            NativesExtractor.EnsureCurrentPlatform(new GameRepo(GameDir), info, false);
            cancellationToken.ThrowIfCancellationRequested();
            Log.Info("launch: natives ready");
            string argFilePath;
            ProcessStartInfo startInfo = BuildStartInfo(info, session, javaPath, options, out argFilePath);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                return LaunchWithStartInfo(info, session, startInfo, argFilePath, options, cancellationToken);
            }
            catch
            {
                TryDeleteArgFile(argFilePath);
                throw;
            }
        }

        private RunningGame LaunchWithStartInfo(VersionInfo info, IGameSession session, ProcessStartInfo startInfo, string argFilePath, LaunchOptions options, CancellationToken cancellationToken)
        {
            List<string> arguments = BuildArguments(info, session, options);
            string logPath = Path.Combine(startInfo.WorkingDirectory, "logs", "ml-launch-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".log");
            Directory.CreateDirectory(Path.GetDirectoryName(logPath));

            var completion = new TaskCompletionSource<int>();
            var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            var running = new RunningGame(process, completion.Task, DateTime.Now, logPath);
            var writer = new StreamWriter(new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
            bool logClosed = false;

            process.OutputDataReceived += (sender, args) => WriteOutputLine(writer, running, args.Data, () => logClosed);
            process.ErrorDataReceived += (sender, args) => WriteOutputLine(writer, running, args.Data, () => logClosed);
            process.Exited += (sender, args) =>
            {
                int code = 0;
                try
                {
                    process.WaitForExit();
                    code = process.ExitCode;
                }
                catch (Exception ex)
                {
                    Log.Warn("read exit code failed: " + ex.Message);
                }

                lock (ActiveWorkingDirectoriesLock)
                {
                    ActiveWorkingDirectories.Remove(startInfo.WorkingDirectory);
                }

                lock (writer)
                {
                    logClosed = true;
                    try
                    {
                        writer.Flush();
                        writer.Dispose();
                    }
                    catch (Exception)
                    {
                    }
                }

                TryDeleteArgFile(argFilePath);

                try
                {
                    process.Dispose();
                }
                catch (Exception)
                {
                }

                if (code == 0)
                {
                    Log.Info("game exited normally, log: " + logPath);
                }
                else
                {
                    Log.Warn("game exited with code " + code + ", log: " + logPath);
                }

                completion.TrySetResult(code);
            };

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                GameLanguage.EnsureSystemLanguage(startInfo.WorkingDirectory, info.ReleaseTime);
                cancellationToken.ThrowIfCancellationRequested();
                lock (ActiveWorkingDirectoriesLock)
                {
                    ActiveWorkingDirectories.Add(startInfo.WorkingDirectory);
                }

                if (!process.Start())
                {
                    throw new InvalidOperationException(L.Launch.StartFailed);
                }
            }
            catch
            {
                lock (ActiveWorkingDirectoriesLock)
                {
                    ActiveWorkingDirectories.Remove(startInfo.WorkingDirectory);
                }

                TryDeleteArgFile(argFilePath);
                writer.Dispose();
                process.Dispose();
                throw;
            }

            Log.Info("launch command: " + MaskCommandLine(string.Join(" ", arguments), session.AccessToken));
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return running;
        }

        public Task<RunningGame> LaunchAsync(VersionInfo info, IGameSession session, string javaPath, LaunchOptions options)
        {
            return LaunchAsync(info, session, javaPath, options, CancellationToken.None);
        }

        public async Task<RunningGame> LaunchAsync(VersionInfo info, IGameSession session, string javaPath, LaunchOptions options, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var authServer = session as IAuthServerSession;
            if (AuthlibInjector != null && authServer != null && !string.IsNullOrEmpty(authServer.AuthServerUrl))
            {
                await AuthlibInjector.EnsureJarAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return await Task.Run(() => Launch(info, session, javaPath, options, cancellationToken), cancellationToken).ConfigureAwait(false);
        }

        internal static bool IsGameRunningForSavesDirectory(string savesDir)
        {
            if (string.IsNullOrEmpty(savesDir))
            {
                return false;
            }

            string fullSavesDir = Path.GetFullPath(savesDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            lock (ActiveWorkingDirectoriesLock)
            {
                foreach (string workingDirectory in ActiveWorkingDirectories)
                {
                    string candidate = Path.Combine(workingDirectory, "saves").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(candidate, fullSavesDir, PlatformInfo.PathComparison))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public string BuildScriptText(ProcessStartInfo startInfo, bool windowsStyle)
        {
            if (startInfo == null)
            {
                throw new ArgumentNullException("startInfo");
            }

            if (windowsStyle)
            {
                EnsureNoCmdLineBreaks(startInfo.FileName);
                EnsureNoCmdLineBreaks(startInfo.WorkingDirectory);
                EnsureNoCmdLineBreaks(startInfo.Arguments);
            }

            var builder = new StringBuilder();
            List<string> arguments = SplitWindowsCommandLine(startInfo.Arguments);
            string logPath = "ml-script-" + Guid.NewGuid().ToString("N") + ".log";
            if (windowsStyle)
            {
                var command = new StringBuilder(QuoteCmd(startInfo.FileName));
                for (int i = 0; i < arguments.Count; i++)
                {
                    command.Append(' ').Append(QuoteCmd(arguments[i]));
                }

                builder.AppendLine("@echo off");
                builder.AppendLine("setlocal DisableDelayedExpansion");
                builder.AppendLine("rem " + L.Launch.ScriptTokenWarning);
                builder.AppendLine("cd /d " + QuoteCmd(startInfo.WorkingDirectory));
                builder.AppendLine("if not exist " + QuoteCmd("logs") + " mkdir " + QuoteCmd("logs"));
                builder.AppendLine(command + " > " + QuoteCmd(Path.Combine("logs", logPath)) + " 2>&1");
                builder.AppendLine("pause");
            }
            else
            {
                var command = new StringBuilder(QuotePosix(startInfo.FileName));
                for (int i = 0; i < arguments.Count; i++)
                {
                    command.Append(' ').Append(QuotePosix(arguments[i]));
                }

                builder.AppendLine("#!/bin/sh");
                builder.AppendLine("# " + L.Launch.ScriptTokenWarning);
                builder.AppendLine("cd " + QuotePosix(startInfo.WorkingDirectory));
                builder.AppendLine("mkdir -p " + QuotePosix("logs"));
                builder.AppendLine("exec " + command + " > " + QuotePosix(Path.Combine("logs", logPath)) + " 2>&1");
            }

            return builder.ToString();
        }

        private static void EnsureNoCmdLineBreaks(string value)
        {
            if (value != null && (value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0))
            {
                throw new ArgumentException("value", "value");
            }
        }

        private static string QuoteCmd(string value)
        {
            EnsureNoCmdLineBreaks(value);
            return QuoteWindows(value == null ? string.Empty : value, true).Replace("%", "%%");
        }

        private static string QuotePosix(string value)
        {
            return "'" + (value ?? string.Empty).Replace("'", "'\\''") + "'";
        }

        public void ExportScript(ProcessStartInfo startInfo, string path, bool windowsStyle)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentNullException("path");
            }

            // sh 用 LF；bat 用 CRLF，避免记事本类工具折行异常
            string newline = windowsStyle ? "\r\n" : "\n";
            string text = BuildScriptText(startInfo, windowsStyle).Replace("\r\n", "\n").Replace("\n", newline);
            byte[] content = new UTF8Encoding(false).GetBytes(text);
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(content, 0, content.Length);
            }

            if (!PlatformInfo.IsWindows)
            {
                PlatformInfo.RestrictToCurrentUser(path);
                PlatformInfo.SetExecutable(path);
            }
        }

        internal static void WriteOutputLine(StreamWriter writer, RunningGame running, string line)
        {
            WriteOutputLine(writer, running, line, null);
        }

        private static void WriteOutputLine(StreamWriter writer, RunningGame running, string line, Func<bool> isLogClosed)
        {
            if (line == null)
            {
                return;
            }

            lock (writer)
            {
                if (isLogClosed == null || !isLogClosed())
                {
                    try
                    {
                        writer.WriteLine(line);
                    }
                    catch (Exception)
                    {
                    }
                }
            }

            try
            {
                running.RaiseOutputLine(line);
            }
            catch (Exception)
            {
            }
        }

        private string BuildClasspath(GameRepo repo, VersionInfo info)
        {
            var entries = new List<string>();
            var seen = new HashSet<string>(PlatformInfo.PathComparer);
            VersionLoader mainLoader = GameRepo.DetectLoader(info.Json, repo.VersionsDir);
            bool deferOptiFine = mainLoader != VersionLoader.Vanilla && mainLoader != VersionLoader.OptiFine;
            var deferred = new List<RemoteFile>();
            for (int i = 0; i < info.Libraries.Count; i++)
            {
                Library lib = info.Libraries[i];
                if (lib.IsNative)
                {
                    continue;
                }

                RemoteFile artifact = lib.MainArtifact(repo.LibrariesDir);
                if (artifact == null)
                {
                    continue;
                }

                if (deferOptiFine && lib.Name != null && lib.Name.StartsWith("optifine:OptiFine:", StringComparison.Ordinal))
                {
                    deferred.Add(artifact);
                    continue;
                }

                if (seen.Add(artifact.LocalPath))
                {
                    entries.Add(artifact.LocalPath);
                }
            }

            string baseId = info.Chain[info.Chain.Count - 1];
            string versionJar = repo.VersionJarPath(baseId);
            if (File.Exists(versionJar))
            {
                seen.Add(versionJar);
                entries.Add(versionJar);
            }

            for (int i = 0; i < deferred.Count; i++)
            {
                if (seen.Add(deferred[i].LocalPath))
                {
                    entries.Add(deferred[i].LocalPath);
                }
            }

            return string.Join(Path.PathSeparator.ToString(), entries);
        }

        public string ResolveGameDirectory(VersionInfo info)
        {
            if (info == null)
            {
                throw new ArgumentNullException("info");
            }

            return ResolveGameDirectory(new GameRepo(GameDir), info);
        }

        private string ResolveGameDirectory(GameRepo repo, VersionInfo info)
        {
            VersionLoader loader = GameRepo.DetectLoader(info.Json, repo.VersionsDir);
            return ContentDirResolver.GetGameDir(repo, _settings, info.Id, loader);
        }

        private Dictionary<string, string> BuildVariables(GameRepo repo, VersionInfo info, IGameSession session, LaunchOptions options, string nativesDir, string classpath)
        {
            string launcherVersion = options.LauncherVersion;
            if (string.IsNullOrEmpty(launcherVersion))
            {
                launcherVersion = typeof(LaunchService).Assembly.GetName().Version.ToString();
            }

            string launcherName = string.IsNullOrEmpty(options.LauncherName) ? "MoonLauncher" : options.LauncherName;
            string legacyAssetsDir = ResolveLegacyAssetsDir(repo, info);
            string authSession = string.IsNullOrEmpty(session.AccessToken)
                ? string.Empty
                : "token:" + session.AccessToken + ":" + session.Uuid;
            return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "auth_player_name", session.PlayerName },
                { "version_name", info.Id },
                { "game_directory", ResolveGameDirectory(repo, info) },
                { "assets_root", repo.AssetsDir },
                { "game_assets", legacyAssetsDir },
                { "assets_index_name", info.AssetsId },
                { "auth_uuid", session.Uuid },
                { "auth_access_token", session.AccessToken },
                { "auth_session", authSession },
                { "auth_xuid", session.Xuid ?? string.Empty },
                { "clientid", "moonlauncher" },
                { "user_type", session.UserType },
                { "user_properties", "{}" },
                { "version_type", info.Type },
                { "natives_directory", nativesDir },
                { "launcher_name", launcherName },
                { "launcher_version", launcherVersion },
                { "classpath", classpath },
                { "classpath_separator", Path.PathSeparator.ToString() },
                { "library_directory", repo.LibrariesDir },
                { "resolution_width", options.WindowWidth > 0 ? options.WindowWidth.ToString() : "854" },
                { "resolution_height", options.WindowHeight > 0 ? options.WindowHeight.ToString() : "480" },
            };
        }

        private static string ResolveLegacyAssetsDir(GameRepo repo, VersionInfo info)
        {
            string assetsId = info.AssetsId;
            if (string.Equals(assetsId, "legacy", StringComparison.OrdinalIgnoreCase)
                || string.Equals(assetsId, "pre-1.6", StringComparison.OrdinalIgnoreCase))
            {
                return Path.Combine(repo.AssetsDir, "virtual", "legacy");
            }

            return repo.AssetsDir;
        }

        private static void ExpandArgumentArray(List<string> output, JNode array, Dictionary<string, bool> features, Dictionary<string, string> vars)
        {
            if (array == null || array.Type != JNodeType.Array)
            {
                return;
            }

            for (int i = 0; i < array.Count; i++)
            {
                JNode item = array.Get(i);
                if (item.Type == JNodeType.String)
                {
                    output.Add(Substitute(item.AsString(), vars));
                    continue;
                }

                if (item.Type != JNodeType.Object || !RulesAllow(JsonFields.Nav(item, "rules"), features))
                {
                    continue;
                }

                JNode value = JsonFields.Nav(item, "value");
                if (value == null)
                {
                    continue;
                }

                if (value.Type == JNodeType.String)
                {
                    output.Add(Substitute(value.AsString(), vars));
                }
                else if (value.Type == JNodeType.Array)
                {
                    for (int j = 0; j < value.Count; j++)
                    {
                        JNode part = value.Get(j);
                        if (part.Type == JNodeType.String)
                        {
                            output.Add(Substitute(part.AsString(), vars));
                        }
                    }
                }
            }
        }

        // 启动期 rules 要带 feature 状态（has_custom_resolution 等）；安装期的 LaunchRules 一律按未开启处理
        private static bool RulesAllow(JNode rules, Dictionary<string, bool> features)
        {
            if (rules == null || rules.Type != JNodeType.Array || rules.Count == 0)
            {
                return true;
            }

            bool allowed = false;
            for (int i = 0; i < rules.Count; i++)
            {
                JNode rule = rules.Get(i);
                if (RuleMatches(rule, features))
                {
                    allowed = string.Equals(JsonFields.String(rule, "action"), "allow", StringComparison.Ordinal);
                }
            }

            return allowed;
        }

        private static bool RuleMatches(JNode rule, Dictionary<string, bool> features)
        {
            JNode os = JsonFields.Nav(rule, "os");
            if (os != null)
            {
                string name = JsonFields.String(os, "name");
                if (name != null && !name.Equals(LaunchRules.CurrentOsName, StringComparison.Ordinal))
                {
                    return false;
                }

                string arch = JsonFields.String(os, "arch");
                if (arch != null && !ArchMatches(arch))
                {
                    return false;
                }
            }

            JNode ruleFeatures = JsonFields.Nav(rule, "features");
            if (ruleFeatures != null && ruleFeatures.Type == JNodeType.Object)
            {
                foreach (var pair in ruleFeatures.Properties())
                {
                    if (pair.Value == null || pair.Value.Type != JNodeType.Bool)
                    {
                        return false;
                    }

                    bool required = pair.Value.AsBool();
                    bool enabled;
                    bool actual = features.TryGetValue(pair.Key, out enabled) && enabled;
                    if (actual != required)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool ArchMatches(string ruleArch)
        {
            string normalized = (ruleArch ?? string.Empty).Trim().ToLowerInvariant();
            string current = PlatformInfo.Arch;
            if (normalized == "x86")
            {
                return current == "x86";
            }

            if (normalized == "x86_64" || normalized == "amd64" || normalized == "x64")
            {
                return current == "x64";
            }

            if (normalized == "arm64" || normalized == "aarch64")
            {
                return current == "arm64";
            }

            return string.Equals(normalized, current, StringComparison.Ordinal);
        }

        private static string Substitute(string text, Dictionary<string, string> vars)
        {
            int start = text.IndexOf("${", StringComparison.Ordinal);
            if (start < 0)
            {
                return text;
            }

            var builder = new StringBuilder(text.Length);
            int cursor = 0;
            while (start >= 0)
            {
                int end = text.IndexOf('}', start + 2);
                if (end < 0)
                {
                    break;
                }

                builder.Append(text, cursor, start - cursor);
                string name = text.Substring(start + 2, end - start - 2);
                string value;
                builder.Append(vars.TryGetValue(name, out value) ? value : text.Substring(start, end - start + 1));
                cursor = end + 1;
                start = text.IndexOf("${", cursor, StringComparison.Ordinal);
            }

            builder.Append(text, cursor, text.Length - cursor);
            return builder.ToString();
        }

        // 按空格切分并支持双引号成组；旧版 minecraftArguments 与设置里的附加参数共用
        internal static List<string> SplitArguments(string text)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(text))
            {
                return result;
            }

            var current = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '"')
                {
                    quoted = !quoted;
                    continue;
                }

                if (!quoted && char.IsWhiteSpace(c))
                {
                    if (current.Length > 0)
                    {
                        result.Add(current.ToString());
                        current.Length = 0;
                    }

                    continue;
                }

                current.Append(c);
            }

            if (current.Length > 0)
            {
                result.Add(current.ToString());
            }

            return result;
        }

        private static void AddSplitArguments(List<string> output, string text)
        {
            output.AddRange(SplitArguments(text));
        }

        // 未知或空值统一回退为跟随默认（G1GC）
        public static string NormalizeGc(string value)
        {
            string trimmed = (value ?? string.Empty).Trim();
            if (trimmed.Equals(GcG1, StringComparison.OrdinalIgnoreCase))
            {
                return GcG1;
            }

            if (trimmed.Equals(GcZ, StringComparison.OrdinalIgnoreCase))
            {
                return GcZ;
            }

            if (trimmed.Equals(GcShenandoah, StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("shenandoah", StringComparison.OrdinalIgnoreCase))
            {
                return GcShenandoah;
            }

            return GcDefault;
        }

        public static string ResolveGcArgument(string value)
        {
            switch (NormalizeGc(value))
            {
                case GcZ:
                    return "-XX:+UseZGC";
                case GcShenandoah:
                    return "-XX:+UseShenandoahGC";
                default:
                    return "-XX:+UseG1GC";
            }
        }

        private static bool HasExplicitGc(IList<string> tokens)
        {
            for (int i = 0; i < tokens.Count; i++)
            {
                if (ExplicitGcPattern.IsMatch(tokens[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddExtraJvmArguments(List<string> output, IList<string> tokens)
        {
            var seenGc = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < tokens.Count; i++)
            {
                string token = tokens[i];
                if (ExplicitGcPattern.IsMatch(token) && !seenGc.Add(token))
                {
                    continue;
                }

                output.Add(token);
            }
        }

        private static string QuoteArg(string arg)
        {
            return QuoteWindows(arg, false);
        }

        private static string QuoteWindows(string argument, bool always)
        {
            if (!always && argument.Length > 0 && argument.IndexOfAny(SpaceOrQuote) < 0)
            {
                return argument;
            }

            var result = new StringBuilder("\"");
            int slashes = 0;
            for (int i = 0; i < argument.Length; i++)
            {
                char c = argument[i];
                if (c == '\\')
                {
                    slashes++;
                    continue;
                }

                if (c == '"')
                {
                    result.Append('\\', slashes * 2 + 1);
                    result.Append('"');
                }
                else
                {
                    result.Append('\\', slashes);
                    result.Append(c);
                }

                slashes = 0;
            }

            result.Append('\\', slashes * 2);
            result.Append('"');
            return result.ToString();
        }

        private static List<string> SplitWindowsCommandLine(string command)
        {
            var result = new List<string>();
            var current = new StringBuilder();
            bool quoted = false;
            bool occupied = false;
            int slashes = 0;
            for (int i = 0; i < (command ?? string.Empty).Length; i++)
            {
                char c = command[i];
                if (c == '\\')
                {
                    slashes++;
                    occupied = true;
                    continue;
                }

                if (c == '"')
                {
                    current.Append('\\', slashes / 2);
                    if (slashes % 2 == 0)
                    {
                        quoted = !quoted;
                    }
                    else
                    {
                        current.Append('"');
                    }

                    slashes = 0;
                    occupied = true;
                    continue;
                }

                current.Append('\\', slashes);
                slashes = 0;
                if (char.IsWhiteSpace(c) && !quoted)
                {
                    if (occupied)
                    {
                        result.Add(current.ToString());
                        current.Length = 0;
                        occupied = false;
                    }

                    continue;
                }

                current.Append(c);
                occupied = true;
            }

            current.Append('\\', slashes);
            if (occupied)
            {
                result.Add(current.ToString());
            }

            return result;
        }

        private static readonly char[] SpaceOrQuote = { ' ', '\t', '"' };

        // 命令行进日志前遮掉访问令牌
        internal static string MaskCommandLine(string command, string accessToken)
        {
            if (string.IsNullOrEmpty(accessToken) || accessToken == "0")
            {
                return command;
            }

            return command.Replace(accessToken, "********");
        }
    }
}
