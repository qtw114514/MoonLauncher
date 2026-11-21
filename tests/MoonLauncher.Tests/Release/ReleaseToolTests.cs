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

            string artifact = Path.Combine(_directory, "app.exe");
            string notes = Path.Combine(_directory, "notes.md");
            string config = Path.Combine(_directory, "config.json");
            string feed = Path.Combine(_directory, "feed.json");
            File.WriteAllBytes(artifact, new byte[] { 2, 4, 6, 8 });
            File.WriteAllText(notes, "update notes");
            File.WriteAllText(config, "{\"updateSources\":[\"https://updates.example/feed.json\"]}");
            CommandResult published = Run("publish", "--key", privateKey, "--output", feed, "--channel", "stable", "--revision", "7",
                "--updated", "2026-01-01T00:00:00Z", "--notes", notes, "--config", config,
                "--artifact", "windows,x64,wpf,1.2.0,exe," + artifact + ",https://one.example/app.exe|https://two.example/app.exe");
            Assert.Equal(0, published.ExitCode);
            Assert.True(File.Exists(feed));

            UpdateFeed decoded = FeedCodec.DecodeAndVerify(File.ReadAllText(feed), new[]
            {
                new UpdatePublicKey(fingerprint, File.ReadAllText(publicKey)),
            });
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
