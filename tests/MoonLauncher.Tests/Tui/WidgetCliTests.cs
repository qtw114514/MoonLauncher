using System;
using System.IO;
using MoonLauncher.Tui.Cli;
using Xunit;

namespace MoonLauncher.Tests.Tui
{
    public sealed class WidgetCliTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-widget-cli-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public void PlainTextMlpVerifyAndGrantHostInstallWork()
        {
            Directory.CreateDirectory(_directory);
            string news = Path.Combine(_directory, "news.mlp");
            string fakeL1 = Path.Combine(_directory, "fake-l1.mlp");
            string dataDir = Path.Combine(_directory, "cli-data");
            File.WriteAllText(news, "{\"schema\":1,\"id\":\"cli-news\",\"version\":\"0.1.0\",\"kind\":\"l0\",\"hosts\":[\"a.example.com\"],\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"News\",\"slot\":\"home.right\",\"layout\":{\"type\":\"text\",\"content\":\"Hi\"}}]}");
            File.WriteAllText(fakeL1, "{\"schema\":1,\"id\":\"fake-l1\",\"version\":\"0.1.0\",\"kind\":\"l1\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\"}]}");

            Assert.True(WidgetCli.TryRun(new[] { "--widget", "verify", news, "--data-dir", dataDir }, out int verifyExit));
            Assert.Equal(0, verifyExit);
            Assert.True(WidgetCli.TryRun(new[] { "--widget", "verify", fakeL1, "--data-dir", dataDir }, out int fakeExit));
            Assert.Equal(1, fakeExit);
            Assert.True(WidgetCli.TryRun(new[] { "--widget", "install", news, "--grant-host", "a.example.com", "--data-dir", dataDir }, out int installExit));
            Assert.Equal(0, installExit);
            Assert.True(File.Exists(Path.Combine(dataDir, "Installed", "cli-news.mlp")));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_directory, true);
            }
            catch (IOException)
            {
            }
        }

        [Fact]
        public void KeygenWritesPrivateKeyUserReadableOnlyOnUnix()
        {
            string output = Path.Combine(_directory, "keys", "dev.private.xml");
            Assert.True(WidgetCli.TryRun(new[] { "--widget", "keygen", "--output", output, "--data-dir", Path.Combine(_directory, "data") }, out int exitCode));
            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(output));
            Assert.True(File.Exists(Path.ChangeExtension(output, ".public.xml")));

            if (!OperatingSystem.IsWindows())
            {
                const UnixFileMode Mask = UnixFileMode.UserRead | UnixFileMode.UserWrite
                    | UnixFileMode.GroupRead | UnixFileMode.GroupWrite
                    | UnixFileMode.OtherRead | UnixFileMode.OtherWrite;
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(output) & Mask);
            }
        }

        [Fact]
        public void KeygenReplacesPermissiveExistingKeyAndLeavesNoTempFiles()
        {
            string output = Path.Combine(_directory, "keys", "dev.private.xml");
            string parent = Path.GetDirectoryName(output)!;
            Directory.CreateDirectory(parent);
            File.WriteAllText(output, "stale-key");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(output, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }

            Assert.True(WidgetCli.TryRun(new[] { "--widget", "keygen", "--output", output, "--data-dir", Path.Combine(_directory, "data") }, out int exitCode));
            Assert.Equal(0, exitCode);
            Assert.StartsWith("<RSAKeyValue>", File.ReadAllText(output), StringComparison.Ordinal);
            if (!OperatingSystem.IsWindows())
            {
                const UnixFileMode Mask = UnixFileMode.UserRead | UnixFileMode.UserWrite
                    | UnixFileMode.GroupRead | UnixFileMode.GroupWrite
                    | UnixFileMode.OtherRead | UnixFileMode.OtherWrite;
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(output) & Mask);
            }

            Assert.Empty(Directory.GetFiles(parent, "*.tmp"));
        }
    }
}
