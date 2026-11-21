using System;
using System.IO;
using System.Security.Cryptography;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class L1TrustTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-trust-" + Guid.NewGuid().ToString("N"));

        public L1TrustTests()
        {
            Directory.CreateDirectory(_directory);
        }

        [Fact]
        public void UnsignedPluginNeedsBothEnablementAndExactRiskConfirmation()
        {
            string assembly = WriteAssembly(new byte[] { 1, 2, 3 });
            L1PluginManifest manifest = Manifest(assembly, null);
            var trust = new L1TrustPolicy();

            Assert.Throws<PluginTrustException>(() => trust.Authorize(manifest, assembly, true));
            trust.ConfirmUnsignedRisk(manifest);
            Assert.Throws<PluginTrustException>(() => trust.Authorize(manifest, assembly, false));
            trust.Authorize(manifest, assembly, true);
        }

        [Fact]
        public void TrustedRsaSignatureAuthorizesOriginalAssemblyOnly()
        {
            byte[] content = { 4, 5, 6 };
            string assembly = WriteAssembly(content);
            using (RSA rsa = RSA.Create(2048))
            {
                L1PluginManifest unsigned = Manifest(assembly, null);
                string signature = Convert.ToBase64String(rsa.SignData(unsigned.SignaturePayload(), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                L1PluginManifest signed = Manifest(assembly, signature);
                var trust = new L1TrustPolicy();
                trust.AddTrustedKey("release.plugins", rsa);
                trust.Authorize(signed, assembly, false);

                File.WriteAllBytes(assembly, new byte[] { 9 });
                Assert.Throws<PluginTrustException>(() => trust.Authorize(signed, assembly, false));
            }
        }

        [Fact]
        public void InvalidSignatureNeverFallsBackToUnsignedConfirmation()
        {
            string assembly = WriteAssembly(new byte[] { 7 });
            L1PluginManifest unsigned = Manifest(assembly, null);
            L1PluginManifest signed = Manifest(assembly, Convert.ToBase64String(new byte[256]));
            var trust = new L1TrustPolicy();
            trust.ConfirmUnsignedRisk(unsigned);

            Assert.Throws<PluginTrustException>(() => trust.Authorize(signed, assembly, true));
        }

        private L1PluginManifest Manifest(string assembly, string signature)
        {
            string hash = Hash(assembly);
            string signatureJson = signature == null ? string.Empty :
                ",\"signature\":{\"algorithm\":\"rsa-sha256\",\"keyId\":\"release.plugins\",\"value\":\"" + signature + "\"}";
            string json = "{\"schema\":1,\"id\":\"signed-sample\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"entry\":\"plugin.dll\",\"sha256\":\"" + hash + "\"" + signatureJson + "}";
            return L1ManifestParser.Parse(json);
        }

        private string WriteAssembly(byte[] bytes)
        {
            string path = Path.Combine(_directory, "plugin.dll");
            File.WriteAllBytes(path, bytes);
            return path;
        }

        private static string Hash(string path)
        {
            using (var sha = SHA256.Create())
            {
                return string.Concat(Array.ConvertAll(sha.ComputeHash(File.ReadAllBytes(path)), value => value.ToString("x2")));
            }
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_directory, true);
            }
            catch
            {
            }
        }
    }
}
