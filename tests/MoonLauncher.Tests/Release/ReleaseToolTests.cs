using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Release
{
    public sealed class ReleaseToolTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-release-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public void KeygenPublishVerifyTrustAndRevokeAreRealCommands()
        {
            Directory.CreateDirectory(_directory);
            string privateKey = Path.Combine(_directory, "private.xml");
            string publicKey = Path.Combine(_directory, "public.xml");
            CommandResult generated = Run("keygen", "--private", privateKey, "--public", publicKey, "--bits", "2048");
            Assert.Equal(0, generated.ExitCode);
            string fingerprint = generated.StandardOutput.Split(new[] { ": " }, StringSplitOptions.None).Last().Trim();
            Assert.Equal(FeedSignature.Fingerprint(File.ReadAllText(publicKey)), fingerprint);
            Assert.NotEqual(0, Run("keygen", "--private", privateKey, "--public", publicKey).ExitCode);

            string winArtifact = Path.Combine(_directory, "app.exe");
            string macArmArtifact = Path.Combine(_directory, "app-arm64.zip");
            string macX64Artifact = Path.Combine(_directory, "app-x64.zip");
            string linuxArtifact = Path.Combine(_directory, "app.tar.gz");
            string notes = Path.Combine(_directory, "notes.md");
            string config = Path.Combine(_directory, "config.json");
            string feed = Path.Combine(_directory, "feed.json");
            File.WriteAllBytes(winArtifact, new byte[] { 2, 4, 6, 8 });
            File.WriteAllBytes(macArmArtifact, new byte[] { 1, 3, 5, 7 });
            File.WriteAllBytes(macX64Artifact, new byte[] { 1, 2, 3, 4 });
            File.WriteAllBytes(linuxArtifact, new byte[] { 5, 6, 7, 8 });
            File.WriteAllText(notes, "update notes");
            File.WriteAllText(config, "{\"updateSources\":[\"https://updates.example/feed.json\"]}");
            CommandResult published = Run("publish", "--key", privateKey, "--output", feed, "--channel", "stable", "--revision", "7",
                "--updated", "2026-01-01T00:00:00Z", "--notes", notes, "--config", config,
                "--artifact", "windows,x64,avalonia,1.2.0,exe," + winArtifact + ",https://one.example/app.exe|https://two.example/app.exe",
                "--artifact", "macos,arm64,avalonia,1.2.0,zip," + macArmArtifact + ",https://one.example/mac-arm64.zip",
                "--artifact", "macos,x64,avalonia,1.2.0,zip," + macX64Artifact + ",https://one.example/mac-x64.zip",
                "--artifact", "linux,x64,avalonia,1.2.0,tar.gz," + linuxArtifact + ",https://one.example/linux.tar.gz");
            Assert.Equal(0, published.ExitCode);
            Assert.True(File.Exists(feed));

            UpdateFeed decoded = FeedCodec.DecodeAndVerify(File.ReadAllText(feed), new[]
            {
                new UpdatePublicKey(fingerprint, File.ReadAllText(publicKey)),
            });
            Assert.Equal(4, decoded.Artifacts.Count);
            Assert.Equal(4, decoded.Artifacts[0].Size);
            Assert.Equal("https://updates.example/feed.json", decoded.Config["updateSources"].Get(0).AsString());
            Assert.Equal(0, Run("verify", "--feed", feed, "--public", publicKey).ExitCode);

            string store = Path.Combine(_directory, "trusted.json");
            Assert.NotEqual(0, Run("trust", "--add-key", publicKey, "--store", store, "--fingerprint", new string('0', 64)).ExitCode);
            Assert.Equal(0, Run("trust", "--add-key", publicKey, "--store", store, "--fingerprint", fingerprint).ExitCode);
            Assert.Equal(0, Run("verify", "--feed", feed, "--store", store).ExitCode);
            Assert.Equal(0, Run("--revoke", fingerprint, "--store", store).ExitCode);
            Assert.NotEqual(0, Run("verify", "--feed", feed, "--store", store).ExitCode);
        }

        [Fact]
        public void PublishRejectsMissingPlatformBadPackageRevisionRollbackAndVersionDowngrade()
        {
            Directory.CreateDirectory(_directory);
            string privateKey = Path.Combine(_directory, "private.xml");
            string publicKey = Path.Combine(_directory, "public.xml");
            Assert.Equal(0, Run("keygen", "--private", privateKey, "--public", publicKey, "--bits", "2048").ExitCode);
            string win = Path.Combine(_directory, "app.exe");
            string macArm = Path.Combine(_directory, "app-arm64.zip");
            string macX64 = Path.Combine(_directory, "app-x64.zip");
            string linux = Path.Combine(_directory, "app.tar.gz");
            string notes = Path.Combine(_directory, "notes.md");
            string feed = Path.Combine(_directory, "feed.json");
            File.WriteAllBytes(win, new byte[] { 1, 2 });
            File.WriteAllBytes(macArm, new byte[] { 3, 4 });
            File.WriteAllBytes(macX64, new byte[] { 5, 6 });
            File.WriteAllBytes(linux, new byte[] { 7, 8 });
            File.WriteAllText(notes, "notes");

            Assert.NotEqual(0, Run("publish", "--key", privateKey, "--output", feed, "--channel", "stable", "--revision", "5", "--notes", notes,
                "--artifact", "windows,x64,avalonia,1.2.0,exe," + win + ",https://one.example/app.exe").ExitCode);
            Assert.False(File.Exists(feed));

            Assert.NotEqual(0, Run("publish", "--key", privateKey, "--output", feed, "--channel", "stable", "--revision", "5", "--notes", notes,
                "--artifact", "windows,x64,avalonia,1.2.0,exe," + win + ",https://one.example/app.exe",
                "--artifact", "macos,arm64,avalonia,1.2.0,exe," + macArm + ",https://one.example/mac-arm64.zip",
                "--artifact", "macos,x64,avalonia,1.2.0,zip," + macX64 + ",https://one.example/mac-x64.zip",
                "--artifact", "linux,x64,avalonia,1.2.0,tar.gz," + linux + ",https://one.example/linux.tar.gz").ExitCode);
            Assert.False(File.Exists(feed));

            Assert.Equal(0, Run("publish", "--key", privateKey, "--output", feed, "--channel", "stable", "--revision", "5", "--notes", notes,
                "--artifact", "windows,x64,avalonia,1.2.0,exe," + win + ",https://one.example/app.exe",
                "--artifact", "macos,arm64,avalonia,1.2.0,zip," + macArm + ",https://one.example/mac-arm64.zip",
                "--artifact", "macos,x64,avalonia,1.2.0,zip," + macX64 + ",https://one.example/mac-x64.zip",
                "--artifact", "linux,x64,avalonia,1.2.0,tar.gz," + linux + ",https://one.example/linux.tar.gz").ExitCode);

            Assert.NotEqual(0, Run("publish", "--key", privateKey, "--output", feed, "--channel", "stable", "--revision", "5", "--notes", notes,
                "--artifact", "windows,x64,avalonia,1.2.0,exe," + win + ",https://one.example/app.exe",
                "--artifact", "macos,arm64,avalonia,1.2.0,zip," + macArm + ",https://one.example/mac-arm64.zip",
                "--artifact", "macos,x64,avalonia,1.2.0,zip," + macX64 + ",https://one.example/mac-x64.zip",
                "--artifact", "linux,x64,avalonia,1.2.0,tar.gz," + linux + ",https://one.example/linux.tar.gz").ExitCode);

            Assert.NotEqual(0, Run("publish", "--key", privateKey, "--output", feed, "--channel", "stable", "--revision", "6", "--notes", notes,
                "--artifact", "windows,x64,avalonia,1.1.0,exe," + win + ",https://one.example/app.exe",
                "--artifact", "macos,arm64,avalonia,1.2.0,zip," + macArm + ",https://one.example/mac-arm64.zip",
                "--artifact", "macos,x64,avalonia,1.2.0,zip," + macX64 + ",https://one.example/mac-x64.zip",
                "--artifact", "linux,x64,avalonia,1.2.0,tar.gz," + linux + ",https://one.example/linux.tar.gz").ExitCode);

            Assert.Equal(0, Run("publish", "--key", privateKey, "--output", feed, "--channel", "stable", "--revision", "6", "--notes", notes,
                "--artifact", "windows,x64,avalonia,1.3.0,exe," + win + ",https://one.example/app.exe",
                "--artifact", "macos,arm64,avalonia,1.3.0,zip," + macArm + ",https://one.example/mac-arm64.zip",
                "--artifact", "macos,x64,avalonia,1.3.0,zip," + macX64 + ",https://one.example/mac-x64.zip",
                "--artifact", "linux,x64,avalonia,1.3.0,tar.gz," + linux + ",https://one.example/linux.tar.gz").ExitCode);
        }

        [Fact]
        public void InvalidPublishReturnsFailureAndDoesNotWriteFeed()
        {
            Directory.CreateDirectory(_directory);
            string privateKey = Path.Combine(_directory, "private.xml");
            string publicKey = Path.Combine(_directory, "public.xml");
            Assert.Equal(0, Run("keygen", "--private", privateKey, "--public", publicKey, "--bits", "2048").ExitCode);
            string notes = Path.Combine(_directory, "notes.md");
            string feed = Path.Combine(_directory, "feed.json");
            File.WriteAllText(notes, "notes");

            CommandResult result = Run("publish", "--key", privateKey, "--output", feed, "--channel", "stable", "--revision", "1", "--notes", notes);

            Assert.NotEqual(0, result.ExitCode);
            Assert.False(File.Exists(feed));
        }

        [Fact]
        public void KeygenRestrictsPrivateKeyAndCreatedDirectoryOnUnix()
        {
            if (OperatingSystem.IsWindows()) return;
            string privateKey = Path.Combine(_directory, "keys", "private.xml");
            string publicKey = Path.Combine(_directory, "keys", "public.xml");

            Assert.Equal(0, Run("keygen", "--private", privateKey, "--public", publicKey, "--bits", "2048").ExitCode);

            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(privateKey));
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(Path.GetDirectoryName(privateKey)));
        }

        private static CommandResult Run(params string[] arguments)
        {
#if RELEASE
            const string configuration = "Release";
#else
            const string configuration = "Debug";
#endif
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "MoonLauncher.sln"))) root = root.Parent;
            Assert.NotNull(root);
            string tool = Path.Combine(root.FullName, "tools", "MoonLauncher.Release", "bin", configuration, "net8.0", "MoonLauncher.Release.dll");
            Assert.True(File.Exists(tool), "Build tools/MoonLauncher.Release before running release integration tests: " + tool);
            var start = new ProcessStartInfo
            {
                FileName = "dotnet",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.ArgumentList.Add(tool);
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            using (Process process = Process.Start(start))
            {
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                return new CommandResult { ExitCode = process.ExitCode, StandardOutput = output, StandardError = error };
            }
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        private sealed class CommandResult
        {
            public int ExitCode { get; set; }
            public string StandardOutput { get; set; }
            public string StandardError { get; set; }
        }
    }
}
