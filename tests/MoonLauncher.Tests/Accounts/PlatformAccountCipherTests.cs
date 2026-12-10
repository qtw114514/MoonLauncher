using System;
using System.IO;
using MoonLauncher.Core.Accounts;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public sealed class PlatformAccountCipherTests : IDisposable
    {
        private readonly string _dir;

        public PlatformAccountCipherTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-cipher-" + Guid.NewGuid().ToString("N"));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void ProtectsAndUnprotectsAcrossInstances()
        {
            string keyDir = Path.Combine(_dir, "keys");
            string configDir = Path.Combine(_dir, "config");
            var first = new PlatformAccountCipher(configDir, keyDir);
            string protectedText;
            Assert.True(first.TryProtect("secret-token", out protectedText));
            Assert.NotEqual("secret-token", protectedText);

            var second = new PlatformAccountCipher(configDir, keyDir);
            string plain;
            Assert.True(second.TryUnprotect(protectedText, out plain));
            Assert.Equal("secret-token", plain);

            if (!OperatingSystem.IsWindows())
            {
                Assert.False(File.Exists(Path.Combine(configDir, "account.key")));
                Assert.True(File.Exists(first.KeyPath));
                UnixFileMode mode = File.GetUnixFileMode(first.KeyPath);
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
            }
        }

        [Fact]
        public void MovingPortableConfigDoesNotChangeExternalKey()
        {
            if (MoonLauncher.Core.Platform.PlatformInfo.IsWindows) return;
            string keyDir = Path.Combine(_dir, "keys");
            var first = new PlatformAccountCipher(Path.Combine(_dir, "config-a"), keyDir);
            string protectedText;
            Assert.True(first.TryProtect("secret-token", out protectedText));

            var moved = new PlatformAccountCipher(Path.Combine(_dir, "config-b"), keyDir);
            string plain;
            Assert.True(moved.TryUnprotect(protectedText, out plain));
            Assert.Equal("secret-token", plain);
            Assert.Equal(first.KeyPath, moved.KeyPath);
        }

        [Fact]
        public void MigratesLegacyKeyOutOfPortableConfigDirectory()
        {
            if (MoonLauncher.Core.Platform.PlatformInfo.IsWindows) return;
            string configDir = Path.Combine(_dir, "config");
            string keyDir = Path.Combine(_dir, "keys");
            Directory.CreateDirectory(configDir);
            string legacyKey = Path.Combine(configDir, "account.key");
            File.WriteAllText(legacyKey, "legacy-passphrase");
            string legacyProtected;
            Assert.True(new PortableAccountCipher("legacy-passphrase").TryProtect("old-secret", out legacyProtected));

            var cipher = new PlatformAccountCipher(configDir, keyDir);
            string plain;
            Assert.True(cipher.TryUnprotect(legacyProtected, out plain));
            Assert.Equal("old-secret", plain);
            Assert.False(File.Exists(legacyKey));
            Assert.True(File.Exists(cipher.KeyPath));
        }
    }
}
