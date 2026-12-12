using System;
using System.IO;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public class ScaffoldingIdentityStoreTests : IDisposable
    {
        private readonly string _dir;

        public ScaffoldingIdentityStoreTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-scaffolding-id-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [Fact]
        public void MachineIdAndUserIdAreGeneratedAndPersistedAcrossReloads()
        {
            var first = new ScaffoldingIdentityStore(_dir);
            string machineId = first.GetOrCreateMachineId();
            string userId = first.GetOrCreateUserId();

            Assert.True(ScaffoldingIdentityStore.IsLowerHex(machineId, 32));
            Assert.True(ScaffoldingIdentityStore.IsLowerHex(userId, 32));
            Assert.NotEqual(machineId, userId);

            var second = new ScaffoldingIdentityStore(_dir);
            Assert.Equal(machineId, second.GetOrCreateMachineId());
            Assert.Equal(userId, second.GetOrCreateUserId());
        }

        [Fact]
        public void EmptyOrCorruptUserIdFileIsRegenerated()
        {
            string userIdPath = Path.Combine(_dir, "user-id");
            File.WriteAllText(userIdPath, string.Empty);

            string regenerated = ScaffoldingIdentityStore.LoadOrCreateId(userIdPath);
            Assert.True(ScaffoldingIdentityStore.IsLowerHex(regenerated, 32));
            Assert.Equal(regenerated, File.ReadAllText(userIdPath));

            File.WriteAllText(userIdPath, "gggggggggggggggggggggggggggggggg");
            string replaced = ScaffoldingIdentityStore.LoadOrCreateId(userIdPath);
            Assert.True(ScaffoldingIdentityStore.IsLowerHex(replaced, 32));
            Assert.Equal(replaced, File.ReadAllText(userIdPath));
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }
    }
}
