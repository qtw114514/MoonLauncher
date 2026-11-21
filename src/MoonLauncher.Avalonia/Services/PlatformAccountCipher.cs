using System;
using System.IO;
using System.Security.Cryptography;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Avalonia.Services
{
    // Windows 用 DPAPI；其他平台用本地口令文件派生 PortableAccountCipher。密钥文件权限由系统用户目录约束
    public sealed class PlatformAccountCipher : IAccountCipher
    {
        private readonly IAccountCipher _inner;

        public PlatformAccountCipher(string configDirectory)
        {
            if (PlatformInfo.IsWindows)
            {
                _inner = new DpapiAccountCipher();
                return;
            }

            string keyPath = Path.Combine(configDirectory, "account.key");
            if (!File.Exists(keyPath))
            {
                Directory.CreateDirectory(configDirectory);
                var key = new byte[32];
                using (var random = RandomNumberGenerator.Create())
                {
                    random.GetBytes(key);
                }

                File.WriteAllText(keyPath, Convert.ToBase64String(key));
            }

            _inner = new PortableAccountCipher(File.ReadAllText(keyPath).Trim());
        }

        public bool TryProtect(string plainText, out string protectedText)
        {
            return _inner.TryProtect(plainText, out protectedText);
        }

        public bool TryUnprotect(string protectedText, out string plainText)
        {
            return _inner.TryUnprotect(protectedText, out plainText);
        }
    }
}
