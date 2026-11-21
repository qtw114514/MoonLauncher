using System;
using System.IO;
using MoonLauncher.Core.Accounts;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public class PortableAccountCipherTests
    {
        [Fact]
        public void RoundTripUsesRandomAuthenticatedCiphertext()
        {
            var cipher = new PortableAccountCipher("correct horse battery staple");

            Assert.True(cipher.TryProtect("refresh-token", out string first));
            Assert.True(cipher.TryProtect("refresh-token", out string second));
            Assert.NotEqual(first, second);
            Assert.StartsWith(PortableAccountCipher.Prefix, first);
            Assert.DoesNotContain("refresh-token", first);
            Assert.True(cipher.TryUnprotect(first, out string plain));
            Assert.Equal("refresh-token", plain);
        }

        [Fact]
        public void TamperingAndWrongPassphraseAreRejected()
        {
            var cipher = new PortableAccountCipher("passphrase");
            Assert.True(cipher.TryProtect("secret", out string protectedText));
            string text = protectedText.Substring(PortableAccountCipher.Prefix.Length);
            byte[] payload = Convert.FromBase64String(text);
            payload[payload.Length / 2] ^= 1;
            string tampered = PortableAccountCipher.Prefix + Convert.ToBase64String(payload);

            Assert.False(cipher.TryUnprotect(tampered, out _));
            Assert.False(new PortableAccountCipher("wrong").TryUnprotect(protectedText, out _));
            Assert.False(cipher.TryUnprotect("not-base64", out _));
        }

        [Fact]
        public void StoreReadsLegacyDpapiSecretsWithPortableCipher()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-portable-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var dpapi = new DpapiAccountCipher();
                if (!dpapi.TryProtect("probe", out _))
                {
                    return;
                }

                string path = Path.Combine(dir, "accounts.json");
                var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(dir, "settings.json"));
                var legacy = new AccountStore(settings, dpapi, path);
                var account = new MicrosoftAccount { UserName = "Notch", RefreshToken = "legacy-secret" };
                legacy.Add(account);

                var portable = new AccountStore(settings, new PortableAccountCipher("passphrase"), path);
                Assert.Equal("legacy-secret", Assert.IsType<MicrosoftAccount>(portable.Get(account.Id)).RefreshToken);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
