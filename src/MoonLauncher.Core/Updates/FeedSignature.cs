using System;
using System.Security.Cryptography;
using System.Text;

namespace MoonLauncher.Core.Updates
{
    public static class FeedSignature
    {
        public const string Algorithm = "rsa-sha256";

        public static string CreateKeyPair(int keySize, out string publicKeyXml)
        {
            using (var rsa = RSA.Create())
            {
                rsa.KeySize = keySize;
                publicKeyXml = rsa.ToXmlString(false);
                return rsa.ToXmlString(true);
            }
        }

        public static string PublicKeyFromPrivate(string privateKeyXml)
        {
            using (var rsa = RSA.Create())
            {
                rsa.FromXmlString(privateKeyXml);
                return rsa.ToXmlString(false);
            }
        }

        public static string NormalizePublicKey(string publicKeyXml)
        {
            if (string.IsNullOrWhiteSpace(publicKeyXml))
            {
                throw new ArgumentException("public key is required", "publicKeyXml");
            }

            using (var rsa = RSA.Create())
            {
                rsa.FromXmlString(publicKeyXml);
                return rsa.ToXmlString(false);
            }
        }

        public static string Fingerprint(string publicKeyXml)
        {
            publicKeyXml = NormalizePublicKey(publicKeyXml);
            using (var sha = SHA256.Create())
            {
                return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(publicKeyXml)));
            }
        }

        public static string Sign(byte[] payload, string privateKeyXml)
        {
            using (var rsa = RSA.Create())
            {
                rsa.FromXmlString(privateKeyXml);
                return Convert.ToBase64String(rsa.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            }
        }

        public static bool Verify(byte[] payload, string signature, string publicKeyXml)
        {
            try
            {
                using (var rsa = RSA.Create())
                {
                    rsa.FromXmlString(publicKeyXml);
                    return rsa.VerifyData(payload, Convert.FromBase64String(signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                }
            }
            catch (FormatException)
            {
                return false;
            }
            catch (CryptographicException)
            {
                return false;
            }
        }

        public static string Hex(byte[] bytes)
        {
            var builder = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
            {
                builder.Append(bytes[i].ToString("x2"));
            }

            return builder.ToString();
        }
    }
}
