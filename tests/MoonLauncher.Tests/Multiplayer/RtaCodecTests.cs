using MoonLauncher.Core.Json;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class RtaCodecTests
    {
        [Fact]
        public void SubscribeEncodingEscapesResource()
        {
            string encoded = RtaCodec.EncodeSubscribe(7, "https://example.test/\"quoted\"");
            JNode message = JNode.Parse(encoded);

            Assert.Equal(1, message.Get(0).AsNumber());
            Assert.Equal(7, message.Get(1).AsNumber());
            Assert.Equal("https://example.test/\"quoted\"", message.Get(2).AsString());
        }

        [Fact]
        public void ResponsesAndEventsDecode()
        {
            RtaMessage subscribed = RtaCodec.Decode("[1,2,0,\"sub\",{\"ConnectionId\":\"connection\"}]");
            RtaMessage evt = RtaCodec.Decode("[3,\"sub\",{\"value\":4}]");
            RtaMessage resync = RtaCodec.Decode("[1000]");

            Assert.Equal(RtaMessageKind.Subscribe, subscribed.Kind);
            Assert.Equal(2, subscribed.SequenceId);
            Assert.Equal("connection", subscribed.Data["ConnectionId"].AsString());
            Assert.Equal(RtaMessageKind.Event, evt.Kind);
            Assert.Equal(4, evt.Data["value"].AsNumber());
            Assert.Equal(RtaMessageKind.Resync, resync.Kind);
        }

        [Theory]
        [InlineData("not-json")]
        [InlineData("{}")]
        [InlineData("[]")]
        [InlineData("[1,2,0]")]
        [InlineData("[3,\"sub\"]")]
        [InlineData("[1,-1,0,\"sub\",{}]")]
        [InlineData("[3,null,{}]")]
        public void InvalidMessagesAreRejected(string text)
        {
            Assert.Throws<MultiplayerException>(() => RtaCodec.Decode(text));
        }

        [Fact]
        public void DeduplicatorIsBounded()
        {
            var deduplicator = new RtaEventDeduplicator(2);
            Assert.True(deduplicator.TryAccept(Event(1)));
            Assert.False(deduplicator.TryAccept(Event(1)));
            Assert.True(deduplicator.TryAccept(Event(2)));
            Assert.True(deduplicator.TryAccept(Event(3)));
            Assert.True(deduplicator.TryAccept(Event(1)));
        }

        private static RtaEvent Event(int value)
        {
            var data = JNode.CreateObject();
            data["value"] = JNode.CreateNumber(value);
            return new RtaEvent { SubscriptionId = "sub", Data = data };
        }
    }
}
