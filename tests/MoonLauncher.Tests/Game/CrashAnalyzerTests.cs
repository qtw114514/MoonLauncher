using System;
using System.IO;
using System.Linq;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class CrashAnalyzerTests : IDisposable
    {
        private readonly CrashAnalyzer _analyzer = new CrashAnalyzer();
        private readonly string _dir;

        public CrashAnalyzerTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-crash-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        private const string CrashReportHeader = "---- Minecraft Crash Report ----\n// I let you down. Sorry :(\n\nTime: 2024-05-01 12:00:00\nDescription: Ticking entity\n\njava.lang.OutOfMemoryError: Java heap space\n";

        [Fact]
        public void OutOfMemoryHeapSpaceReportsMemoryCause()
        {
            CrashReport report = _analyzer.Analyze(CrashReportHeader);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.Memory, cause.Kind);
            Assert.Equal(L.Crash.MessageMemory, cause.Message);
            Assert.Contains(L.Crash.SuggestMemoryIncrease, report.Suggestions);
        }

        [Fact]
        public void ReserveEnoughSpaceReportsReserveCause()
        {
            const string log = "Error occurred during initialization of VM\nCould not reserve enough space for object heap\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.Memory, cause.Kind);
            Assert.Equal(L.Crash.MessageMemoryReserve, cause.Message);
            Assert.Contains(L.Crash.SuggestMemoryDecrease, report.Suggestions);
        }

        [Fact]
        public void InsufficientMemoryForRuntimeReportsMemoryCause()
        {
            const string log = "#\n# There is insufficient memory for the Java Runtime Environment to continue.\n# Native memory allocation (mmap) failed to map 268435456 bytes\n";
            CrashReport report = _analyzer.Analyze(log);

            Assert.Contains(report.Causes, c => c.Kind == CrashCauseKind.Memory);
        }

        [Fact]
        public void ClassFileVersion65RequiresJava21()
        {
            const string log = "java.lang.UnsupportedClassVersionError: net/fabricmc/loader/impl/launch/knot/KnotClient has been compiled by a more recent version of the Java Runtime (class file version 65.0), this version of the Java Runtime only recognizes class file versions up to 61.0\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.JavaVersion, cause.Kind);
            Assert.Contains("Java 21", cause.Message);
            Assert.Contains("knot/KnotClient", cause.Details);
            Assert.Contains(L.Crash.SuggestAutoPickJava, report.Suggestions);
        }

        [Fact]
        public void ClassFileVersion52RequiresJava8()
        {
            const string log = "java.lang.UnsupportedClassVersionError: Unsupported major.minor version 52.0\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.JavaVersion, cause.Kind);
            Assert.Contains("Java 8", cause.Message);
        }

        [Fact]
        public void VanillaClassFileVersionBlamesGameNotMod()
        {
            const string log = "java.lang.UnsupportedClassVersionError: net/minecraft/client/main/Main has been compiled by a more recent version of the Java Runtime (class file version 61.0)\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(L.Crash.ActorGame, cause.Message.Substring(0, L.Crash.ActorGame.Length));
            Assert.Contains("Java 17", cause.Message);
        }

        [Fact]
        public void FabricMissingDependencyNamesTheMod()
        {
            const string log = "Incompatible mods found!\nnet.fabricmc.loader.impl.FormattedException: Mod resolution encountered an incompatible mod set!\n - Mod 'Sodium Extra' (sodium-extra) 0.5.4 requires version 0.28.1 or later of mod 'sodium', which is missing!\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.MissingDependency, cause.Kind);
            Assert.Contains("sodium", cause.Message);
            Assert.Contains("Sodium Extra", cause.Message);
            Assert.Contains(report.Suggestions, s => s.Contains("sodium"));
        }

        [Fact]
        public void ForgeMissingModIdNamesBothMods()
        {
            const string log = "Failure message: Missing or unsupported mandatory dependencies:\n\tMod ID: 'flywheel', Requested by: 'create', Expected range: '[1.0,)', Actual version: 'MISSING'\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.MissingDependency, cause.Kind);
            Assert.Contains("flywheel", cause.Message);
            Assert.Contains("create", cause.Message);
        }

        [Fact]
        public void Forge112MissingModsParsesDependencyList()
        {
            const string log = "net.minecraftforge.fml.common.MissingModsException: Mod journeymap (5.5.2) requires [Forge@[14.23.5.2768,)]\n\nMissing Mods:\n\tForge : [14.23.5.2768,)\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.MissingDependency, cause.Kind);
            Assert.Contains("journeymap", cause.Message);
            Assert.Contains("Forge", cause.Message);
        }

        [Fact]
        public void ForgeWrongVersionReportsVersionMismatch()
        {
            const string log = "Missing or unsupported mandatory dependencies:\n\tMod ID: 'cloth_config', Requested by: 'roughly_enough_items', Expected range: '[11.0,)', Actual version: '10.1.105'\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.MissingDependency, cause.Kind);
            Assert.Contains("cloth_config", cause.Message);
            Assert.Contains("[11.0,)", cause.Message);
            Assert.Contains(string.Format(L.Crash.SuggestUpdateDependency, "cloth_config"), report.Suggestions);
        }

        [Fact]
        public void DependencyHeaderWithoutDetailsStillReports()
        {
            const string log = "Mod resolution failed\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.MissingDependency, cause.Kind);
            Assert.Equal(L.Crash.MessageDependencyUnknown, cause.Message);
            Assert.Contains(L.Crash.SuggestResolveDependencies, report.Suggestions);
        }

        [Fact]
        public void DuplicateModNamesTheMod()
        {
            const string log = "net.minecraftforge.fml.common.DuplicateModsFoundException\nFound a duplicate mod jei at [mods/jei-1.12.2-4.16.1.301.jar, mods/jei-1.12.2-4.15.0.291.jar]\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.ModConflict, cause.Kind);
            Assert.Contains("jei", cause.Message);
            Assert.Contains(report.Suggestions, s => s.Contains("jei"));
        }

        [Fact]
        public void MixinApplyFailedNamesTheMod()
        {
            const string log = "org.spongepowered.asm.mixin.transformer.throwables.MixinApplyError: Mixin apply for mod sodium failed\nCaused by: org.spongepowered.asm.mixin.injection.throwables.InvalidInjectionException\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.ModConflict, cause.Kind);
            Assert.Contains("sodium", cause.Message);
        }

        [Fact]
        public void MixinCriticalInjectionFindsConfigName()
        {
            const string log = "Mixin apply failed\nCritical injection failure: Lnet/minecraft/class_310;method_1535()V\nin lithium.mixins.json:alloc.chunk_ticking from mod lithium\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.ModConflict, cause.Kind);
            Assert.Contains("lithium", cause.Message);
        }

        [Fact]
        public void GlfwError65543ReportsGraphicsCause()
        {
            const string log = "[12:00:00] [Render thread/INFO]: Backend library: LWJGL version 3.3.1\n[12:00:01] [Render thread/ERROR]: GLFW error 65543: WGL: OpenGL profile requested but WGL_ARB_create_context_profile is unavailable\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.GraphicsDriver, cause.Kind);
            Assert.Equal(L.Crash.MessageGraphics, cause.Message);
            Assert.Contains("65543", cause.Details);
            Assert.Contains(L.Crash.SuggestUpdateDriver, report.Suggestions);
        }

        [Fact]
        public void PixelFormatNotAcceleratedReportsGraphicsCause()
        {
            const string log = "---- Minecraft Crash Report ----\nDescription: Initializing game\n\njava.lang.RuntimeException: java.lang.IllegalStateException: GLFW error 65542: WGL: The driver does not appear to support OpenGL\nCaused by: java.lang.IllegalStateException: org.lwjgl.LWJGLException: Pixel format not accelerated\n";
            CrashReport report = _analyzer.Analyze(log);

            Assert.Contains(report.Causes, c => c.Kind == CrashCauseKind.GraphicsDriver);
        }

        [Fact]
        public void MultipleCausesCappedAtThree()
        {
            const string log = "java.lang.UnsupportedClassVersionError: class file version 65.0\n"
                + "java.lang.OutOfMemoryError: Java heap space\n"
                + "Mod 'Sodium Extra' (sodium-extra) requires version 0.28.1 or later of mod 'sodium', which is missing!\n"
                + "Mixin apply for mod sodium failed\n"
                + "GLFW error 65543\n";
            CrashReport report = _analyzer.Analyze(log);

            Assert.Equal(3, report.Causes.Count);
            Assert.Equal(CrashCauseKind.JavaVersion, report.Causes[0].Kind);
            Assert.Equal(CrashCauseKind.Memory, report.Causes[1].Kind);
            Assert.Equal(CrashCauseKind.MissingDependency, report.Causes[2].Kind);
            Assert.Equal(3, report.Suggestions.Distinct().Count());
        }

        [Fact]
        public void UnrecognizedLogFallsBackToUnknownWithDescription()
        {
            const string log = "---- Minecraft Crash Report ----\n// Why did you do that?\n\nTime: 2024-05-01 12:00:00\nDescription: Exception in server tick loop\n\njava.util.ConcurrentModificationException\n";
            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.Unknown, cause.Kind);
            Assert.Contains("server tick loop", cause.Details);
            Assert.Contains(L.Crash.SuggestShareLog, report.Suggestions);
        }

        [Fact]
        public void NullTextTreatedAsUnknown()
        {
            CrashReport report = _analyzer.Analyze(null);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.Unknown, cause.Kind);
            Assert.Null(cause.Details);
        }

        [Fact]
        public void AnalyzeLatestPrefersNewestCrashReport()
        {
            Directory.CreateDirectory(Path.Combine(_dir, "crash-reports"));
            string old = Path.Combine(_dir, "crash-reports", "crash-2024-01-01.txt");
            string newer = Path.Combine(_dir, "crash-reports", "crash-2024-06-01.txt");
            File.WriteAllText(old, "GLFW error 65543\n");
            File.WriteAllText(newer, "java.lang.OutOfMemoryError: Java heap space\n");
            File.SetLastWriteTimeUtc(old, new DateTime(2024, 1, 2));
            File.SetLastWriteTimeUtc(newer, new DateTime(2024, 6, 2));

            CrashReport report = _analyzer.AnalyzeLatest(_dir);

            Assert.Equal(CrashCauseKind.Memory, Assert.Single(report.Causes).Kind);
        }

        [Fact]
        public void AnalyzeLatestFallsBackToLatestLogTail()
        {
            Directory.CreateDirectory(Path.Combine(_dir, "logs"));
            string latest = Path.Combine(_dir, "logs", "latest.log");
            File.WriteAllText(latest, "Mixin apply for mod sodium failed\n");

            CrashReport report = _analyzer.AnalyzeLatest(_dir);

            Assert.Equal(CrashCauseKind.ModConflict, Assert.Single(report.Causes).Kind);
        }

        [Fact]
        public void AnalyzeLatestSkipsStaleLatestLogBeforeNotBeforeUtc()
        {
            Directory.CreateDirectory(Path.Combine(_dir, "logs"));
            string latest = Path.Combine(_dir, "logs", "latest.log");
            File.WriteAllText(latest, "java.lang.OutOfMemoryError: Java heap space\n");
            File.SetLastWriteTimeUtc(latest, DateTime.UtcNow.AddHours(-2));

            CrashReport report = _analyzer.AnalyzeLatest(_dir, DateTime.UtcNow.AddMinutes(-5));

            Assert.Equal(CrashCauseKind.Unknown, Assert.Single(report.Causes).Kind);
        }

        [Fact]
        public void AnalyzeLatestWithoutAnyLogReportsUnknown()
        {
            CrashReport report = _analyzer.AnalyzeLatest(_dir);

            Assert.Equal(CrashCauseKind.Unknown, Assert.Single(report.Causes).Kind);
        }

        [Fact]
        public void OptiFineForgeBinaryDiscrepancyReportsPatchConflict()
        {
            const string log = "[18:20:43] [main/ERROR]: There is a binary discrepency between the expected input class aly (aly) and the actual class. Checksum on disk is 6eba1c48, in patch 904fbc30. Things are probably about to go very wrong. Did you put something into the jar file?\n"
                + "[18:20:43] [main/ERROR]: The game is going to exit, because this is a critical error, and it is very improbable that the modded game will work, please obtain clean jar files.\n";

            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.ModConflict, cause.Kind);
            Assert.Equal(L.Crash.MessageOptiFineForgePatch, cause.Message);
            Assert.Contains("aly", cause.Details);
            Assert.Contains(L.Crash.SuggestReinstallOptiFine, report.Suggestions);
        }

        [Fact]
        public void MixinSubsystemVersionMismatchNamesModAndVersions()
        {
            const string log = "[20:46:33] [main/WARN]: Mixin config zume.mixins.json requires mixin subsystem version 0.8 but 0.7.11 was found. The mixin config will not be applied.\n"
                + "[20:46:33] [main/INFO]: [java.lang.ThreadGroup:uncaughtException:1052]: org.spongepowered.asm.launch.MixinInitialisationError: Required mixin config zume.mixins.json requires mixin subsystem version 0.8\n";

            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.ModConflict, cause.Kind);
            Assert.Contains("zume", cause.Message);
            Assert.Contains("0.8", cause.Message);
            Assert.Contains("0.7.11", cause.Message);
            Assert.Contains("zume.mixins.json", cause.Details);
            Assert.Contains(report.Suggestions, s => s.Contains("zume") && s.Contains("MixinBootstrap"));
        }

        [Fact]
        public void UnknownStartupCrashShowsRootExceptionLine()
        {
            const string log = "Exception in thread \"main\" java.lang.RuntimeException: Failed to start\n"
                + "\tat net.minecraft.launchwrapper.Launch.launch(Launch.java:114)\n"
                + "Caused by: java.io.IOException: Disk full while writing options\n";

            CrashReport report = _analyzer.Analyze(log);

            CrashCause cause = Assert.Single(report.Causes);
            Assert.Equal(CrashCauseKind.Unknown, cause.Kind);
            Assert.Contains("java.io.IOException: Disk full while writing options", cause.Details);
        }

        [Fact]
        public void AnalyzeLatestCapturesSourceLogAndExportZipBundlesFiles()
        {
            Directory.CreateDirectory(Path.Combine(_dir, "logs"));
            File.WriteAllText(Path.Combine(_dir, "logs", "latest.log"),
                "[20:46:33] [main/INFO]: org.spongepowered.asm.launch.MixinInitialisationError: Required mixin config zume.mixins.json requires mixin subsystem version 0.8\n");
            CrashReport report = _analyzer.AnalyzeLatest(_dir);
            report.SourceLogName = "../latest.log";
            string zipPath = Path.Combine(_dir, "bundle.zip");
            string launcherLogPath = Path.Combine(_dir, "launcher-sample.log");
            File.WriteAllText(launcherLogPath, "line1\nline2\nline3\n");

            CrashLogExporter.ExportZip(zipPath, report, CrashLogExporter.ReadTail(launcherLogPath, 12));

            using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
            {
                var names = zip.Entries.Select(e => e.FullName).ToArray();
                Assert.Contains("analysis.txt", names);
                Assert.Contains("latest.log", names);
                Assert.Contains("launcher.log", names);
                using (var reader = new StreamReader(zip.GetEntry("analysis.txt").Open()))
                {
                    string summary = reader.ReadToEnd();
                    Assert.Contains("zume", summary);
                    Assert.Contains("MixinBootstrap", summary);
                }

                using (var reader = new StreamReader(zip.GetEntry("launcher.log").Open()))
                {
                    Assert.Equal("line3\n", reader.ReadToEnd());
                }
            }
        }

        [Fact]
        public void ReportIsLocalizedForCurrentCulture()
        {
            L.UseCulture("en-US");
            CrashReport report = _analyzer.Analyze("Could not reserve enough space for object heap\n");

            Assert.Equal("Crash Analysis", report.Title);
            Assert.Equal("The memory allocated to the game exceeds what the system can currently provide", Assert.Single(report.Causes).Message);
        }
    }
}
