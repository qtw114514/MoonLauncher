using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Servers
{
    public sealed class CustomServerStore
    {
        private readonly object _gate = new object();
        private readonly string _filePath;
        private List<NetworkServerSeed> _servers;
        private bool _loaded;

        public CustomServerStore() : this(Path.Combine(AppPaths.ConfigDir, "network-servers.json"))
        {
        }

        public CustomServerStore(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                throw new ArgumentNullException("filePath");
            }

            _filePath = filePath;
        }

        public IList<NetworkServerSeed> Load()
        {
            lock (_gate)
            {
                EnsureLoadedLocked();
                return new List<NetworkServerSeed>(_servers);
            }
        }

        public NetworkServerSeed Add(string name, string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentNullException("address");
            }

            int port;
            string host = ServerAddressSplitter.TrySplitHostAndPort(address, out port);
            if (host == null)
            {
                throw new InvalidDataException("address");
            }

            string trimmedName = string.IsNullOrWhiteSpace(name) ? host : name.Trim();
            lock (_gate)
            {
                EnsureLoadedLocked();
                string key = BuildKey(host, port);
                for (int i = 0; i < _servers.Count; i++)
                {
                    if (string.Equals(BuildKey(_servers[i].Host, _servers[i].Port), key, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("duplicate server");
                    }
                }

                var seed = new NetworkServerSeed
                {
                    Name = trimmedName,
                    Host = host,
                    Port = port,
                    Description = string.Empty,
                    VerifiedOnlineMode = null,
                    Source = NetworkServerSource.Custom,
                };
                _servers.Add(seed);
                SaveLocked();
                return seed;
            }
        }

        public bool Remove(string host, int port)
        {
            lock (_gate)
            {
                EnsureLoadedLocked();
                string key = BuildKey(host, port);
                for (int i = 0; i < _servers.Count; i++)
                {
                    if (string.Equals(BuildKey(_servers[i].Host, _servers[i].Port), key, StringComparison.OrdinalIgnoreCase))
                    {
                        _servers.RemoveAt(i);
                        SaveLocked();
                        return true;
                    }
                }

                return false;
            }
        }

        private static string BuildKey(string host, int port)
        {
            return (host ?? string.Empty).Trim().ToUpperInvariant() + "|" + port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private void EnsureLoadedLocked()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            _servers = new List<NetworkServerSeed>();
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

                    string host = item["host"] != null && item["host"].Type == JNodeType.String ? item["host"].AsString() : null;
                    int port = (int)(item["port"] != null && item["port"].Type == JNodeType.Number ? item["port"].AsNumber() : 0);
                    if (string.IsNullOrWhiteSpace(host) || port < 1 || port > 65535)
                    {
                        continue;
                    }

                    string name = item["name"] != null && item["name"].Type == JNodeType.String ? item["name"].AsString() : null;
                    _servers.Add(new NetworkServerSeed
                    {
                        Name = string.IsNullOrWhiteSpace(name) ? host : name,
                        Host = host.Trim(),
                        Port = port,
                        Description = string.Empty,
                        VerifiedOnlineMode = null,
                        Source = NetworkServerSource.Custom,
                    });
                }
            }
            catch (Exception ex)
            {
                Log.Warn("network-servers.json reset (" + ex.Message + ")");
                _servers = new List<NetworkServerSeed>();
            }
        }

        // 原子替换；任何一步失败都保留原有文件（必要时留 .bak），异常向上传播由调用方处理
        private void SaveLocked()
        {
            var root = JNode.CreateArray();
            foreach (NetworkServerSeed seed in _servers)
            {
                var node = JNode.CreateObject();
                node["name"] = JNode.CreateString(seed.Name ?? string.Empty);
                node["host"] = JNode.CreateString(seed.Host ?? string.Empty);
                node["port"] = JNode.CreateNumber(seed.Port);
                root.Add(node);
            }

            string directory = Path.GetDirectoryName(Path.GetFullPath(_filePath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tempPath, root.Serialize());
                ReplaceFileAtomically(tempPath, _filePath);
                tempPath = null;
            }
            finally
            {
                if (tempPath != null)
                {
                    TryDelete(tempPath);
                }
            }
        }

        private static void ReplaceFileAtomically(string tempPath, string targetPath)
        {
            if (File.Exists(targetPath))
            {
                try
                {
                    File.Replace(tempPath, targetPath, null);
                    return;
                }
                catch (Exception ex) when (ex is PlatformNotSupportedException || ex is UnauthorizedAccessException || ex is IOException)
                {
                    // 下一步会先备份再删除目标；替换失败异常继续向上传播
                }

                File.Copy(targetPath, targetPath + ".bak", true);
            }

            File.Move(tempPath, targetPath);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
