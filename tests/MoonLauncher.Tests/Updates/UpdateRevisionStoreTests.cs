using System;
using System.IO;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class UpdateRevisionStoreTests : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), "ml-revision-" + Guid.NewGuid().ToString("N"), "revisions.json");

        [Fact]
        public void RevisionPersistsPerChannelAndRejectsRollback()
        {
            var store = new UpdateRevisionStore(_path);
            store.Commit(UpdateTestData.Feed(channel: "stable", revision: 10));
            store.Commit(UpdateTestData.Feed(channel: "beta", revision: 3));

            var loaded = new UpdateRevisionStore(_path);
            Assert.Equal(10, loaded.GetRevision("stable"));
            Assert.Equal(3, loaded.GetRevision("beta"));
            Assert.Throws<InvalidDataException>(() => loaded.Commit(UpdateTestData.Feed(channel: "stable", revision: 9)));
            Assert.Equal(10, new UpdateRevisionStore(_path).GetRevision("stable"));
        }

        public void Dispose()
        {
            string directory = Path.GetDirectoryName(_path);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
