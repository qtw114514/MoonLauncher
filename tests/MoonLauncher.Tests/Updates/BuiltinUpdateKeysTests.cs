using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class BuiltinUpdateKeysTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-builtin-keys-" + Guid.NewGuid().ToString("N"));
        private string StorePath => Path.Combine(_directory, "trusted.json");

        [Fact]
        public void BuiltinKeyFingerprintMatchesReleaseKey()
        {
            Assert.Equal(
                "1d5aa3b4f3fbbca6618ffb27f4d5b2b886266d16083b0983be88fbb06f32d307",
                FeedSignature.Fingerprint(BuiltinUpdateKeys.PublicKeyXml));
        }

        [Fact]
        public void BuiltinKeysAreTrustedWithEmptyFileStore()
        {
            var store = new TrustedKeyStore(StorePath, BuiltinUpdateKeys.Keys);

            IList<UpdatePublicKey> keys = store.GetTrustedKeys();

            Assert.Single(keys);
            Assert.Equal(FeedSignature.Fingerprint(BuiltinUpdateKeys.PublicKeyXml), keys[0].Fingerprint);
        }

        [Fact]
        public void BuiltinKeysCannotBeRevoked()
        {
            var store = new TrustedKeyStore(StorePath, BuiltinUpdateKeys.Keys);
            string fingerprint = FeedSignature.Fingerprint(BuiltinUpdateKeys.PublicKeyXml);

            Assert.False(store.Revoke(fingerprint));
            Assert.Single(store.GetTrustedKeys());
        }

        [Fact]
        public void EmptyFileStoreVerifiesFeedSignedByBuiltinKey()
        {
            var store = new TrustedKeyStore(StorePath, new[] { UpdateTestData.TrustedKey() });
            string envelope = UpdateTestData.Envelope(UpdateTestData.Feed());

            UpdateFeed feed = FeedCodec.DecodeAndVerify(envelope, store.GetTrustedKeys());

            Assert.Equal("stable", feed.Channel);
        }

        [Fact]
        public void FileKeysMergeWithBuiltinAndStayRevocable()
        {
            var store = new TrustedKeyStore(StorePath, BuiltinUpdateKeys.Keys);
            store.Trust(UpdateTestData.PublicKey, UpdateTestData.Fingerprint);

            IList<UpdatePublicKey> keys = store.GetTrustedKeys();
            Assert.Equal(2, keys.Count);
            Assert.Equal(FeedSignature.Fingerprint(BuiltinUpdateKeys.PublicKeyXml), keys[0].Fingerprint);

            Assert.True(store.Revoke(UpdateTestData.Fingerprint));
            Assert.Single(store.GetTrustedKeys());
        }

        [Fact]
        public void FileCopyOfBuiltinKeyIsNotDuplicated()
        {
            var store = new TrustedKeyStore(StorePath, BuiltinUpdateKeys.Keys);
            store.Trust(BuiltinUpdateKeys.PublicKeyXml, FeedSignature.Fingerprint(BuiltinUpdateKeys.PublicKeyXml));

            Assert.Single(store.GetTrustedKeys());
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }
    }
}
