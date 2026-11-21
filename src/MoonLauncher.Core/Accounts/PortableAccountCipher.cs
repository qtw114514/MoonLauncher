using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MoonLauncher.Core.Accounts
{
    public sealed class PortableAccountCipher : IAccountCipher
    {
        public const string Prefix = "mla1:";

        private const int SaltSize = 16;
        private const int IvSize = 16;
        private const int MacSize = 32;
        private const int Iterations = 100000;

        private readonly byte[] _passphrase;

        public PortableAccountCipher(string passphrase)
        {
            if (string.IsNullOrEmpty(passphrase))
            {
                throw new ArgumentNullException("passphrase");
            }

            _passphrase = Encoding.UTF8.GetBytes(passphrase);
        }

        public bool TryProtect(string plainText, out string protectedText)
        {
            protectedText = null;
            if (plainText == null)
            {
                return false;
            }

            try
            {
                byte[] plain = Encoding.UTF8.GetBytes(plainText);
                byte[] salt = RandomBytes(SaltSize);
                byte[] iv = RandomBytes(IvSize);
                byte[] keys = DeriveKeys(salt);
                byte[] encrypted;
                using (Aes aes = CreateAes(keys, iv))
                using (ICryptoTransform encryptor = aes.CreateEncryptor())
                {
                    encrypted = encryptor.TransformFinalBlock(plain, 0, plain.Length);
                }

                byte[] payload = new byte[SaltSize + IvSize + encrypted.Length + MacSize];
                Buffer.BlockCopy(salt, 0, payload, 0, SaltSize);
                Buffer.BlockCopy(iv, 0, payload, SaltSize, IvSize);
                Buffer.BlockCopy(encrypted, 0, payload, SaltSize + IvSize, encrypted.Length);
                byte[] mac = ComputeMac(keys, payload, SaltSize + IvSize + encrypted.Length);
                Buffer.BlockCopy(mac, 0, payload, SaltSize + IvSize + encrypted.Length, MacSize);
                protectedText = Prefix + Convert.ToBase64String(payload);
                Array.Clear(keys, 0, keys.Length);
                return true;
            }
            catch (CryptographicException)
            {
                return false;
            }
        }

        public bool TryUnprotect(string protectedText, out string plainText)
        {
            plainText = null;
            if (protectedText == null || !protectedText.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return false;
            }

            try
            {
                byte[] payload = Convert.FromBase64String(protectedText.Substring(Prefix.Length));
                if (payload.Length < SaltSize + IvSize + MacSize + IvSize)
                {
                    return false;
                }

                int cipherLength = payload.Length - SaltSize - IvSize - MacSize;
                if (cipherLength == 0 || cipherLength % IvSize != 0)
                {
                    return false;
                }

                byte[] salt = new byte[SaltSize];
                byte[] iv = new byte[IvSize];
                Buffer.BlockCopy(payload, 0, salt, 0, SaltSize);
                Buffer.BlockCopy(payload, SaltSize, iv, 0, IvSize);
                byte[] keys = DeriveKeys(salt);
                byte[] expectedMac = ComputeMac(keys, payload, SaltSize + IvSize + cipherLength);
                if (!FixedTimeEquals(expectedMac, payload, SaltSize + IvSize + cipherLength))
                {
                    Array.Clear(keys, 0, keys.Length);
                    return false;
                }

                byte[] plain;
                using (Aes aes = CreateAes(keys, iv))
                using (ICryptoTransform decryptor = aes.CreateDecryptor())
                {
                    plain = decryptor.TransformFinalBlock(payload, SaltSize + IvSize, cipherLength);
                }

                plainText = new UTF8Encoding(false, true).GetString(plain);
                Array.Clear(keys, 0, keys.Length);
                return true;
            }
            catch (Exception ex) when (ex is FormatException || ex is CryptographicException || ex is DecoderFallbackException)
            {
                return false;
            }
        }

        private byte[] DeriveKeys(byte[] salt)
        {
            using (var derive = new Rfc2898DeriveBytes(_passphrase, salt, Iterations))
            {
                return derive.GetBytes(64);
            }
        }

        private static Aes CreateAes(byte[] keys, byte[] iv)
        {
            Aes aes = Aes.Create();
            aes.KeySize = 256;
            aes.BlockSize = 128;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            aes.Key = Slice(keys, 0, 32);
            aes.IV = iv;
            return aes;
        }

        private static byte[] ComputeMac(byte[] keys, byte[] payload, int length)
        {
            using (var hmac = new HMACSHA256(Slice(keys, 32, 32)))
            {
                return hmac.ComputeHash(payload, 0, length);
            }
        }

        private static byte[] Slice(byte[] source, int offset, int count)
        {
            byte[] result = new byte[count];
            Buffer.BlockCopy(source, offset, result, 0, count);
            return result;
        }

        private static byte[] RandomBytes(int count)
        {
            byte[] result = new byte[count];
            using (RandomNumberGenerator random = RandomNumberGenerator.Create())
            {
                random.GetBytes(result);
            }

            return result;
        }

        private static bool FixedTimeEquals(byte[] expected, byte[] payload, int offset)
        {
            int difference = 0;
            for (int i = 0; i < expected.Length; i++)
            {
                difference |= expected[i] ^ payload[offset + i];
            }

            return difference == 0;
        }
    }
}
