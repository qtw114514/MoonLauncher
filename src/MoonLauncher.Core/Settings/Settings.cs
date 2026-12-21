using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Settings
{
    public sealed class Settings : IDisposable
    {
        private const int SaveDelayMilliseconds = 500;

        private static readonly object FileWriteGate = new object();

        private readonly object _gate = new object();
        private readonly object _saveGate = new object();
        private readonly string _filePath;
        private readonly Dictionary<string, JNode> _pendingWrites = new Dictionary<string, JNode>();
        private JNode _root;
        private Timer _saveTimer;
        private bool _loaded;
        private bool _disposed;

        // key 为改动涉及的键；null 表示任意
        public event Action<string> Changed;

        public Settings()
            : this(Path.Combine(AppPaths.ConfigDir, "settings.json"))
        {
        }

        public Settings(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                throw new ArgumentNullException("filePath");
            }

            _filePath = filePath;
        }

        public string FilePath
        {
            get { return _filePath; }
        }

        public string GetString(string key, string defaultValue)
        {
            lock (_gate)
            {
                JNode node = FindLocked(key);
                return node != null && node.Type == JNodeType.String ? node.AsString() : defaultValue;
            }
        }

        public int GetInt(string key, int defaultValue)
        {
            lock (_gate)
            {
                JNode node = FindLocked(key);
                return node != null && node.Type == JNodeType.Number ? (int)node.AsNumber() : defaultValue;
            }
        }

        public double GetDouble(string key, double defaultValue)
        {
            lock (_gate)
            {
                JNode node = FindLocked(key);
                return node != null && node.Type == JNodeType.Number ? node.AsNumber() : defaultValue;
            }
        }

        public bool GetBool(string key, bool defaultValue)
        {
            lock (_gate)
            {
                JNode node = FindLocked(key);
                return node != null && node.Type == JNodeType.Bool ? node.AsBool() : defaultValue;
            }
        }

        // 读任意类型的节点（数组 / 对象追加改写的入口）；缺键返回 null
        public JNode GetNode(string key)
        {
            lock (_gate)
            {
                return FindLocked(key);
            }
        }

        public IList<string> GetStringList(string key)
        {
            lock (_gate)
            {
                JNode node = FindLocked(key);
                if (node == null || node.Type != JNodeType.Array)
                {
                    return null;
                }

                var list = new List<string>();
                for (int i = 0; i < node.Count; i++)
                {
                    JNode item = node.Get(i);
                    if (item != null && item.Type == JNodeType.String)
                    {
                        list.Add(item.AsString());
                    }
                }

                return list;
            }
        }

        public void Set(string key, string value)
        {
            SetNode(key, JNode.CreateString(value));
        }

        public void Set(string key, int value)
        {
            SetNode(key, JNode.CreateNumber(value));
        }

        public void Set(string key, double value)
        {
            SetNode(key, JNode.CreateNumber(value));
        }

        public void Set(string key, bool value)
        {
            SetNode(key, JNode.CreateBool(value));
        }

        public void SetNode(string key, JNode value)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentNullException("key");
            }

            lock (_gate)
            {
                EnsureLoadedLocked();
                JNode parent = _root;
                string[] parts = key.Split('.');
                for (int i = 0; i < parts.Length - 1; i++)
                {
                    JNode next = parent[parts[i]];
                    if (next == null || next.Type != JNodeType.Object)
                    {
                        next = JNode.CreateObject();
                        parent[parts[i]] = next;
                    }

                    parent = next;
                }

                parent[parts[parts.Length - 1]] = value;
                _pendingWrites[key] = value;
                ScheduleSaveLocked();
            }

            RaiseChanged(key);
        }

        public bool Remove(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentNullException("key");
            }

            bool removed;
            lock (_gate)
            {
                EnsureLoadedLocked();
                string[] parts = key.Split('.');
                var chain = new JNode[parts.Length];
                chain[0] = _root;
                JNode node = _root;
                for (int i = 1; i < parts.Length; i++)
                {
                    node = node[parts[i - 1]];
                    if (node == null || node.Type != JNodeType.Object)
                    {
                        return false;
                    }

                    chain[i] = node;
                }

                removed = chain[parts.Length - 1].Remove(parts[parts.Length - 1]);
                if (!removed)
                {
                    return false;
                }

                _pendingWrites[key] = null;

                for (int i = parts.Length - 1; i >= 1; i--)
                {
                    if (chain[i].Count != 0)
                    {
                        break;
                    }

                    chain[i - 1].Remove(parts[i - 1]);
                }

                ScheduleSaveLocked();
            }

            RaiseChanged(key);
            return true;
        }

        public void SaveNow()
        {
            lock (_saveGate)
            {
                string text;
                lock (_gate)
                {
                    // 不因 _disposed 直接返回：Dispose 需要冲刷仍在等待的修改
                    if (_saveTimer != null)
                    {
                        _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
                    }

                    EnsureLoadedLocked();
                    text = BuildMergedTextLocked();
                }

                string tempPath = null;
                try
                {
                    lock (FileWriteGate)
                    {
                        string directory = Path.GetDirectoryName(Path.GetFullPath(_filePath));
                        if (!string.IsNullOrEmpty(directory))
                        {
                            Directory.CreateDirectory(directory);
                        }

                        tempPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        File.WriteAllText(tempPath, text);
                        RestrictFile(tempPath);
                        ReplaceFileAtomically(tempPath, _filePath);
                        RestrictFile(_filePath);
                        tempPath = null;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn(L.Settings.SaveFailed + ": " + ex.Message);
                }
                finally
                {
                    if (tempPath != null && File.Exists(tempPath))
                    {
                        try
                        {
                            File.Delete(tempPath);
                        }
                        catch
                        {
                        }
                    }
                }
            }
        }

        // 同一路径可能同时存在多个 Settings 实例（各自持有加载时的旧快照）。
        // 保存时以磁盘当前内容为基础、只套用本实例的变更集，避免整树覆盖造成丢失更新。
        private string BuildMergedTextLocked()
        {
            JNode merged;
            lock (FileWriteGate)
            {
                JNode onDisk = TryReadFileRootLocked();
                if (onDisk == null)
                {
                    merged = _root;
                }
                else
                {
                    ApplyPendingWritesLocked(onDisk);
                    merged = onDisk;
                }
            }

            string text = merged.Serialize();
            _pendingWrites.Clear();
            return text;
        }

        // 读取磁盘当前 root；不存在或损坏返回 null（损坏时沿用现有备份 + 重置语义）
        private JNode TryReadFileRootLocked()
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            try
            {
                using (var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                {
                    JNode parsed = JNode.Parse(reader.ReadToEnd());
                    if (parsed.Type != JNodeType.Object)
                    {
                        throw new FormatException("root is not a JSON object");
                    }

                    return parsed;
                }
            }
            catch (Exception ex)
            {
                Log.Warn(L.Settings.CorruptReset + " (" + ex.Message + ")");
                try
                {
                    File.Copy(_filePath, _filePath + ".bak", true);
                    RestrictFile(_filePath + ".bak");
                }
                catch
                {
                }

                return null;
            }
        }

        private void ApplyPendingWritesLocked(JNode target)
        {
            foreach (var pair in _pendingWrites)
            {
                string[] parts = pair.Key.Split('.');
                var chain = new JNode[parts.Length];
                chain[0] = target;
                JNode parent = target;
                bool pathMissing = false;
                for (int i = 0; i < parts.Length - 1; i++)
                {
                    JNode next = parent[parts[i]];
                    if (next == null || next.Type != JNodeType.Object)
                    {
                        if (pair.Value == null)
                        {
                            pathMissing = true;
                            break;
                        }

                        next = JNode.CreateObject();
                        parent[parts[i]] = next;
                    }

                    chain[i + 1] = next;
                    parent = next;
                }

                if (pathMissing)
                {
                    continue;
                }

                string leaf = parts[parts.Length - 1];
                if (pair.Value == null)
                {
                    if (!parent.Remove(leaf))
                    {
                        continue;
                    }

                    // 与 Remove 语义一致：自底向上清理因此变空的父对象
                    for (int i = parts.Length - 1; i >= 1; i--)
                    {
                        if (chain[i].Count != 0)
                        {
                            break;
                        }

                        chain[i - 1].Remove(parts[i - 1]);
                    }
                }
                else
                {
                    parent[leaf] = pair.Value;
                }
            }
        }

        private static void RestrictFile(string path)
        {
            try
            {
                PlatformInfo.RestrictToCurrentUser(path);
            }
            catch (Exception ex)
            {
                Log.Warn("failed to restrict settings file permissions: " + ex.Message);
            }
        }

        private static void ReplaceFileAtomically(string tempPath, string targetPath)
        {
            if (File.Exists(targetPath))
            {
                try
                {
                    File.Replace(tempPath, targetPath, null, true);
                    return;
                }
                catch (FileNotFoundException)
                {
                }
            }

            File.Move(tempPath, targetPath);
        }

        public void Dispose()
        {
            bool flushPending;
            Timer timer;
            lock (_gate)
            {
                _disposed = true;
                flushPending = _pendingWrites.Count > 0;
                timer = _saveTimer;
                _saveTimer = null;
            }

            if (timer != null)
            {
                timer.Dispose();
            }

            // 落盘仍在等待 debounce 的修改，避免 Dispose 后丢失
            if (flushPending)
            {
                SaveNow();
            }
        }

        private JNode FindLocked(string key)
        {
            EnsureLoadedLocked();
            JNode node = _root;
            foreach (string part in key.Split('.'))
            {
                if (node == null || node.Type != JNodeType.Object)
                {
                    return null;
                }

                node = node[part];
            }

            return node;
        }

        private void EnsureLoadedLocked()
        {
            if (_loaded)
            {
                return;
            }

            lock (FileWriteGate)
            {
                _loaded = true;
                _root = JNode.CreateObject();
                if (!File.Exists(_filePath))
                {
                    return;
                }

                try
                {
                    using (var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream))
                    {
                        JNode parsed = JNode.Parse(reader.ReadToEnd());
                        if (parsed.Type != JNodeType.Object)
                        {
                            throw new FormatException("root is not a JSON object");
                        }

                        _root = parsed;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn(L.Settings.CorruptReset + " (" + ex.Message + ")");
                    try
                    {
                        File.Copy(_filePath, _filePath + ".bak", true);
                    RestrictFile(_filePath + ".bak");
                    }
                    catch
                    {
                    }

                    _root = JNode.CreateObject();
                }
            }
        }

        private void ScheduleSaveLocked()
        {
            if (_disposed)
            {
                return;
            }

            if (_saveTimer == null)
            {
                _saveTimer = new Timer(SaveCallback, null, Timeout.Infinite, Timeout.Infinite);
            }

            _saveTimer.Change(SaveDelayMilliseconds, Timeout.Infinite);
        }

        private void SaveCallback(object state)
        {
            SaveNow();
        }

        private void RaiseChanged(string key)
        {
            var handler = Changed;
            if (handler != null)
            {
                handler(key);
            }
        }
    }
}
