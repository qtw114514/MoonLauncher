using System;
using System.IO;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class TrustedKeyStoreTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-keys-" + Guid.NewGuid().ToString("N"));
        private string StorePath => Path.Combine(_directory, "trusted.json");

        [Fact]
        public void NewStoreHasNoImplicitTrust()
        {
            Assert.Empty(new TrustedKeyStore(StorePath).GetTrustedKeys());
        }

        [Fact]
        public void TrustRequiresMatchingExplicitFingerprintAndPersists()
        {
            var store = new TrustedKeyStore(StorePath);
            Assert.Throws<ArgumentException>(() => store.Trust(UpdateTestData.PublicKey, null));
            Assert.Throws<InvalidDataException>(() => store.Trust(UpdateTestData.PublicKey, new string('0', 64)));
            Assert.Empty(store.GetTrustedKeys());

            store.Trust(UpdateTestData.PublicKey, UpdateTestData.Fingerprint.ToUpperInvariant());

            Assert.Single(new TrustedKeyStore(StorePath).GetTrustedKeys());
        }

        [Fact]
        public void RevokePersistsAndStopsVerification()
        {
            var store = new TrustedKeyStore(StorePath);
            store.Trust(UpdateTestData.PublicKey, UpdateTestData.Fingerprint);
            Assert.True(store.Revoke(UpdateTestData.Fingerprint));
            Assert.False(store.Revoke(UpdateTestData.Fingerprint));
            Assert.Empty(new TrustedKeyStore(StorePath).GetTrustedKeys());
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }
    }
}
