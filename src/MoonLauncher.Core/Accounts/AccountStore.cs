using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Accounts
{
    using Settings = MoonLauncher.Core.Settings.Settings;

    // 账户列表持久化到 ConfigDir/accounts.json；令牌字段只能加密落盘
    public sealed class AccountStore
    {
        public const string SelectedSettingKey = "accounts.selected";

        private readonly object _gate = new object();
        private readonly string _filePath;
        private readonly Settings _settings;
        private readonly IAccountCipher _cipher;
        private List<IAccount> _accounts = new List<IAccount>();
        private bool _loaded;

        public event Action Changed;

        public AccountStore()
            : this(new Settings(), new DpapiAccountCipher(), Path.Combine(AppPaths.ConfigDir, "accounts.json"))
        {
        }

        public AccountStore(Settings settings, IAccountCipher cipher, string filePath)
        {
            if (cipher == null)
            {
                throw new ArgumentNullException("cipher");
            }

            if (string.IsNullOrEmpty(filePath))
            {
                throw new ArgumentNullException("filePath");
            }

            _settings = settings;
            _cipher = cipher;
            _filePath = filePath;
        }

        public string FilePath
        {
            get { return _filePath; }
        }

        public IList<IAccount> List()
        {
            EnsureLoaded();
            lock (_gate)
            {
                return new List<IAccount>(_accounts);
            }
        }

        public IAccount Get(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            EnsureLoaded();
            lock (_gate)
            {
                for (int i = 0; i < _accounts.Count; i++)
                {
                    if (string.Equals(_accounts[i].Id, id, StringComparison.Ordinal))
                    {
                        return _accounts[i];
                    }
                }
            }

            return null;
        }

        // 当前选中账户（存 Settings 的 accounts.selected）；未设置或找不到时退回第一个
        public IAccount Selected
        {
            get
            {
                EnsureLoaded();
                string id = _settings == null ? null : _settings.GetString(SelectedSettingKey, string.Empty);
                lock (_gate)
                {
                    if (_accounts.Count == 0)
                    {
                        return null;
                    }

                    if (!string.IsNullOrEmpty(id))
                    {
                        for (int i = 0; i < _accounts.Count; i++)
                        {
                            if (string.Equals(_accounts[i].Id, id, StringComparison.Ordinal))
                            {
                                return _accounts[i];
                            }
                        }
                    }

                    return _accounts[0];
                }
            }

            set
            {
                if (_settings != null)
                {
                    _settings.Set(SelectedSettingKey, value == null ? string.Empty : value.Id);
                }

                RaiseChanged();
            }
        }

        // 同 Id 或同类型同 UUID（外置登录再加服务器地址）视为同一账户，新对象替换旧对象并沿用旧 Id
        public void Add(IAccount account)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            EnsureLoaded();
            if (string.IsNullOrEmpty(account.Id))
            {
                account.Id = Guid.NewGuid().ToString("N");
            }

            lock (_gate)
            {
                int index = IndexOfId(account.Id);
                if (index < 0)
                {
                    index = IndexOfKey(DedupeKey(account));
                }

                if (index >= 0)
                {
                    account.Id = _accounts[index].Id;
                    _accounts[index] = account;
                }
                else
                {
                    _accounts.Add(account);
                }
            }

            Save();
            RaiseChanged();
        }

        public void Update(IAccount account)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            EnsureLoaded();
            lock (_gate)
            {
                int index = IndexOfId(account.Id);
                if (index >= 0)
                {
                    _accounts[index] = account;
                }
                else
                {
                    _accounts.Add(account);
                }
            }

            Save();
            RaiseChanged();
        }

        public bool Remove(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }

            EnsureLoaded();
            bool removed;
            lock (_gate)
            {
                removed = _accounts.RemoveAll(a => string.Equals(a.Id, id, StringComparison.Ordinal)) > 0;
            }

            if (!removed)
            {
                return false;
            }

            if (_settings != null && string.Equals(_settings.GetString(SelectedSettingKey, string.Empty), id, StringComparison.Ordinal))
            {
                _settings.Set(SelectedSettingKey, string.Empty);
            }

            Save();
            RaiseChanged();
            return true;
        }

        public void Save()
        {
            EnsureLoaded();
            string tempPath = _filePath + ".tmp";
            try
            {
                JNode root = JNode.CreateObject();
                root["version"] = JNode.CreateNumber(1);
                JNode array = JNode.CreateArray();
                lock (_gate)
                {
                    foreach (IAccount account in _accounts)
                    {
                        array.Add(WriteAccount(account));
                    }
                }

                root["accounts"] = array;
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
            }
            catch (Exception ex)
            {
                TryDelete(tempPath);
                Log.Warn(L.Accounts.Store.SaveFailed + ": " + ex.Message);
                throw new IOException(L.Accounts.Store.SaveFailed, ex);
            }
        }

        private void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            lock (_gate)
            {
                if (_loaded)
                {
                    return;
                }

                _loaded = true;
                LoadCore();
            }
        }

        private void LoadCore()
        {
            var loaded = new List<IAccount>();
            try
            {
                if (File.Exists(_filePath))
                {
                    JNode root = JNode.Parse(File.ReadAllText(_filePath));
                    JNode array = root["accounts"];
                    if (array != null && array.Type == JNodeType.Array)
                    {
                        for (int i = 0; i < array.Count; i++)
                        {
                            IAccount account = ReadAccount(array.Get(i));
                            if (account != null && !string.IsNullOrEmpty(account.UserName))
                            {
                                loaded.Add(account);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn(L.Accounts.Store.LoadFailed + ": " + ex.Message);
                BackupBrokenFile();
                loaded.Clear();
            }

            _accounts = loaded;
            Log.Info("loaded " + loaded.Count + " accounts");
        }

        private void BackupBrokenFile()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    File.Copy(_filePath, _filePath + ".bak", true);
                }
            }
            catch (Exception ex)
            {
                Log.Warn("account file backup failed: " + ex.Message);
            }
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
            catch
            {
            }
        }

        private int IndexOfId(string id)
        {
            for (int i = 0; i < _accounts.Count; i++)
            {
                if (string.Equals(_accounts[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        private int IndexOfKey(string key)
        {
            for (int i = 0; i < _accounts.Count; i++)
            {
                if (DedupeKey(_accounts[i]) == key)
                {
                    return i;
                }
            }

            return -1;
        }

        private static string DedupeKey(IAccount account)
        {
            var yggdrasil = account as YggdrasilAccount;
            if (yggdrasil != null)
            {
                return "yggdrasil|" + AccountUuid.Flat(yggdrasil.Uuid) + "|" + (yggdrasil.BaseUrl ?? string.Empty).TrimEnd('/').ToLowerInvariant();
            }

            var microsoft = account as MicrosoftAccount;
            if (microsoft != null)
            {
                return "microsoft|" + AccountUuid.Flat(microsoft.Uuid);
            }

            return "offline|" + (account.UserName ?? string.Empty).ToLowerInvariant();
        }

        private JNode WriteAccount(IAccount account)
        {
            JNode node = JNode.CreateObject();
            node["id"] = JNode.CreateString(account.Id);
            node["kind"] = JNode.CreateString(account.Kind.ToString().ToLowerInvariant());
            node["userName"] = JNode.CreateString(account.UserName);

            var microsoft = account as MicrosoftAccount;
            if (microsoft != null)
            {
                node["uuid"] = JNode.CreateString(microsoft.Uuid);
                node["xuid"] = JNode.CreateString(microsoft.Xuid);
                node["expiresAtUtc"] = JNode.CreateString(FormatTime(microsoft.ExpiresAtUtc));
                WriteSecret(node, "accessToken", microsoft.AccessToken);
                WriteSecret(node, "refreshToken", microsoft.RefreshToken);
                WriteSecret(node, "xstsToken", microsoft.XstsToken);
                WriteSecret(node, "xstsUhs", microsoft.XstsUhs);
                return node;
            }

            var yggdrasil = account as YggdrasilAccount;
            if (yggdrasil != null)
            {
                node["uuid"] = JNode.CreateString(yggdrasil.Uuid);
                node["baseUrl"] = JNode.CreateString(yggdrasil.BaseUrl);
                node["serverName"] = JNode.CreateString(yggdrasil.ServerName);
                WriteSecret(node, "accessToken", yggdrasil.AccessToken);
                WriteSecret(node, "clientToken", yggdrasil.ClientToken);
                return node;
            }

            var offline = account as OfflineAccount;
            if (offline != null && !string.IsNullOrEmpty(offline.Skin))
            {
                node["skin"] = JNode.CreateString(offline.Skin);
            }

            return node;
        }

        private IAccount ReadAccount(JNode node)
        {
            if (node == null || node.Type != JNodeType.Object)
            {
                return null;
            }

            string kind = AuthErrors.Str(node["kind"]);
            string id = AuthErrors.Str(node["id"]);
            string userName = AuthErrors.Str(node["userName"]);

            switch (kind)
            {
                case "microsoft":
                    return new MicrosoftAccount
                    {
                        Id = id,
                        UserName = userName,
                        Uuid = AuthErrors.Str(node["uuid"]),
                        Xuid = AuthErrors.Str(node["xuid"]),
                        ExpiresAtUtc = ParseTime(AuthErrors.Str(node["expiresAtUtc"])),
                        AccessToken = ReadSecret(node, "accessToken"),
                        RefreshToken = ReadSecret(node, "refreshToken"),
                        XstsToken = ReadSecret(node, "xstsToken"),
                        XstsUhs = ReadSecret(node, "xstsUhs"),
                    };
                case "yggdrasil":
                    return new YggdrasilAccount
                    {
                        Id = id,
                        UserName = userName,
                        Uuid = AuthErrors.Str(node["uuid"]),
                        BaseUrl = AuthErrors.Str(node["baseUrl"]),
                        ServerName = AuthErrors.Str(node["serverName"]),
                        AccessToken = ReadSecret(node, "accessToken"),
                        ClientToken = ReadSecret(node, "clientToken"),
                    };
                case "offline":
                    var offline = new OfflineAccount(userName);
                    offline.Id = id;
                    offline.Skin = AuthErrors.Str(node["skin"]);
                    return offline;
                default:
                    return null;
            }
        }

        private void WriteSecret(JNode node, string key, string value)
        {
            if (value == null)
            {
                return;
            }

            string protectedText;
            if (!_cipher.TryProtect(value, out protectedText))
            {
                throw new CryptographicException("account cipher rejected secret " + key);
            }

            var holder = JNode.CreateObject();
            holder["enc"] = JNode.CreateBool(true);
            holder["data"] = JNode.CreateString(protectedText);
            node[key] = holder;
        }

        private string ReadSecret(JNode node, string key)
        {
            JNode holder = node[key];
            if (holder == null)
            {
                return null;
            }

            if (holder.Type == JNodeType.String)
            {
                return holder.AsString();
            }

            JNode data = holder["data"];
            string text = AuthErrors.Str(data);
            if (text == null)
            {
                return null;
            }

            JNode enc = holder["enc"];
            if (enc == null || enc.Type != JNodeType.Bool || !enc.AsBool())
            {
                return text;
            }

            string plain;
            if (_cipher.TryUnprotect(text, out plain))
            {
                return plain;
            }

            if (!(_cipher is DpapiAccountCipher) && new DpapiAccountCipher().TryUnprotect(text, out plain))
            {
                return plain;
            }

            Log.Warn("account secret undecryptable, login info lost for: " + key);
            return null;
        }

        private static string FormatTime(DateTime value)
        {
            if (value == default(DateTime))
            {
                return null;
            }

            if (value.Kind == DateTimeKind.Local)
            {
                value = value.ToUniversalTime();
            }
            else if (value.Kind == DateTimeKind.Unspecified)
            {
                value = DateTime.SpecifyKind(value, DateTimeKind.Utc);
            }

            return value.ToString("o", CultureInfo.InvariantCulture);
        }

        private static DateTime ParseTime(string text)
        {
            DateTime value;
            if (string.IsNullOrEmpty(text) ||
                !DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value))
            {
                return default(DateTime);
            }

            if (value.Kind == DateTimeKind.Local)
            {
                return value.ToUniversalTime();
            }

            return DateTime.SpecifyKind(value, DateTimeKind.Utc);
        }

        private void RaiseChanged()
        {
            var handler = Changed;
            if (handler != null)
            {
                handler();
            }
        }
    }
}
