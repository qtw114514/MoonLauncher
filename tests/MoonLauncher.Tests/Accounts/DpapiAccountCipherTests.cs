using System;
using System.Text;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public class DpapiAccountCipherTests
    {
        // CI 的测试 job 跑在 Linux，那里 DPAPI 不可用；Windows 本机与本地开发机覆盖真实往返
        [Fact]
        public void RoundtripOnWindows()
        {
            if (!PlatformInfo.IsWindows)
            {
                return;
            }

            var cipher = new DpapiAccountCipher();
            string protectedText;

            Assert.True(cipher.TryProtect("super-secret-token", out protectedText));
            Assert.NotEqual("super-secret-token", protectedText);

            string plainText;
            Assert.True(cipher.TryUnprotect(protectedText, out plainText));
            Assert.Equal("super-secret-token", plainText);
        }

        [Fact]
        public void DataProtectorRoundtripWithEntropy()
        {
            if (!PlatformInfo.IsWindows)
            {
                return;
            }

            byte[] entropy = Encoding.UTF8.GetBytes("test-entropy");
            byte[] cipher;

            Assert.True(DataProtector.TryProtect(Encoding.UTF8.GetBytes("payload"), entropy, out cipher));
            Assert.NotEqual(new byte[] { (byte)'p' }, cipher);

            byte[] plain;
            Assert.True(DataProtector.TryUnprotect(cipher, entropy, out plain));
            Assert.Equal("payload", Encoding.UTF8.GetString(plain));

            byte[] junk;
            Assert.False(DataProtector.TryUnprotect(cipher, Encoding.UTF8.GetBytes("other"), out junk));
        }
    }
}
