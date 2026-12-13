using System;
using System.IO;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Settings
{
    // 版本级配置快照；null / 空字符串表示跟随全局设置
    public sealed class InstanceSettings
    {
        public string Isolation { get; set; }

        public string JavaPath { get; set; }

        public bool? MemoryAuto { get; set; }

        public int? MemoryMb { get; set; }

        public string WindowMode { get; set; }

        public int? WindowWidth { get; set; }

        public int? WindowHeight { get; set; }

        public string WindowTitle { get; set; }

        public string JvmArgs { get; set; }

        public string GameArgs { get; set; }

        public string QuickPlayMode { get; set; }

        public string QuickPlayTarget { get; set; }

        public string Gc { get; set; }

        public bool? FullscreenOverride
        {
            get
            {
                if (string.Equals(WindowMode, "fullscreen", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (string.Equals(WindowMode, "windowed", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return null;
            }
        }
    }

    // 每版本配置固定存 versions/<id>/moonlauncher.json；只读不触发写盘，编辑后防抖保存
    public sealed class InstanceSettingsStore : IDisposable
    {
        public const string FileName = "moonlauncher.json";

        private readonly Settings _settings;
        private bool _dirty;

        public InstanceSettingsStore(GameRepo repo, string versionId)
            : this(GetFilePath(repo, versionId))
        {
        }

        public InstanceSettingsStore(string filePath)
        {
            _settings = new Settings(filePath);
        }

        public string FilePath
        {
            get { return _settings.FilePath; }
        }

        public string Isolation
        {
            get { return GetText("isolation"); }
            set { SetText("isolation", value); }
        }

        public string JavaPath
        {
            get { return GetText("javaPath"); }
            set { SetText("javaPath", value); }
        }

        public bool? MemoryAuto
        {
            get { return GetNullableBool("memoryAuto"); }
            set { SetNullableBool("memoryAuto", value); }
        }

        public int? MemoryMb
        {
            get { return GetPositiveInt("memoryMb"); }
            set { SetPositiveInt("memoryMb", value); }
        }

        public string WindowMode
        {
            get { return GetText("windowMode"); }
            set { SetText("windowMode", value); }
        }

        public int? WindowWidth
        {
            get { return GetPositiveInt("windowWidth"); }
            set { SetPositiveInt("windowWidth", value); }
        }

        public int? WindowHeight
        {
            get { return GetPositiveInt("windowHeight"); }
            set { SetPositiveInt("windowHeight", value); }
        }

        public string WindowTitle
        {
            get { return GetText("windowTitle"); }
            set { SetText("windowTitle", value); }
        }

        public string JvmArgs
        {
            get { return GetText("jvmArgs"); }
            set { SetText("jvmArgs", value); }
        }

        public string GameArgs
        {
            get { return GetText("gameArgs"); }
            set { SetText("gameArgs", value); }
        }

        // Quick Play 模式（singleplayer / multiplayer）与目标；启动时由 QuickPlayService 做版本门控与校验
        public string QuickPlayMode
        {
            get { return GetText("quickPlayMode"); }
            set { SetText("quickPlayMode", value); }
        }

        public string QuickPlayTarget
        {
            get { return GetText("quickPlayTarget"); }
            set { SetText("quickPlayTarget", value); }
        }

        public string Gc
        {
            get { return GetText("gc"); }
            set { SetText("gc", value); }
        }

        public InstanceSettings Read()
        {
            return new InstanceSettings
            {
                Isolation = Isolation,
                JavaPath = JavaPath,
                MemoryAuto = MemoryAuto,
                MemoryMb = MemoryMb,
                WindowMode = WindowMode,
                WindowWidth = WindowWidth,
                WindowHeight = WindowHeight,
                WindowTitle = WindowTitle,
                JvmArgs = JvmArgs,
                GameArgs = GameArgs,
                QuickPlayMode = QuickPlayMode,
                QuickPlayTarget = QuickPlayTarget,
                Gc = Gc,
            };
        }

        public void SaveNow()
        {
            // 未覆盖任何字段且文件尚不存在时不落盘，避免仅查看设置就生成空 moonlauncher.json
            if (!_dirty && !File.Exists(FilePath))
            {
                return;
            }

            InstanceSettings snapshot = Read();
            if (!File.Exists(FilePath) && IsEmpty(snapshot))
            {
                _dirty = false;
                return;
            }

            _settings.SaveNow();
            _dirty = false;
        }

        public void Dispose()
        {
            if (_dirty)
            {
                SaveNow();
            }

            _settings.Dispose();
        }

        public static string GetFilePath(GameRepo repo, string versionId)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (string.IsNullOrWhiteSpace(versionId)
                || versionId == "."
                || versionId == ".."
                || Path.GetFileName(versionId) != versionId
                || versionId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new ArgumentException("Invalid version id", "versionId");
            }

            return Path.Combine(repo.VersionDir(versionId), FileName);
        }

        private string GetText(string key)
        {
            string value = _settings.GetString(key, null);
            return string.IsNullOrEmpty(value) ? null : value;
        }

        private void SetText(string key, string value)
        {
            string normalized = string.IsNullOrEmpty(value) ? null : value;
            if (string.Equals(GetText(key), normalized, StringComparison.Ordinal))
            {
                return;
            }

            _dirty = true;
            if (normalized == null)
            {
                _settings.Remove(key);
            }
            else
            {
                _settings.Set(key, normalized);
            }
        }

        private int? GetPositiveInt(string key)
        {
            int value = _settings.GetInt(key, 0);
            return value > 0 ? (int?)value : null;
        }

        private void SetPositiveInt(string key, int? value)
        {
            int? normalized = value.HasValue && value.Value > 0 ? value : null;
            if (GetPositiveInt(key) == normalized)
            {
                return;
            }

            _dirty = true;
            if (!normalized.HasValue)
            {
                _settings.Remove(key);
            }
            else
            {
                _settings.Set(key, normalized.Value);
            }
        }

        private bool? GetNullableBool(string key)
        {
            JNode node = _settings.GetNode(key);
            return node != null && node.Type == JNodeType.Bool ? (bool?)node.AsBool() : null;
        }

        private void SetNullableBool(string key, bool? value)
        {
            if (GetNullableBool(key) == value)
            {
                return;
            }

            _dirty = true;
            if (!value.HasValue)
            {
                _settings.Remove(key);
            }
            else
            {
                _settings.Set(key, value.Value);
            }
        }

        private static bool IsEmpty(InstanceSettings snapshot)
        {
            return snapshot.Isolation == null
                && snapshot.JavaPath == null
                && !snapshot.MemoryAuto.HasValue
                && !snapshot.MemoryMb.HasValue
                && snapshot.WindowMode == null
                && !snapshot.WindowWidth.HasValue
                && !snapshot.WindowHeight.HasValue
                && snapshot.WindowTitle == null
                && snapshot.JvmArgs == null
                && snapshot.GameArgs == null
                && snapshot.QuickPlayMode == null
                && snapshot.QuickPlayTarget == null
                && snapshot.Gc == null;
        }
    }
}
