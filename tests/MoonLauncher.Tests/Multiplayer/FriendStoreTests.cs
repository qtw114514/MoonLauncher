using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class FriendStoreTests : IDisposable
    {
        private readonly string _directory;
        private readonly string _filePath;

        public FriendStoreTests()
        {
            _directory = Path.Combine(Path.GetTempPath(), "moonlauncher-tests", Guid.NewGuid().ToString("N"));
            _filePath = Path.Combine(_directory, "friends.json");
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_directory))
                {
                    Directory.Delete(_directory, true);
                }
            }
            catch
            {
            }
        }

        [Fact]
        public void AddPersistsAcrossInstances()
        {
            var store = new FriendStore(_filePath);
            Friend added = store.Add("Alex", "2535466076830001");

            Assert.Equal("Alex", added.Gamertag);
            Assert.True(added.CanInvite);

            var reloaded = new FriendStore(_filePath);
            IList<Friend> friends = reloaded.Load();
            Assert.Single(friends);
            Assert.Equal("Alex", friends[0].Gamertag);
            Assert.Equal("2535466076830001", friends[0].Xuid);
        }

        [Fact]
        public void AddWithoutXuidDisablesInvite()
        {
            var store = new FriendStore(_filePath);
            Friend added = store.Add("Alex", null);

            Assert.Equal(string.Empty, added.Xuid);
            Assert.False(added.CanInvite);
            Assert.False(FriendStore.IsValidXuid(added.Xuid));
        }

        [Fact]
        public void AddRejectsDuplicates()
        {
            var store = new FriendStore(_filePath);
            store.Add("Alex", "123");

            Assert.Throws<InvalidOperationException>(() => store.Add("alex", "456"));
            Assert.Throws<InvalidOperationException>(() => store.Add("Alex", "123"));
            Assert.Single(store.Load());
        }

        [Fact]
        public void AddRejectsBlankGamertag()
        {
            var store = new FriendStore(_filePath);
            Assert.Throws<ArgumentNullException>(() => store.Add("   ", "123"));
        }

        [Fact]
        public void RemoveMatchesByXuidOrGamertag()
        {
            var store = new FriendStore(_filePath);
            store.Add("Alex", "123");
            store.Add("Bo", string.Empty);

            Assert.True(store.Remove("123", null));
            Assert.False(store.Remove("123", null));
            Assert.True(store.Remove(null, "bo"));
            Assert.Empty(store.Load());
        }

        [Fact]
        public void RemovePersists()
        {
            var store = new FriendStore(_filePath);
            store.Add("Alex", "123");
            store.Add("Bo", "456");
            store.Remove("123", null);

            var reloaded = new FriendStore(_filePath);
            IList<Friend> friends = reloaded.Load();
            Assert.Single(friends);
            Assert.Equal("Bo", friends[0].Gamertag);
        }

        [Fact]
        public void CorruptFileFallsBackToEmptyList()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(_filePath, "not json");

            var store = new FriendStore(_filePath);
            Assert.Empty(store.Load());
        }

        [Fact]
        public void IsValidXuidAcceptsDigitsOnly()
        {
            Assert.True(FriendStore.IsValidXuid("2535466076830001"));
            Assert.False(FriendStore.IsValidXuid(string.Empty));
            Assert.False(FriendStore.IsValidXuid(null));
            Assert.False(FriendStore.IsValidXuid("12a4"));
            Assert.False(FriendStore.IsValidXuid("123456789012345678901"));
            Assert.False(FriendStore.IsValidXuid("-123"));
        }
    }
}
