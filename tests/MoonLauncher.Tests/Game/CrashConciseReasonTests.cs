using System;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public sealed class CrashConciseReasonTests : IDisposable
    {
        private readonly CrashAnalyzer _analyzer = new CrashAnalyzer();

        public CrashConciseReasonTests()
        {
            L.UseCulture("zh-CN");
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
        }

        [Fact]
        public void MemoryReasonIsSpecificAndWithinFiftyCharacters()
        {
            CrashReport report = _analyzer.Analyze("java.lang.OutOfMemoryError: Java heap space\n");
            string reason = _analyzer.BuildConciseReason(report, 1);
            Assert.False(string.IsNullOrEmpty(reason));
            Assert.True(reason.Length <= 50);
            Assert.Contains("内存", reason);
        }

        [Fact]
        public void MetaspaceReasonMentionsMetaspace()
        {
            CrashReport report = _analyzer.Analyze("java.lang.OutOfMemoryError: Metaspace\n");
            string reason = _analyzer.BuildConciseReason(report, 1);
            Assert.True(reason.Length <= 50);
            Assert.Contains("Metaspace", reason);
        }

        [Fact]
        public void JavaVersionReasonNamesRequiredJava()
        {
            CrashReport report = _analyzer.Analyze("java.lang.UnsupportedClassVersionError: net/fabricmc/loader/impl/launch/knot/KnotClient has been compiled by a more recent version (class file version 65.0)\n");
            string reason = _analyzer.BuildConciseReason(report, 1);
            Assert.True(reason.Length <= 50);
            Assert.Contains("Java", reason);
            Assert.Contains("21", reason);
        }

        [Fact]
        public void MissingDependencyReasonNamesDependency()
        {
            CrashReport report = _analyzer.Analyze("Mod 'Sodium Extra' (sodium-extra) 0.5.4 requires version 0.28.1 or later of mod 'fabric-api', which is missing!\n");
            string reason = _analyzer.BuildConciseReason(report, 1);
            Assert.True(reason.Length <= 50);
            Assert.Contains("前置", reason);
            Assert.Contains("fabric-api", reason);
        }

        [Fact]
        public void ModConflictReasonIsWithinFiftyCharacters()
        {
            CrashReport report = _analyzer.Analyze("Mixin apply for mod sodium\nCritical injection failure\n");
            string reason = _analyzer.BuildConciseReason(report, 1);
            Assert.True(reason.Length <= 50);
            Assert.Contains("模组", reason);
        }

        [Fact]
        public void GraphicsAndUnknownReasonsAreBounded()
        {
            CrashReport graphics = _analyzer.Analyze("GLFW error 65543: OpenGL 3.2 not supported\n");
            CrashReport unknown = _analyzer.Analyze("Caused by: java.lang.NullPointerException: entity tick failed\n");
            CrashReport noisy = _analyzer.Analyze("ordinary launcher output without exception\n");
            string graphicsReason = _analyzer.BuildConciseReason(graphics, 1);
            string unknownReason = _analyzer.BuildConciseReason(unknown, 1);
            string exitReason = _analyzer.BuildConciseReason(noisy, 7);
            Assert.True(graphicsReason.Length > 0 && graphicsReason.Length <= 50);
            Assert.True(unknownReason.Length > 0 && unknownReason.Length <= 50);
            Assert.True(exitReason.Length > 0 && exitReason.Length <= 50);
            Assert.Contains("NullPointerException", unknownReason);
            Assert.Contains("7", exitReason);
        }

        [Fact]
        public void ExtremeInputsAreHardTruncatedToFiftyCharacters()
        {
            var report = new CrashReport();
            report.Causes.Add(new CrashCause
            {
                Kind = CrashCauseKind.ModConflict,
                Message = new string('模', 500),
                Details = new string('a', 500) + ".jar",
            });
            string reason = _analyzer.BuildConciseReason(report, 1, new string('x', 1000));
            Assert.False(string.IsNullOrEmpty(reason));
            Assert.True(reason.Length <= 50);
        }
    }
}
