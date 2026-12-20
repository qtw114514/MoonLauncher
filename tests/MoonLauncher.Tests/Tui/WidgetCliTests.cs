using System;
using System.IO;
using MoonLauncher.Tui.Cli;
using Xunit;

namespace MoonLauncher.Tests.Tui
{
    public sealed class WidgetCliTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-widget-cli-" + Guid.NewGuid().ToString("N"));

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
