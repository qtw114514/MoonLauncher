using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Accounts
{
    using Settings = MoonLauncher.Core.Settings.Settings;

    public sealed class AccountStore
    {
        public const string SelectedSettingKey = "accounts.selected";

        private readonly object _gate = new object();
        private readonly object _saveGate = new object();
        private readonly string _filePath;
        private readonly Settings _settings;
        private readonly IAccountCipher _cipher;
        private readonly HashSet<string> _invalidCredentials = new HashSet<string>(StringComparer.Ordinal);
        private List<IAccount> _accounts = new List<IAccount>();
        private bool _loaded;
        private string _lastBackupPath;
        private string _pendingRecoveryBackupPath;

        public event Action Changed;

        public AccountStore()
            : this(new Settings(), new PlatformAccountCipher(AppPaths.ConfigDir), Path.Combine(AppPaths.ConfigDir, "accounts.json"))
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

        public string LastBackupPath
        {
            get
            {
                EnsureLoaded();
                lock (_gate)
                {
                    return _lastBackupPath;
                }
            }
        }

        public string ConsumeRecoveryBackupPath()
        {
            EnsureLoaded();
            lock (_gate)
            {
                string path = _pendingRecoveryBackupPath;
                _pendingRecoveryBackupPath = null;
                return path;
            }
        }

        public bool HasInvalidCredentials(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }

            EnsureLoaded();
            lock (_gate)
            {
                return _invalidCredentials.Contains(id);
            }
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

                _invalidCredentials.Remove(account.Id);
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

                if (!string.IsNullOrEmpty(account.Id))
                {
                    _invalidCredentials.Remove(account.Id);
                }
            }

            Save();
            RaiseChanged();
        }

        public bool UpdateIfExists(IAccount account)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            EnsureLoaded();
            lock (_gate)
            {
                int index = IndexOfId(account.Id);
                if (index < 0)
                {
                    return false;
                }

                _accounts[index] = account;
                if (!string.IsNullOrEmpty(account.Id))
                {
                    _invalidCredentials.Remove(account.Id);
                }
            }

            Save();
            RaiseChanged();
            return true;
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
                _invalidCredentials.Remove(id);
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
            SaveCore();
        }

        private void SaveCore()
        {
            lock (_saveGate)
            {
                string tempPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    JNode previousAccounts = ReadStoredAccounts();
                    JNode root = JNode.CreateObject();
                    root["version"] = JNode.CreateNumber(1);
                    JNode array = JNode.CreateArray();
                    lock (_gate)
                    {
                        foreach (IAccount account in _accounts)
                        {
                            JNode written = WriteAccount(account);
                            PreserveUnreadableSecrets(account, written, previousAccounts);
                            array.Add(written);
                        }
                    }

                    root["accounts"] = array;
                    string directory = Path.GetDirectoryName(Path.GetFullPath(_filePath));
                    if (!string.IsNullOrEmpty(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    File.WriteAllText(tempPath, root.Serialize());
                    RestrictFile(tempPath);
                    ReplaceFileAtomically(tempPath, _filePath);
                    RestrictFile(_filePath);
                }
                catch (Exception ex)
                {
                    TryDelete(tempPath);
                    Log.Warn(L.Accounts.Store.SaveFailed + ": " + ex.Message);
                    throw new IOException(L.Accounts.Store.SaveFailed, ex);
                }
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

        private static void RestrictFile(string path)
        {
            try
            {
                PlatformInfo.RestrictToCurrentUser(path);
            }
            catch (Exception ex)
            {
                Log.Warn("failed to restrict account store permissions: " + ex.Message);
            }
        }

        private JNode ReadStoredAccounts()
        {
            try
            {
                if (!File.Exists(_filePath))
                {
                    return null;
                }

                JNode accounts = JNode.Parse(File.ReadAllText(_filePath))["accounts"];
                return accounts != null && accounts.Type == JNodeType.Array ? accounts : null;
            }
            catch
            {
                return null;
            }
        }

        private void PreserveUnreadableSecrets(IAccount account, JNode written, JNode previousAccounts)
        {
            if (previousAccounts == null || !_invalidCredentials.Contains(account.Id))
            {
                return;
            }

            for (int i = 0; i < previousAccounts.Count; i++)
            {
                JNode previous = previousAccounts.Get(i);
                if (previous == null || !string.Equals(AuthErrors.Str(previous["id"]), account.Id, StringComparison.Ordinal))
                {
                    continue;
                }

                string[] keys = { "accessToken", "refreshToken", "xstsToken", "xstsUhs", "clientToken" };
                for (int keyIndex = 0; keyIndex < keys.Length; keyIndex++)
                {
                    string key = keys[keyIndex];
                    JNode holder = previous[key];
                    JNode encrypted = holder == null ? null : holder["enc"];
                    if (written[key] == null && encrypted != null && encrypted.Type == JNodeType.Bool && encrypted.AsBool())
                    {
                        written[key] = JNode.Parse(holder.Serialize());
                    }
                }

                return;
            }
        }

        private void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            bool migratePlaintext = false;
            lock (_gate)
            {
                if (_loaded)
                {
                    return;
                }

                _loaded = true;
                migratePlaintext = LoadCore();
            }

            if (migratePlaintext)
            {
                try
                {
                    SaveCore();
                }
                catch (Exception ex)
                {
                    Log.Warn("plaintext account secret migration failed: " + ex.Message);
                }
            }
        }

        private bool LoadCore()
        {
            var loaded = new List<IAccount>();
            _invalidCredentials.Clear();
            bool hadBrokenEntries = false;
            bool hadPlaintextSecrets = false;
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
                            try
                            {
                                bool secretFailed = false;
                                bool plaintextFound = false;
                                IAccount account = ReadAccount(array.Get(i), ref secretFailed, ref plaintextFound);
                                if (account != null && !string.IsNullOrEmpty(account.UserName))
                                {
                                    loaded.Add(account);
                                    if (secretFailed && !string.IsNullOrEmpty(account.Id))
                                    {
                                        _invalidCredentials.Add(account.Id);
                                    }

                                    if (plaintextFound)
                                    {
                                        hadPlaintextSecrets = true;
                                    }
                                }
                                else
                                {
                                    hadBrokenEntries = true;
                                }
                            }
                            catch (Exception ex)
                            {
                                hadBrokenEntries = true;
                                Log.Warn("skipping broken account entry at index " + i + ": " + ex.Message);
                            }
                        }
                    }
                    else
                    {
                        hadBrokenEntries = true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn(L.Accounts.Store.LoadFailed + ": " + ex.Message);
                BackupBrokenFile();
                loaded.Clear();
                _invalidCredentials.Clear();
                hadPlaintextSecrets = false;
                hadBrokenEntries = false;
            }

            if (hadBrokenEntries)
            {
                BackupBrokenFile();
            }

            _accounts = loaded;
            Log.Info("loaded " + loaded.Count + " accounts");
            return hadPlaintextSecrets && loaded.Count > 0;
        }

        private void BackupBrokenFile()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    string backupPath = _filePath + ".bak";
                    File.Copy(_filePath, backupPath, true);
                    RestrictFile(backupPath);
                    _lastBackupPath = backupPath;
                    _pendingRecoveryBackupPath = backupPath;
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
            if (_invalidCredentials.Contains(account.Id))
            {
                node["invalidCredentials"] = JNode.CreateBool(true);
            }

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
            if (offline != null)
            {
                if (!string.IsNullOrEmpty(offline.Skin))
                {
                    node["skin"] = JNode.CreateString(offline.Skin);
                }

                if (!string.IsNullOrEmpty(offline.CustomSkinPath))
                {
                    node["customSkinPath"] = JNode.CreateString(offline.CustomSkinPath);
                    node["customSlim"] = JNode.CreateBool(offline.CustomSlim);
                    if (!string.IsNullOrEmpty(offline.CustomCapePath))
                    {
                        node["customCapePath"] = JNode.CreateString(offline.CustomCapePath);
                    }
                }
            }

            return node;
        }

        private IAccount ReadAccount(JNode node, ref bool secretFailed, ref bool plaintextFound)
        {
            if (node == null || node.Type != JNodeType.Object)
            {
                return null;
            }

            string kind = AuthErrors.Str(node["kind"]);
            string id = AuthErrors.Str(node["id"]);
            string userName = AuthErrors.Str(node["userName"]);
            JNode invalidCredentials = node["invalidCredentials"];
            secretFailed |= invalidCredentials != null
                && invalidCredentials.Type == JNodeType.Bool
                && invalidCredentials.AsBool();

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
                        AccessToken = ReadSecret(node, "accessToken", ref secretFailed, ref plaintextFound),
                        RefreshToken = ReadSecret(node, "refreshToken", ref secretFailed, ref plaintextFound),
                        XstsToken = ReadSecret(node, "xstsToken", ref secretFailed, ref plaintextFound),
                        XstsUhs = ReadSecret(node, "xstsUhs", ref secretFailed, ref plaintextFound),
                    };
                case "yggdrasil":
                    return new YggdrasilAccount
                    {
                        Id = id,
                        UserName = userName,
                        Uuid = AuthErrors.Str(node["uuid"]),
                        BaseUrl = AuthErrors.Str(node["baseUrl"]),
                        ServerName = AuthErrors.Str(node["serverName"]),
                        AccessToken = ReadSecret(node, "accessToken", ref secretFailed, ref plaintextFound),
                        ClientToken = ReadSecret(node, "clientToken", ref secretFailed, ref plaintextFound),
                    };
                case "offline":
                    var offline = new OfflineAccount(userName, false);
                    offline.Id = id;
                    offline.Skin = AuthErrors.Str(node["skin"]);
                    offline.CustomSkinPath = AuthErrors.Str(node["customSkinPath"]);
                    offline.CustomSlim = JsonFields.Bool(node, "customSlim", false);
                    offline.CustomCapePath = AuthErrors.Str(node["customCapePath"]);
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

        private string ReadSecret(JNode node, string key, ref bool secretFailed, ref bool plaintextFound)
        {
            JNode holder = node[key];
            if (holder == null)
            {
                return null;
            }

            if (holder.Type == JNodeType.String)
            {
                plaintextFound = true;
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
                plaintextFound = true;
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

            secretFailed = true;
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
