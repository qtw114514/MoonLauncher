using System;
using System.IO;
using System.Linq;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class FeedCodecTests
    {
        [Fact]
        public void SignedPayloadRoundTripsIncludingConfig()
        {
            UpdateFeed feed = UpdateTestData.Feed();
            feed.MinSupported = "1.0.0";
            feed.Config = JNode.Parse("{\"mirrors\":[\"https://mirror.example\"]}");

            UpdateFeed decoded = FeedCodec.DecodeAndVerify(UpdateTestData.Envelope(feed), new[] { UpdateTestData.TrustedKey() });

            Assert.Equal(1, decoded.Revision);
            Assert.Equal("1.2.0", decoded.Artifacts[0].Version);
            Assert.Equal("https://mirror.example", decoded.Config["mirrors"].Get(0).AsString());
        }

        [Fact]
        public void ChangedPayloadFailsSignature()
        {
            string envelope = UpdateTestData.Envelope(UpdateTestData.Feed());
            var root = JNode.Parse(envelope);
            byte[] payload = Convert.FromBase64String(root["payload"].AsString());
            payload[payload.Length - 2] ^= 1;
            root["payload"] = JNode.CreateString(Convert.ToBase64String(payload));

            Assert.Throws<InvalidDataException>(() => FeedCodec.DecodeAndVerify(root.Serialize(), new[] { UpdateTestData.TrustedKey() }));
        }

        [Fact]
        public void UntrustedAndRevokedKeyCannotVerify()
        {
            string envelope = UpdateTestData.Envelope(UpdateTestData.Feed());
            Assert.Throws<InvalidDataException>(() => FeedCodec.DecodeAndVerify(envelope, Array.Empty<UpdatePublicKey>()));
        }

        [Fact]
        public void UnknownSchemaIsRejectedEvenWithValidSignature()
        {
            var root = JNode.Parse(UpdateTestData.Envelope(UpdateTestData.Feed()));
            root["schema"] = JNode.CreateNumber(1);
            Assert.Throws<InvalidDataException>(() => FeedCodec.DecodeAndVerify(root.Serialize(), new[] { UpdateTestData.TrustedKey() }));
        }

        [Fact]
        public void DuplicateSystemIdentityIsRejectedBeforeSigning()
        {
            UpdateFeed feed = UpdateTestData.Feed();
            feed.Artifacts.Add(UpdateTestData.Artifact("2.0.0"));
            Assert.Throws<InvalidDataException>(() => UpdateTestData.Envelope(feed));
        }

        [Fact]
        public void AnyTrustedRotationKeyCanVerify()
        {
            string otherPublic;
            string otherPrivate = FeedSignature.CreateKeyPair(2048, out otherPublic);
            string envelope = FeedCodec.CreateSignedEnvelope(UpdateTestData.Feed(), new[] { UpdateTestData.PrivateKey, otherPrivate });

            UpdateFeed feed = FeedCodec.DecodeAndVerify(envelope, new[] { new UpdatePublicKey(FeedSignature.Fingerprint(otherPublic), otherPublic) });

            Assert.Equal(1, feed.Revision);
        }

        [Fact]
        public void RejectsMismatchedPlatformAndPackageFormats()
        {
            UpdateFeed badMac = UpdateTestData.Feed();
            badMac.Artifacts[0].Os = "macos";
            badMac.Artifacts[0].Ui = "avalonia";
            badMac.Artifacts[0].Package = "exe";
            Assert.Throws<InvalidDataException>(() => UpdateTestData.Envelope(badMac));

            UpdateFeed badLinux = UpdateTestData.Feed();
            badLinux.Artifacts[0].Os = "linux";
            badLinux.Artifacts[0].Ui = "avalonia";
            badLinux.Artifacts[0].Package = "zip";
            Assert.Throws<InvalidDataException>(() => UpdateTestData.Envelope(badLinux));

            UpdateFeed goodMac = UpdateTestData.Feed();
            goodMac.Artifacts[0].Os = "macos";
            goodMac.Artifacts[0].Arch = "arm64";
            goodMac.Artifacts[0].Ui = "avalonia";
            goodMac.Artifacts[0].Package = "zip";
            UpdateFeed decodedMac = FeedCodec.DecodeAndVerify(UpdateTestData.Envelope(goodMac), new[] { UpdateTestData.TrustedKey() });
            Assert.Equal("zip", decodedMac.Artifacts[0].Package);
        }
    }
}
