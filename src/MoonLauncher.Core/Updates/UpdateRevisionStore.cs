using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Updates
{
    public interface IUpdateRevisionStore
    {
        long GetRevision(string channel);
        void Commit(UpdateFeed feed);
    }

    public sealed class UpdateRevisionStore : IUpdateRevisionStore
    {
        private readonly string _path;
        private readonly Dictionary<string, long> _revisions = new Dictionary<string, long>(StringComparer.Ordinal);

        public UpdateRevisionStore(string path)
        {
            _path = Path.GetFullPath(path);
            if (!File.Exists(_path)) return;
            try
            {
                var root = JNode.Parse(File.ReadAllText(_path));
                if (root == null || root.Type != JNodeType.Object || root["revisions"] == null || root["revisions"].Type != JNodeType.Object)
                {
                    throw new InvalidDataException(L.Updates.InvalidRevisionStore);
                }

                foreach (var pair in root["revisions"].Properties())
                {
                    if (pair.Value == null || pair.Value.Type != JNodeType.Number || pair.Value.AsNumber() < 0
                        || pair.Value.AsNumber() > 9007199254740991L || pair.Value.AsNumber() != Math.Floor(pair.Value.AsNumber()))
                    {
                        throw new InvalidDataException(L.Updates.InvalidRevisionStore);
                    }

                    _revisions[pair.Key] = (long)pair.Value.AsNumber();
                }
            }
            catch (Exception ex) when (ex is FormatException || ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
            {
                _revisions.Clear();
                Log.Warn("invalid update revision store ignored: " + ex.Message);
            }
        }

        public long GetRevision(string channel)
        {
            lock (_revisions)
            {
                long revision;
                return _revisions.TryGetValue(channel, out revision) ? revision : 0;
            }
        }

        public void Commit(UpdateFeed feed)
        {
            if (feed == null) throw new ArgumentNullException("feed");
            lock (_revisions)
            {
                long current = GetRevision(feed.Channel);
                if (feed.Revision < current) throw new InvalidDataException(L.Updates.RevisionRollback);
                _revisions[feed.Channel] = feed.Revision;
                try
                {
                    Save();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Log.Warn("update revision store save failed: " + ex.Message);
                }
            }
        }

        private void Save()
        {
            string directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            var root = JNode.CreateObject();
            var revisions = JNode.CreateObject();
            foreach (var pair in _revisions) revisions[pair.Key] = JNode.CreateNumber(pair.Value);
            root["revisions"] = revisions;
            string temp = _path + ".tmp";
            File.WriteAllText(temp, root.Serialize());
            if (File.Exists(_path)) File.Replace(temp, _path, null);
            else File.Move(temp, _path);
        }
    }

    public sealed class MemoryRevisionStore : IUpdateRevisionStore
    {
        private readonly Dictionary<string, long> _revisions = new Dictionary<string, long>(StringComparer.Ordinal);

        public long GetRevision(string channel)
        {
            lock (_revisions)
            {
                long revision;
                return _revisions.TryGetValue(channel, out revision) ? revision : 0;
            }
        }

        public void Commit(UpdateFeed feed)
        {
            if (feed == null) throw new ArgumentNullException("feed");
            lock (_revisions)
            {
                if (feed.Revision < GetRevision(feed.Channel)) throw new InvalidDataException(L.Updates.RevisionRollback);
                _revisions[feed.Channel] = feed.Revision;
            }
        }
    }
}
