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
            var first = new PlatformAccountCipher(_dir);
            string protectedText;
            Assert.True(first.TryProtect("secret-token", out protectedText));
            Assert.NotEqual("secret-token", protectedText);

            var second = new PlatformAccountCipher(_dir);
            string plain;
            Assert.True(second.TryUnprotect(protectedText, out plain));
            Assert.Equal("secret-token", plain);
        }
    }
}
