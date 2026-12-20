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
        public void PlainTextMlpVerifyAndGrantAllInstallWork()
        {
            Directory.CreateDirectory(_directory);
            string news = Path.Combine(_directory, "news.mlp");
            string l1Template = Path.Combine(_directory, "l1.mlp");
            string dataDir = Path.Combine(_directory, "cli-data");
            File.WriteAllText(news, "{\"schema\":1,\"id\":\"cli-news\",\"version\":\"0.1.0\",\"kind\":\"l0\",\"permissions\":[{\"type\":\"network\",\"domain\":\"a.example.com\"}],\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"News\",\"slot\":\"home.right\",\"layout\":{\"type\":\"text\",\"content\":\"Hi\"}}]}");
            File.WriteAllText(l1Template, "{\"schema\":1,\"id\":\"my-l1-decoration\",\"version\":\"0.1.0\",\"kind\":\"l1\",\"primitives\":[{\"type\":\"widget\",\"id\":\"theme\",\"slot\":\"theme.tokens\",\"tokens\":{\"Brush.Accent\":\"#4F8CFF\"}}]}");

            Assert.True(WidgetCli.TryRun(new[] { "--widget", "verify", news, "--data-dir", dataDir }, out int verifyExit));
            Assert.Equal(0, verifyExit);
            Assert.True(WidgetCli.TryRun(new[] { "--widget", "install", l1Template, "--grant-all", "--data-dir", dataDir }, out int installExit));
            Assert.Equal(0, installExit);
            Assert.True(File.Exists(Path.Combine(dataDir, "Installed", "my-l1-decoration.mlp")));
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
