using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Accounts
{
    public sealed class PlatformAccountCipher : IAccountCipher
    {
        private readonly IAccountCipher _inner;

        public PlatformAccountCipher(string configDirectory)
            : this(configDirectory, DefaultKeyDirectory(configDirectory))
        {
        }

        public PlatformAccountCipher(string configDirectory, string keyDirectory)
        {
            if (PlatformInfo.IsWindows)
            {
                _inner = new DpapiAccountCipher();
                return;
            }

            string normalizedConfig = Path.GetFullPath(configDirectory);
            string legacyKeyPath = Path.Combine(normalizedConfig, "account.key");
            string keyPath = ResolveKeyPath(normalizedConfig, keyDirectory);
            string scopedKeyPath = ScopedKeyPath(normalizedConfig, keyDirectory);
            string keyDir = Path.GetDirectoryName(keyPath);

            Directory.CreateDirectory(keyDir);
            Restrict(keyDir);

            if (!File.Exists(keyPath))
            {
                if (!string.Equals(keyPath, scopedKeyPath, PlatformInfo.PathComparison) && File.Exists(scopedKeyPath))
                {
                    WriteRestrictedKey(keyPath, File.ReadAllText(scopedKeyPath).Trim());
                    TryDelete(scopedKeyPath);
                }
                else if (!string.Equals(keyPath, legacyKeyPath, PlatformInfo.PathComparison) && File.Exists(legacyKeyPath))
                {
                    WriteRestrictedKey(keyPath, File.ReadAllText(legacyKeyPath).Trim());
                    TryDelete(legacyKeyPath);
                }
                else
                {
                    var key = new byte[32];
                    using (var random = RandomNumberGenerator.Create())
                    {
                        random.GetBytes(key);
                    }

                    WriteRestrictedKey(keyPath, Convert.ToBase64String(key));
                }
            }
            else
            {
                Restrict(keyPath);
            }

            KeyPath = keyPath;
            _inner = new PortableAccountCipher(File.ReadAllText(keyPath).Trim());
        }

        public string KeyPath { get; private set; }

        public bool TryProtect(string plainText, out string protectedText)
        {
            return _inner.TryProtect(plainText, out protectedText);
        }

        public bool TryUnprotect(string protectedText, out string plainText)
        {
            return _inner.TryUnprotect(protectedText, out plainText);
        }

        private static string DefaultKeyDirectory(string configDirectory)
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(localAppData))
            {
                return Path.Combine(localAppData, "MoonLauncher", "keys");
            }

            return configDirectory;
        }

        private static string ResolveKeyPath(string normalizedConfig, string keyDirectory)
        {
            if (string.IsNullOrWhiteSpace(keyDirectory))
            {
                return Path.Combine(normalizedConfig, "account.key");
            }

            string normalizedKeyDir = Path.GetFullPath(keyDirectory);
            if (string.Equals(normalizedKeyDir, normalizedConfig, PlatformInfo.PathComparison))
            {
                return Path.Combine(normalizedConfig, "account.key");
            }

            return Path.Combine(normalizedKeyDir, "account.key");
        }

        private static string ScopedKeyPath(string normalizedConfig, string keyDirectory)
        {
            if (string.IsNullOrWhiteSpace(keyDirectory))
            {
                return Path.Combine(normalizedConfig, "account.key");
            }

            string normalizedKeyDir = Path.GetFullPath(keyDirectory);
            if (string.Equals(normalizedKeyDir, normalizedConfig, PlatformInfo.PathComparison))
            {
                return Path.Combine(normalizedConfig, "account.key");
            }

            return Path.Combine(normalizedKeyDir, ScopeHash(normalizedConfig) + ".key");
        }

        private static string ScopeHash(string value)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(value));
                var builder = new StringBuilder(16);
                for (int i = 0; i < 8; i++)
                {
                    builder.Append(hash[i].ToString("x2"));
                }

                return builder.ToString();
            }
        }

        private static void WriteRestrictedKey(string path, string content)
        {
            using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
            }

            try
            {
                Restrict(path);
                File.WriteAllText(path, content);
            }
            catch
            {
                TryDelete(path);
                throw;
            }
        }

        private static void Restrict(string path)
        {
            PlatformInfo.RestrictToCurrentUser(path);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }
    }
}
