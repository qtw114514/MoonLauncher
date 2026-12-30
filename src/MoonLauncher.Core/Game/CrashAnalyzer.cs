using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game
{
    public sealed class CrashAnalyzer
    {
        private const int MaxCauses = 3;
        private const int LatestLogTailBytes = 256 * 1024;

        private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);

        // UnsupportedClassVersionError: net/foo/Bar has been compiled by a more recent version ... (class file version 65.0)
        private static readonly Regex ReClassVersion = new Regex(
            @"UnsupportedClassVersionError:?\s*([\w$/.]+)?[^\r\n]*?(?:class file version (\d+)(?:\.\d+)?|Unsupported major\.minor version (\d+))",
            RegexOptions.CultureInvariant, RegexTimeout);

        private static readonly Regex ReRequiresJava = new Regex(
            @"(?:requires?|needs?)\s+(?:at least\s+)?Java\s*(\d{1,2})\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);

        // Fabric: Mod 'Sodium Extra' (sodium-extra) 0.5.4 requires version 0.28.1 or later of mod 'sodium', which is missing!
        private static readonly Regex ReFabricMissing = new Regex(
            @"Mod '([^'\r\n]+)' \(([^)\r\n]+)\)[^\r\n]*? requires [^\r\n]*? of mod '([^'\r\n]+)', which is missing",
            RegexOptions.CultureInvariant, RegexTimeout);

        // Forge 1.13+: Mod ID: 'flywheel', Requested by: 'create', Expected range: '[1.0,)', Actual version: 'MISSING'
        private static readonly Regex ReForgeDep = new Regex(
            @"Mod ID: '([^']+)', Requested by: '([^']+)', Expected range: '([^']*)', Actual version: '([^']*)'",
            RegexOptions.CultureInvariant, RegexTimeout);

        // Fabric loader 旧版: Could not find required mod: sodium-extra requires {sodium @ [0.4.0]}
        private static readonly Regex ReFabricOld = new Regex(
            @"Could not find required mod: (\S+) requires \{(\S+) @ \[([^\]]*)\]\}",
            RegexOptions.CultureInvariant, RegexTimeout);

        // Forge 1.12: MissingModsException: Mod journeymap (5.5.2) requires [Forge@[14.23.5.2768,)]
        private static readonly Regex ReForge112 = new Regex(
            @"MissingModsException: Mod (\S+) \(([^)]+)\) requires \[([^\]]+)\]",
            RegexOptions.CultureInvariant, RegexTimeout);

        // 依赖列表形如 Forge@[14.23.5.2768,)]，版本范围里的逗号会干扰 Split(',')
        private static readonly Regex ReDepId = new Regex(
            @"^\w[\w\-]*",
            RegexOptions.CultureInvariant, RegexTimeout);

        private static readonly Regex ReForgeDuplicate = new Regex(
            @"Mod ID: '([^']+)' from mod files:",
            RegexOptions.CultureInvariant, RegexTimeout);

        private static readonly Regex Re112Duplicate = new Regex(
            @"Found a duplicate mod (\S+)",
            RegexOptions.CultureInvariant, RegexTimeout);

        private static readonly Regex ReMixinMod = new Regex(
            @"Mixin apply for mod (\S+)",
            RegexOptions.CultureInvariant, RegexTimeout);

        private static readonly Regex ReMixinConfig = new Regex(
            @"(?<![\w\-.])([\w\-.]+)\.mixins?\.json",
            RegexOptions.CultureInvariant, RegexTimeout);

        private static readonly Regex ReDescription = new Regex(
            @"---- Minecraft Crash Report ----[\s\S]{0,2000}?Description: ([^\r\n]*)",
            RegexOptions.CultureInvariant, RegexTimeout);

        private static readonly Regex ReMixinSubsystem = new Regex(
            @"(?:Required mixin config\s+)?([^\s/:]+\.mixins?\.json) requires mixin subsystem version ([\d.]+)(?: but ([\d.]+) was found)?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);

        private static readonly Regex ReUncaughtException = new Regex(
            @"(?:Caused by:\s*|Exception in thread ""[^""]+""\s*|uncaughtException:\d+\]\s*:\s*)([\w.$]*(?:Exception|Error)\b[^\r\n]*)",
            RegexOptions.CultureInvariant, RegexTimeout);

        public CrashReport Analyze(string logText)
        {
            string text = logText ?? string.Empty;
            var entries = new List<Entry>();

            DetectJavaVersion(text, entries);
            DetectMemory(text, entries);
            DetectMissingDependency(text, entries);
            DetectModConflict(text, entries);
            DetectGraphicsDriver(text, entries);

            var report = new CrashReport { Title = L.Crash.Title };

            if (entries.Count == 0)
            {
                AddUnknown(text, report);
                return report;
            }

            int count = Math.Min(entries.Count, MaxCauses);
            for (int i = 0; i < count; i++)
            {
                report.Causes.Add(entries[i].Cause);
                foreach (string suggestion in entries[i].Suggestions)
                {
                    if (!report.Suggestions.Contains(suggestion))
                    {
                        report.Suggestions.Add(suggestion);
                    }
                }
            }

            return report;
        }

        // 没有 crash-report 时退回 logs/latest.log 尾部
        public CrashReport AnalyzeLatest(string gameDir)
        {
            return AnalyzeLatest(gameDir, DateTime.MinValue);
        }

        // notBeforeUtc 之前的 crash 报告是上次启动的残留，忽略
        public CrashReport AnalyzeLatest(string gameDir, DateTime notBeforeUtc)
        {
            string sourcePath;
            string text = ReadLatestCrashLog(gameDir, notBeforeUtc, out sourcePath);
            if (text == null)
            {
                var report = new CrashReport { Title = L.Crash.Title };
                AddUnknown(null, report);
                return report;
            }

            CrashReport result = Analyze(text);
            result.SourceLogName = sourcePath == null ? null : Path.GetFileName(sourcePath);
            result.LogText = text;
            return result;
        }

        private static string ReadLatestCrashLog(string gameDir, DateTime notBeforeUtc, out string sourcePath)
        {
            sourcePath = null;
            if (string.IsNullOrEmpty(gameDir))
            {
                return null;
            }

            string crashDir = Path.Combine(gameDir, "crash-reports");
            string newest = null;
            DateTime newestWrite = DateTime.MinValue;
            try
            {
                foreach (string file in Directory.GetFiles(crashDir, "crash-*.txt"))
                {
                    DateTime write = File.GetLastWriteTimeUtc(file);
                    if (write < notBeforeUtc)
                    {
                        continue;
                    }

                    if (write > newestWrite)
                    {
                        newestWrite = write;
                        newest = file;
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            if (newest != null)
            {
                try
                {
                    string content = File.ReadAllText(newest);
                    sourcePath = newest;
                    return content;
                }
                catch (IOException)
                {
                    return null;
                }
                catch (UnauthorizedAccessException)
                {
                    return null;
                }
            }

            string latest = Path.Combine(gameDir, "logs", "latest.log");
            try
            {
                if (!File.Exists(latest) || File.GetLastWriteTimeUtc(latest) < notBeforeUtc)
                {
                    return null;
                }

                string content = ReadTail(latest, LatestLogTailBytes);
                if (content != null)
                {
                    sourcePath = latest;
                }

                return content;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private static string ReadTail(string path, int maxBytes)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                long offset = Math.Max(0, stream.Length - maxBytes);
                stream.Seek(offset, SeekOrigin.Begin);
                var bytes = new byte[stream.Length - offset];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = stream.Read(bytes, read, bytes.Length - read);
                    if (n == 0)
                    {
                        break;
                    }

                    read += n;
                }

                string text = Encoding.UTF8.GetString(bytes, 0, read);
                if (offset > 0)
                {
                    // 从文件中间开始读，第一行可能是被切断的半个行
                    int newline = text.IndexOf('\n');
                    return newline >= 0 ? text.Substring(newline + 1) : string.Empty;
                }

                return text;
            }
        }

        private sealed class Entry
        {
            public CrashCause Cause;
            public string[] Suggestions = new string[0];
        }

        private static Entry Create(CrashCauseKind kind, string message, string details, params string[] suggestions)
        {
            return new Entry
            {
                Cause = new CrashCause { Kind = kind, Message = message, Details = details },
                Suggestions = suggestions,
            };
        }

        private static string LineAt(string text, int index)
        {
            int start = text.LastIndexOf('\n', index) + 1;
            int end = text.IndexOf('\n', index);
            if (end < 0)
            {
                end = text.Length;
            }

            string line = text.Substring(start, end - start).Trim().TrimEnd('\r');
            return line.Length > 400 ? line.Substring(0, 400) : line;
        }

        private static bool Contains(string text, string value)
        {
            return text.IndexOf(value, StringComparison.Ordinal) >= 0;
        }

        private static Match SafeMatch(Regex regex, string text)
        {
            try
            {
                return regex.Match(text);
            }
            catch (RegexMatchTimeoutException)
            {
                return Match.Empty;
            }
        }

        private static MatchCollection SafeMatches(Regex regex, string text)
        {
            try
            {
                return regex.Matches(text);
            }
            catch (RegexMatchTimeoutException)
            {
                return Regex.Matches(string.Empty, "a^");
            }
        }

        // class file major version = Java 主版本 + 44，见 JVM 规范 §4.1 class file version（52 对应 8、55 对应 11、61 对应 17、65 对应 21）
        private static int ClassVersionToJava(int classVersion)
        {
            int major = classVersion - 44;
            return major >= 8 && major <= 40 ? major : 0;
        }

        private void DetectJavaVersion(string text, List<Entry> entries)
        {
            var match = SafeMatch(ReClassVersion, text);
            int need = 0;
            string who = null;
            string details = null;

            if (match.Success)
            {
                string versionText = match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
                int classVersion;
                if (int.TryParse(versionText, out classVersion))
                {
                    need = ClassVersionToJava(classVersion);
                }

                if (match.Groups[1].Success)
                {
                    string className = match.Groups[1].Value.Replace('/', '.');
                    bool isGame = className.StartsWith("net.minecraft.", StringComparison.Ordinal)
                        || className.StartsWith("com.mojang.", StringComparison.Ordinal);
                    who = isGame ? L.Crash.ActorGame : string.Format(L.Crash.ActorMod, className);
                }

                details = LineAt(text, match.Index);
            }
            else
            {
                foreach (Match m in SafeMatches(ReRequiresJava, text))
                {
                    int n;
                    if (int.TryParse(m.Groups[1].Value, out n) && n > need && n >= 8 && n <= 40)
                    {
                        need = n;
                        details = LineAt(text, m.Index);
                    }
                }
            }

            if (need == 0)
            {
                return;
            }

            string message = who != null
                ? string.Format(L.Crash.MessageJavaRequired, who, need)
                : string.Format(L.Crash.MessageJavaRequiredUnknown, need);
            entries.Add(Create(CrashCauseKind.JavaVersion, message, details, L.Crash.SuggestAutoPickJava));
        }

        private void DetectMemory(string text, List<Entry> entries)
        {
            if (Contains(text, "Could not reserve enough space"))
            {
                int index = text.IndexOf("Could not reserve enough space", StringComparison.Ordinal);
                entries.Add(Create(
                    CrashCauseKind.Memory,
                    L.Crash.MessageMemoryReserve,
                    LineAt(text, index),
                    L.Crash.SuggestMemoryDecrease));
                return;
            }

            if (Contains(text, "java.lang.OutOfMemoryError")
                || Contains(text, "Out of Memory")
                || Contains(text, "There is insufficient memory for the Java Runtime Environment")
                || Contains(text, "Native memory allocation")
                || Contains(text, "GC overhead limit exceeded"))
            {
                int index = text.IndexOf("OutOfMemory", StringComparison.Ordinal);
                if (index < 0)
                {
                    index = text.IndexOf("Out of Memory", StringComparison.Ordinal);
                }

                entries.Add(Create(
                    CrashCauseKind.Memory,
                    L.Crash.MessageMemory,
                    index >= 0 ? LineAt(text, index) : null,
                    L.Crash.SuggestMemoryIncrease));
            }
        }

        private void DetectMissingDependency(string text, List<Entry> entries)
        {
            bool header = Contains(text, "Missing or unsupported mandatory dependencies")
                || Contains(text, "Mod resolution failed")
                || Contains(text, "Incompatible mods found")
                || Contains(text, "Could not find required mod:");

            var found = new List<Entry>();

            foreach (Match m in SafeMatches(ReFabricMissing, text))
            {
                found.Add(Create(
                    CrashCauseKind.MissingDependency,
                    string.Format(L.Crash.MessageDependencyMissing, m.Groups[1].Value, m.Groups[3].Value),
                    LineAt(text, m.Index),
                    string.Format(L.Crash.SuggestInstallDependency, m.Groups[3].Value)));
            }

            foreach (Match m in SafeMatches(ReForgeDep, text))
            {
                bool missing = m.Groups[4].Value.IndexOf("MISSING", StringComparison.OrdinalIgnoreCase) >= 0
                    || m.Groups[4].Value.Length == 0;
                if (missing)
                {
                    found.Add(Create(
                        CrashCauseKind.MissingDependency,
                        string.Format(L.Crash.MessageDependencyMissing, m.Groups[2].Value, m.Groups[1].Value),
                        LineAt(text, m.Index),
                        string.Format(L.Crash.SuggestInstallDependency, m.Groups[1].Value)));
                }
                else
                {
                    found.Add(Create(
                        CrashCauseKind.MissingDependency,
                        string.Format(L.Crash.MessageDependencyVersion, m.Groups[2].Value, m.Groups[1].Value, m.Groups[3].Value),
                        LineAt(text, m.Index),
                        string.Format(L.Crash.SuggestUpdateDependency, m.Groups[1].Value)));
                }
            }

            foreach (Match m in SafeMatches(ReFabricOld, text))
            {
                found.Add(Create(
                    CrashCauseKind.MissingDependency,
                    string.Format(L.Crash.MessageDependencyMissing, m.Groups[1].Value, m.Groups[2].Value),
                    LineAt(text, m.Index),
                    string.Format(L.Crash.SuggestInstallDependency, m.Groups[2].Value)));
            }

            foreach (Match m in SafeMatches(ReForge112, text))
            {
                foreach (string dep in m.Groups[3].Value.Split(','))
                {
                    Match idMatch = SafeMatch(ReDepId, dep.Trim());
                    if (!idMatch.Success)
                    {
                        continue;
                    }

                    string id = idMatch.Value;
                    found.Add(Create(
                        CrashCauseKind.MissingDependency,
                        string.Format(L.Crash.MessageDependencyMissing, m.Groups[1].Value, id),
                        LineAt(text, m.Index),
                        string.Format(L.Crash.SuggestInstallDependency, id)));
                }
            }

            entries.AddRange(found);

            if (found.Count == 0 && header)
            {
                entries.Add(Create(
                    CrashCauseKind.MissingDependency,
                    L.Crash.MessageDependencyUnknown,
                    null,
                    L.Crash.SuggestResolveDependencies));
            }
        }

        private void DetectModConflict(string text, List<Entry> entries)
        {
            int patchConflict = text.IndexOf("binary discrepency", StringComparison.OrdinalIgnoreCase);
            if (patchConflict >= 0 && Contains(text, "Checksum on disk is"))
            {
                entries.Add(Create(
                    CrashCauseKind.ModConflict,
                    L.Crash.MessageOptiFineForgePatch,
                    LineAt(text, patchConflict),
                    L.Crash.SuggestReinstallOptiFine));
            }

            Match subsystem = SafeMatch(ReMixinSubsystem, text);
            if (subsystem.Success)
            {
                string mod = ModNameFromMixinConfig(subsystem.Groups[1].Value);
                string required = subsystem.Groups[2].Value;
                string found = subsystem.Groups[3].Success ? subsystem.Groups[3].Value : "?";
                entries.Add(Create(
                    CrashCauseKind.ModConflict,
                    string.Format(L.Crash.MessageMixinVersion, mod, required, found),
                    LineAt(text, subsystem.Index),
                    string.Format(L.Crash.SuggestFixMixinVersion, mod)));
                return;
            }

            bool duplicateHeader = Contains(text, "DuplicateModsFoundException")
                || Contains(text, "Found a duplicate mod")
                || Contains(text, "Duplicate mandatory mods");
            MatchCollection forgeDups = SafeMatches(ReForgeDuplicate, text);
            if (forgeDups.Count > 0)
            {
                duplicateHeader = true;
            }

            if (duplicateHeader)
            {
                string mod = null;
                Match dup = SafeMatch(Re112Duplicate, text);
                if (dup.Success)
                {
                    mod = dup.Groups[1].Value;
                }
                else if (forgeDups.Count > 0)
                {
                    mod = forgeDups[0].Groups[1].Value;
                }

                if (mod != null)
                {
                    entries.Add(Create(
                        CrashCauseKind.ModConflict,
                        string.Format(L.Crash.MessageDuplicateMod, mod),
                        null,
                        string.Format(L.Crash.SuggestRemoveDuplicate, mod)));
                }
            }

            bool mixin = Contains(text, "Mixin apply")
                || Contains(text, "Critical injection failure")
                || Contains(text, "InvalidInjectionException");
            if (mixin)
            {
                string mod = null;
                Match mm = SafeMatch(ReMixinMod, text);
                if (mm.Success)
                {
                    mod = mm.Groups[1].Value;
                }
                else
                {
                    Match cfg = SafeMatch(ReMixinConfig, text);
                    if (cfg.Success)
                    {
                        mod = cfg.Groups[1].Value;
                    }
                }

                string message = mod != null
                    ? string.Format(L.Crash.MessageMixinConflict, mod)
                    : L.Crash.MessageMixinUnknown;
                string suggestion = mod != null
                    ? string.Format(L.Crash.SuggestUpdateOrRemoveMod, mod)
                    : L.Crash.SuggestCheckRecentMods;
                entries.Add(Create(CrashCauseKind.ModConflict, message, null, suggestion));
            }
        }

        private void DetectGraphicsDriver(string text, List<Entry> entries)
        {
            string[] keys =
            {
                "GLFW error 65543",
                "GLFW error 65542",
                "Pixel format not accelerated",
                "The driver does not appear to support OpenGL",
            };

            string details = null;
            foreach (string key in keys)
            {
                int index = text.IndexOf(key, StringComparison.Ordinal);
                if (index >= 0)
                {
                    details = LineAt(text, index);
                    break;
                }
            }

            if (details == null && !Contains(text, "Couldn't set pixel format")
                && text.IndexOf("OpenGL 3.2", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return;
            }

            entries.Add(Create(
                CrashCauseKind.GraphicsDriver,
                L.Crash.MessageGraphics,
                details,
                L.Crash.SuggestUpdateDriver,
                L.Crash.SuggestDedicatedGpu));
        }

        public CrashReport AnalyzeLaunchFile(string logPath)
        {
            string text = null;
            try
            {
                if (!string.IsNullOrEmpty(logPath) && File.Exists(logPath))
                {
                    text = CrashLogExporter.ReadTail(logPath, LatestLogTailBytes);
                }
            }
            catch (Exception)
            {
            }

            CrashReport result = Analyze(text ?? string.Empty);
            result.LogText = text ?? string.Empty;
            if (result.SourceLogName == null && !string.IsNullOrEmpty(logPath))
            {
                result.SourceLogName = Path.GetFileName(logPath);
            }

            return result;
        }

        public string BuildConciseReason(CrashReport report, int exitCode = 0, string launchLogText = null)
        {
            if (report == null)
            {
                return TrimTo50(L.Crash.ConciseUnknown);
            }

            CrashCause cause = null;
            if (report.Causes != null)
            {
                for (int i = 0; i < report.Causes.Count; i++)
                {
                    if (report.Causes[i] != null && report.Causes[i].Kind != CrashCauseKind.Unknown)
                    {
                        cause = report.Causes[i];
                        break;
                    }
                }
            }

            if (cause == null)
            {
                return BuildUnknownConcise(report, exitCode, launchLogText);
            }

            string details = cause.Details ?? string.Empty;
            string message = cause.Message ?? string.Empty;
            string combined = message + "\n" + details + "\n" + (launchLogText ?? string.Empty) + "\n" + (report.LogText ?? string.Empty);
            switch (cause.Kind)
            {
                case CrashCauseKind.Memory:
                    if (combined.IndexOf("Metaspace", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return TrimTo50(L.Crash.ConciseMemoryMetaspace);
                    }

                    if (combined.IndexOf("Could not reserve enough space", StringComparison.OrdinalIgnoreCase) >= 0
                        || string.Equals(message, L.Crash.MessageMemoryReserve, StringComparison.Ordinal))
                    {
                        return TrimTo50(L.Crash.ConciseMemoryReserve);
                    }

                    return TrimTo50(L.Crash.ConciseMemoryHeap);
                case CrashCauseKind.JavaVersion:
                    Match java = SafeMatch(new Regex(@"Java\s*(\d{1,2})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout), combined);
                    string required = java.Success ? "Java " + java.Groups[1].Value : "Java";
                    return TrimTo50(string.Format(L.Crash.ConciseJavaVersion, required));
                case CrashCauseKind.MissingDependency:
                    string dependency = ExtractConciseToken(combined, true);
                    return TrimTo50(dependency.Length > 0
                        ? string.Format(L.Crash.ConciseMissingDependency, dependency)
                        : L.Crash.ConciseMissingDependencyUnknown);
                case CrashCauseKind.ModConflict:
                    string mod = ExtractConflictName(message, details);
                    return TrimTo50(string.Format(L.Crash.ConciseModConflict, mod.Length > 0 ? mod : "Mixin"));
                case CrashCauseKind.GraphicsDriver:
                    return TrimTo50(L.Crash.ConciseGraphicsDriver);
                default:
                    return BuildUnknownConcise(report, exitCode, launchLogText);
            }
        }

        private static string BuildUnknownConcise(CrashReport report, int exitCode, string launchLogText)
        {
            string primary = launchLogText ?? string.Empty;
            if (report.Causes != null && report.Causes.Count > 0 && !string.IsNullOrEmpty(report.Causes[0].Details))
            {
                primary = report.Causes[0].Details;
            }
            else if (string.IsNullOrEmpty(primary))
            {
                primary = report.LogText ?? string.Empty;
            }

            MatchCollection matches = SafeMatches(
                new Regex(@"([\w.$]*(?:Exception|Error))\b(?:\s*:\s*([^\r\n]+))?", RegexOptions.CultureInvariant, RegexTimeout),
                primary);
            for (int i = matches.Count - 1; i >= 0; i--)
            {
                string fullType = matches[i].Groups[1].Value;
                int dot = fullType.LastIndexOf('.');
                string simple = CleanConciseFragment(dot >= 0 ? fullType.Substring(dot + 1) : fullType, 24);
                string detail = CleanConciseFragment(matches[i].Groups[2].Success ? matches[i].Groups[2].Value : string.Empty, 16);
                if (simple.Length > 0)
                {
                    return TrimTo50(string.Format(L.Crash.ConciseException, simple, detail));
                }
            }

            if (exitCode != 0)
            {
                return TrimTo50(string.Format(L.Crash.ConciseExitCode, exitCode));
            }

            return TrimTo50(L.Crash.ConciseUnknown);
        }

        private static string ExtractConciseToken(string text, bool dependency)
        {
            string[] patterns = dependency
                ? new[]
                {
                    "缺少前置 Mod「([^」]+)」",
                    "required mod \"([^\"]+)\"",
                    "of mod '([^']+)', which is missing",
                    "Mod ID: '([^']+)'",
                    "requires \\{(\\S+) @",
                }
                : new string[0];
            for (int i = 0; i < patterns.Length; i++)
            {
                Match match = SafeMatch(new Regex(patterns[i], RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout), text);
                if (match.Success)
                {
                    string value = CleanConciseFragment(match.Groups[1].Value, 18);
                    if (value.Length > 0)
                    {
                        return value;
                    }
                }
            }

            MatchCollection tokens = SafeMatches(new Regex(@"[A-Za-z0-9][A-Za-z0-9_.-]{2,17}", RegexOptions.CultureInvariant, RegexTimeout), text);
            string[] stopWords = { "mod", "the", "and", "for", "with", "version", "requires", "required", "missing", "java" };
            for (int i = 0; i < tokens.Count; i++)
            {
                string token = tokens[i].Value;
                bool stop = false;
                for (int s = 0; s < stopWords.Length; s++)
                {
                    if (string.Equals(token, stopWords[s], StringComparison.OrdinalIgnoreCase))
                    {
                        stop = true;
                        break;
                    }
                }

                if (!stop)
                {
                    return token;
                }
            }

            return string.Empty;
        }

        private static string ExtractConflictName(string message, string details)
        {
            Match jar = SafeMatch(new Regex(@"([A-Za-z0-9_.+-]{3,40})\.jar\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout), details);
            if (jar.Success)
            {
                return CleanConciseFragment(jar.Groups[1].Value, 18);
            }

            Match caused = SafeMatch(new Regex(@"Caused by:\s*[\w.]*?(\w+(?:Exception|Error))", RegexOptions.CultureInvariant, RegexTimeout), details);
            if (caused.Success)
            {
                return CleanConciseFragment(caused.Groups[1].Value, 24);
            }

            Match bracket = SafeMatch(new Regex(@"「([^」\r\n]{1,18})」", RegexOptions.CultureInvariant, RegexTimeout), message);
            if (bracket.Success)
            {
                return CleanConciseFragment(bracket.Groups[1].Value, 18);
            }

            Match quote = SafeMatch(new Regex("\"([^\"\r\n]{1,18})\"", RegexOptions.CultureInvariant, RegexTimeout), message);
            if (quote.Success)
            {
                return CleanConciseFragment(quote.Groups[1].Value, 18);
            }

            return CleanConciseFragment(message, 16);
        }

        private static string CleanConciseFragment(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (char.IsControl(ch))
                {
                    builder.Append(' ');
                }
                else
                {
                    builder.Append(ch);
                }
            }

            string value = Regex.Replace(builder.ToString(), @"\s+", " ").Trim();
            return value.Length > maxLength ? value.Substring(0, maxLength) : value;
        }

        private static string TrimTo50(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            return text.Length <= 50 ? text : text.Substring(0, 50);
        }

        private void AddUnknown(string text, CrashReport report)
        {
            string details = null;
            if (text != null)
            {
                Match m = SafeMatch(ReDescription, text);
                if (m.Success && m.Groups[1].Value.Trim().Length > 0)
                {
                    details = m.Groups[1].Value.Trim();
                }
                else
                {
                    details = FindExceptionSummary(text);
                }
            }

            report.Causes.Add(new CrashCause
            {
                Kind = CrashCauseKind.Unknown,
                Message = L.Crash.MessageUnknown,
                Details = details,
            });
            report.Suggestions.Add(L.Crash.SuggestCheckRecentMods);
            report.Suggestions.Add(L.Crash.SuggestShareLog);
        }

        private static string FindExceptionSummary(string text)
        {
            string first = null;
            string rootCause = null;
            foreach (Match match in SafeMatches(ReUncaughtException, text))
            {
                string summary = match.Groups[1].Value.Trim();
                if (summary.Length == 0)
                {
                    continue;
                }

                if (first == null)
                {
                    first = summary;
                }

                if (match.Value.StartsWith("Caused by:", StringComparison.Ordinal))
                {
                    rootCause = summary;
                }
            }

            string chosen = rootCause ?? first;
            return chosen != null && chosen.Length > 400 ? chosen.Substring(0, 400) : chosen;
        }

        private static string ModNameFromMixinConfig(string fileName)
        {
            string name = fileName ?? string.Empty;
            if (name.EndsWith(".mixins.json", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - ".mixins.json".Length);
            }
            else if (name.EndsWith(".mixin.json", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - ".mixin.json".Length);
            }

            if (name.StartsWith("mixins.", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring("mixins.".Length);
            }

            return name.Length == 0 ? fileName : name;
        }
    }
}
