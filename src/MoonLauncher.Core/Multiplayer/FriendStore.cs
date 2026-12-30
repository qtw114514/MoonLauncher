using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class FriendStore
    {
        private readonly object _gate = new object();
        private readonly string _filePath;
        private List<Friend> _friends;
        private bool _loaded;

        public FriendStore()
            : this(Path.Combine(AppPaths.ConfigDir, "friends.json"))
        {
        }

        public FriendStore(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                throw new ArgumentNullException("filePath");
            }

            _filePath = filePath;
        }

        public static bool IsValidXuid(string xuid)
        {
            if (string.IsNullOrEmpty(xuid) || xuid.Length > 20)
            {
                return false;
            }

            ulong ignored;
            return ulong.TryParse(xuid, NumberStyles.None, CultureInfo.InvariantCulture, out ignored);
        }

        public IList<Friend> Load()
        {
            lock (_gate)
            {
                EnsureLoadedLocked();
                return CloneLocked();
            }
        }

        public Friend Add(string gamertag, string xuid)
        {
            if (string.IsNullOrWhiteSpace(gamertag))
            {
                throw new ArgumentNullException("gamertag");
            }

            gamertag = gamertag.Trim();
            xuid = string.IsNullOrWhiteSpace(xuid) ? string.Empty : xuid.Trim();
            lock (_gate)
            {
                EnsureLoadedLocked();
                foreach (Friend existing in _friends)
                {
                    bool sameXuid = xuid.Length > 0 && existing.Xuid != null &&
                        string.Equals(existing.Xuid, xuid, StringComparison.OrdinalIgnoreCase);
                    bool sameTag = string.Equals(existing.Gamertag, gamertag, StringComparison.OrdinalIgnoreCase);
                    if (sameXuid || sameTag)
                    {
                        throw new InvalidOperationException("duplicate friend");
                    }
                }

                var friend = new Friend
                {
                    Xuid = xuid,
                    Gamertag = gamertag,
                    IsOnline = false,
                    CanInvite = IsValidXuid(xuid),
                };
                List<Friend> snapshot = new List<Friend>(_friends);
                _friends.Add(friend);
                if (!SaveLocked())
                {
                    _friends = snapshot;
                }

                return friend;
            }
        }

        public bool Remove(string xuid, string gamertag)
        {
            lock (_gate)
            {
                EnsureLoadedLocked();
                for (int i = 0; i < _friends.Count; i++)
                {
                    Friend friend = _friends[i];
                    bool match = !string.IsNullOrEmpty(xuid) && friend.Xuid != null &&
                        string.Equals(friend.Xuid, xuid, StringComparison.OrdinalIgnoreCase);
                    if (!match && !string.IsNullOrEmpty(gamertag))
                    {
                        match = string.Equals(friend.Gamertag, gamertag, StringComparison.OrdinalIgnoreCase);
                    }

                    if (!match)
                    {
                        continue;
                    }

                    List<Friend> snapshot = new List<Friend>(_friends);
                    _friends.RemoveAt(i);
                    if (!SaveLocked())
                    {
                        _friends = snapshot;
                    }

                    return true;
                }

                return false;
            }
        }

        private void EnsureLoadedLocked()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            _friends = new List<Friend>();
            if (!File.Exists(_filePath))
            {
                return;
            }

            try
            {
                JNode parsed = JNode.Parse(File.ReadAllText(_filePath));
                if (parsed.Type != JNodeType.Array)
                {
                    throw new FormatException("root is not a JSON array");
                }

                for (int i = 0; i < parsed.Count; i++)
                {
                    JNode item = parsed.Get(i);
                    if (item == null || item.Type != JNodeType.Object)
                    {
                        continue;
                    }

                    string gamertag = MultiplayerProtocol.String(item["gamertag"]);
                    if (string.IsNullOrWhiteSpace(gamertag))
                    {
                        continue;
                    }

                    string xuid = MultiplayerProtocol.String(item["xuid"]) ?? string.Empty;
                    _friends.Add(new Friend
                    {
                        Xuid = xuid,
                        Gamertag = gamertag,
                        IsOnline = false,
                        CanInvite = IsValidXuid(xuid),
                    });
                }
            }
            catch (Exception ex)
            {
                Log.Warn(L.Settings.CorruptReset + " (" + ex.Message + ")");
                try
                {
                    File.Copy(_filePath, _filePath + ".bak", true);
                }
                catch
                {
                }

                _friends = new List<Friend>();
            }
        }

        private bool SaveLocked()
        {
            var root = JNode.CreateArray();
            foreach (Friend friend in _friends)
            {
                var node = JNode.CreateObject();
                node["xuid"] = JNode.CreateString(friend.Xuid ?? string.Empty);
                node["gamertag"] = JNode.CreateString(friend.Gamertag ?? string.Empty);
                root.Add(node);
            }

            string tempPath = _filePath + ".tmp";
            try
            {
                string directory = Path.GetDirectoryName(Path.GetFullPath(_filePath));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(tempPath, root.Serialize());
                if (File.Exists(_filePath))
                {
                    File.Replace(tempPath, _filePath, null);
                }
                else
                {
                    File.Move(tempPath, _filePath);
                }

                return true;
            }
            catch (Exception ex)
            {
                Log.Warn(L.Settings.SaveFailed + ": " + ex.Message);
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                }

                return false;
            }
        }

        private IList<Friend> CloneLocked()
        {
            var result = new List<Friend>(_friends.Count);
            foreach (Friend friend in _friends)
            {
                result.Add(new Friend
                {
                    Xuid = friend.Xuid,
                    Gamertag = friend.Gamertag,
                    IsOnline = friend.IsOnline,
                    CanInvite = friend.CanInvite,
                });
            }

            return result;
        }
    }
}
