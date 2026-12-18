using System;
using System.IO;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    using Settings = MoonLauncher.Core.Settings.Settings;

    public class AccountStoreTests : IDisposable
    {
        private readonly string _dir;

        public AccountStoreTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-accounts-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void RoundTripPreservesAllFields()
        {
            var account = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                Xuid = "253327479",
                AccessToken = "mc-token",
                RefreshToken = "ms-refresh",
                XstsToken = "xsts-token",
                XstsUhs = "uhs-1",
                ExpiresAtUtc = DateTime.UtcNow.AddHours(8),
            };

            AccountStore first = NewStore(new ReverseCipher());
            first.Add(account);

            AccountStore second = NewStore(new ReverseCipher());
            var loaded = Assert.IsType<MicrosoftAccount>(second.Get(account.Id));

            Assert.Equal(account.UserName, loaded.UserName);
            Assert.Equal(account.Uuid, loaded.Uuid);
            Assert.Equal(account.Xuid, loaded.Xuid);
            Assert.Equal(account.AccessToken, loaded.AccessToken);
            Assert.Equal(account.RefreshToken, loaded.RefreshToken);
            Assert.Equal(account.XstsToken, loaded.XstsToken);
            Assert.Equal(account.XstsUhs, loaded.XstsUhs);
            Assert.Equal(account.ExpiresAtUtc, loaded.ExpiresAtUtc);
        }

        [Fact]
        public void EncryptedSecretsAreNotPlaintextOnDisk()
        {
            var account = new MicrosoftAccount { UserName = "Notch", RefreshToken = "super-secret-refresh" };

            NewStore(new ReverseCipher()).Add(account);

            string json = File.ReadAllText(StorePath());
            Assert.DoesNotContain("super-secret-refresh", json);
            Assert.Contains("\"enc\":true", json);
        }

        [Fact]
        public void UnavailableCipherRejectsSaveWithoutPlaintextFallback()
        {
            var account = new MicrosoftAccount { UserName = "Notch", RefreshToken = "super-secret-refresh" };

            Assert.Throws<IOException>(() => NewStore(new FailingCipher()).Add(account));

            Assert.False(File.Exists(StorePath()));
        }

        [Fact]
        public void SaveFailureIsReportedAndDoesNotReplaceExistingFile()
        {
            var cipher = new SwitchableCipher();
            AccountStore store = NewStore(cipher);
            store.Add(new MicrosoftAccount { UserName = "Alice", RefreshToken = "tok-1" });
            string original = File.ReadAllText(StorePath());
            cipher.Fail = true;

            Assert.Throws<IOException>(() => store.Add(new MicrosoftAccount { UserName = "Bob", RefreshToken = "tok-2" }));

            Assert.Equal(original, File.ReadAllText(StorePath()));
        }

        [Fact]
        public void UndecryptableSecretLoadsAsNullButKeepsAccount()
        {
            var account = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                RefreshToken = "super-secret-refresh",
            };
            NewStore(new ReverseCipher()).Add(account);

            AccountStore reloaded = NewStore(new FailingCipher());
            var loaded = Assert.IsType<MicrosoftAccount>(reloaded.Get(account.Id));

            Assert.Equal("Notch", loaded.UserName);
            Assert.Equal("069a79f4-44e9-4726-a5be-fca90e38aaf5", loaded.Uuid);
            Assert.Null(loaded.RefreshToken);
            Assert.True(reloaded.HasInvalidCredentials(account.Id));
        }

        [Fact]
        public void InvalidCredentialsSurviveUnrelatedSaveAndReload()
        {
            var account = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                RefreshToken = "super-secret-refresh",
            };
            NewStore(new ReverseCipher()).Add(account);
            AccountStore failing = NewStore(new FailingCipher());
            Assert.True(failing.HasInvalidCredentials(account.Id));

            failing.Add(new OfflineAccount("Alice"));
            AccountStore reloaded = NewStore(new FailingCipher());

            Assert.True(reloaded.HasInvalidCredentials(account.Id));
            Assert.NotNull(reloaded.Get(account.Id));
            Assert.Contains("\"invalidCredentials\":true", File.ReadAllText(StorePath()));
        }

        [Fact]
        public void LegacyOfflineNamesArePreservedWhenLoading()
        {
            File.WriteAllText(StorePath(),
                "{\"version\":1,\"accounts\":["
                + "{\"id\":\"legacy-1\",\"kind\":\"offline\",\"userName\":\"玩家\"},"
                + "{\"id\":\"legacy-2\",\"kind\":\"offline\",\"userName\":\"ab\"},"
                + "{\"id\":\"legacy-3\",\"kind\":\"offline\",\"userName\":\"Steve-1\"}"
                + "]}");

            AccountStore store = NewStore(new ReverseCipher());

            Assert.Equal(3, store.List().Count);
            Assert.Equal("玩家", store.Get("legacy-1").UserName);
            Assert.Equal("ab", store.Get("legacy-2").UserName);
            Assert.Equal("Steve-1", store.Get("legacy-3").UserName);
        }

        [Fact]
        public void OfflineAndYggdrasilAccountsRoundTrip()
        {
            var offline = new OfflineAccount("Steve") { Skin = SkinService.Alex };
            var yggdrasil = new YggdrasilAccount
            {
                UserName = "SkinUser",
                Uuid = "01234567-89ab-cdef-0123-456789abcdef",
                BaseUrl = "https://littleskin.cn/api/yggdrasil",
                ServerName = "LittleSkin",
                AccessToken = "yg-access",
                ClientToken = "yg-client",
            };

            AccountStore store = NewStore(new ReverseCipher());
            store.Add(offline);
            store.Add(yggdrasil);

            AccountStore reloaded = NewStore(new ReverseCipher());
            var loadedOffline = Assert.IsType<OfflineAccount>(reloaded.Get(offline.Id));
            Assert.Equal("Steve", loadedOffline.UserName);
            Assert.Equal(SkinService.Alex, loadedOffline.Skin);

            var loadedYggdrasil = Assert.IsType<YggdrasilAccount>(reloaded.Get(yggdrasil.Id));
            Assert.Equal("SkinUser", loadedYggdrasil.UserName);
            Assert.Equal("https://littleskin.cn/api/yggdrasil", loadedYggdrasil.BaseUrl);
            Assert.Equal("LittleSkin", loadedYggdrasil.ServerName);
            Assert.Equal("yg-access", loadedYggdrasil.AccessToken);
            Assert.Equal("yg-client", loadedYggdrasil.ClientToken);
        }

        [Fact]
        public void LegacyOfflineRecordWithoutSkinUsesUuidDefault()
        {
            File.WriteAllText(StorePath(),
                "{\"version\":1,\"accounts\":[{\"id\":\"offline-1\",\"kind\":\"offline\",\"userName\":\"Steve\"}]}");

            var loaded = Assert.IsType<OfflineAccount>(NewStore(new ReverseCipher()).Get("offline-1"));

            Assert.Null(loaded.Skin);
            string expected = SkinService.IsAlexUuid(loaded.ToSession().Uuid) ? SkinService.Alex : SkinService.Steve;
            Assert.Equal(expected, SkinService.GetDefaultSkin(loaded));
        }

        [Fact]
        public void AddReplacesSameIdentityAndKeepsId()
        {
            var account = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                AccessToken = "mc-token-1",
            };

            AccountStore store = NewStore(new ReverseCipher());
            store.Add(account);

            var replacement = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                AccessToken = "mc-token-2",
            };
            store.Add(replacement);

            Assert.Single(store.List());
            Assert.Equal(account.Id, replacement.Id);

            AccountStore reloaded = NewStore(new ReverseCipher());
            Assert.Equal("mc-token-2", Assert.IsType<MicrosoftAccount>(reloaded.Get(account.Id)).AccessToken);
        }

        [Fact]
        public void SelectionPersistsThroughSettings()
        {
            var first = new OfflineAccount("Alice");
            var second = new OfflineAccount("Bob");

            Settings settings = new Settings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(settings, new ReverseCipher(), StorePath());
            store.Add(first);
            store.Add(second);
            store.Selected = second;
            settings.SaveNow();

            var reloaded = new AccountStore(settings, new ReverseCipher(), StorePath());
            Assert.Equal("Bob", reloaded.Selected.UserName);
        }

        [Fact]
        public void RemoveFallsBackToRemainingAccount()
        {
            var first = new OfflineAccount("Alice");
            var second = new OfflineAccount("Bob");

            AccountStore store = NewStore(new ReverseCipher());
            store.Add(first);
            store.Add(second);
            store.Selected = second;

            Assert.True(store.Remove(second.Id));

            Assert.Equal("Alice", store.Selected.UserName);
        }

        [Fact]
        public void CorruptFileStartsEmpty()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(StorePath(), "not-json-at-all");

            AccountStore store = NewStore(new ReverseCipher());

            Assert.Empty(store.List());
            Assert.NotNull(store.LastBackupPath);
            Assert.True(File.Exists(store.LastBackupPath));
            Assert.Equal(store.LastBackupPath, store.ConsumeRecoveryBackupPath());
            Assert.Null(store.ConsumeRecoveryBackupPath());
        }

        [Fact]
        public void SingleBrokenEntryPreservesValidAccountsAndCreatesBackup()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(StorePath(),
                "{\"version\":1,\"accounts\":["
                + "{\"id\":\"ok-1\",\"kind\":\"offline\",\"userName\":\"Steve\"},"
                + "{\"id\":\"bad-1\",\"kind\":\"offline\"},"
                + "{\"id\":\"ok-2\",\"kind\":\"offline\",\"userName\":\"Alex\"}"
                + "]}");

            AccountStore store = NewStore(new ReverseCipher());

            Assert.Equal(2, store.List().Count);
            Assert.NotNull(store.Get("ok-1"));
            Assert.NotNull(store.Get("ok-2"));
            Assert.NotNull(store.LastBackupPath);
            Assert.True(File.Exists(store.LastBackupPath));
        }

        [Fact]
        public void PlaintextMigrationPreservesUndecryptableCiphertext()
        {
            var account = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                RefreshToken = "secret-refresh",
            };
            NewStore(new ReverseCipher()).Add(account);
            var root = MoonLauncher.Core.Json.JNode.Parse(File.ReadAllText(StorePath()));
            string protectedSecret = root["accounts"].Get(0)["refreshToken"]["data"].AsString();
            var plaintext = MoonLauncher.Core.Json.JNode.CreateObject();
            plaintext["id"] = MoonLauncher.Core.Json.JNode.CreateString("plain-1");
            plaintext["kind"] = MoonLauncher.Core.Json.JNode.CreateString("microsoft");
            plaintext["userName"] = MoonLauncher.Core.Json.JNode.CreateString("Alex");
            plaintext["accessToken"] = MoonLauncher.Core.Json.JNode.CreateString("plain-access");
            root["accounts"].Add(plaintext);
            File.WriteAllText(StorePath(), root.Serialize());

            AccountStore failing = NewStore(new WriteOnlyCipher());
            Assert.True(failing.HasInvalidCredentials(account.Id));
            string rewritten = File.ReadAllText(StorePath());

            Assert.Contains(protectedSecret, rewritten);
            Assert.DoesNotContain("plain-access", rewritten);
            Assert.Equal("secret-refresh", Assert.IsType<MicrosoftAccount>(NewStore(new ReverseCipher()).Get(account.Id)).RefreshToken);
        }

        [Fact]
        public void LegacyPlaintextSecretsAreMigratedToEncryptedOnLoad()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(StorePath(),
                "{\"version\":1,\"accounts\":[{"
                + "\"id\":\"ms-1\",\"kind\":\"microsoft\",\"userName\":\"Notch\","
                + "\"uuid\":\"069a79f4-44e9-4726-a5be-fca90e38aaf5\","
                + "\"accessToken\":\"plain-mc-token\",\"refreshToken\":{\"enc\":false,\"data\":\"plain-ms-refresh\"}"
                + "}]}");

            AccountStore store = NewStore(new ReverseCipher());
            var loaded = Assert.IsType<MicrosoftAccount>(store.Get("ms-1"));
            Assert.Equal("plain-mc-token", loaded.AccessToken);
            Assert.Equal("plain-ms-refresh", loaded.RefreshToken);

            string rewritten = File.ReadAllText(StorePath());
            Assert.DoesNotContain("plain-mc-token", rewritten);
            Assert.DoesNotContain("plain-ms-refresh", rewritten);
            Assert.Contains("\"enc\":true", rewritten);
        }

        [Fact]
        public void ConcurrentSavesDoNotThrowOrLeaveTempFiles()
        {
            AccountStore store = NewStore(new ReverseCipher());
            store.Add(new OfflineAccount("Steve"));

            System.Threading.Tasks.Parallel.For(0, 20, i =>
            {
                store.Save();
            });

            string[] leftovers = Directory.GetFiles(_dir, "*.tmp");
            Assert.Empty(leftovers);
            Assert.Single(NewStore(new ReverseCipher()).List());
        }

        [Fact]
        public void UpdateIfExistsDoesNotAddRemovedAccount()
        {
            AccountStore store = NewStore(new ReverseCipher());
            var account = new OfflineAccount("Steve");
            store.Add(account);
            store.Remove(account.Id);

            Assert.False(store.UpdateIfExists(account));
            Assert.Empty(store.List());
        }

        private string StorePath()
        {
            return Path.Combine(_dir, "accounts.json");
        }

        private AccountStore NewStore(IAccountCipher cipher)
        {
            return new AccountStore(
                new Settings(Path.Combine(_dir, "settings.json")),
                cipher,
                StorePath());
        }

        private sealed class ReverseCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText)
            {
                if (plainText == null)
                {
                    protectedText = null;
                    return false;
                }

                char[] chars = plainText.ToCharArray();
                Array.Reverse(chars);
                protectedText = new string(chars);
                return true;
            }

            public bool TryUnprotect(string protectedText, out string plainText)
            {
                return TryProtect(protectedText, out plainText);
            }
        }

        private sealed class WriteOnlyCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText)
            {
                char[] chars = plainText.ToCharArray();
                Array.Reverse(chars);
                protectedText = new string(chars);
                return true;
            }

            public bool TryUnprotect(string protectedText, out string plainText)
            {
                plainText = null;
                return false;
            }
        }

        private sealed class FailingCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText)
            {
                protectedText = null;
                return false;
            }

            public bool TryUnprotect(string protectedText, out string plainText)
            {
                plainText = null;
                return false;
            }
        }

        private sealed class SwitchableCipher : IAccountCipher
        {
            private readonly ReverseCipher _inner = new ReverseCipher();
            public bool Fail { get; set; }

            public bool TryProtect(string plainText, out string protectedText)
            {
                if (Fail)
                {
                    protectedText = null;
                    return false;
                }

                return _inner.TryProtect(plainText, out protectedText);
            }

            public bool TryUnprotect(string protectedText, out string plainText)
            {
                return _inner.TryUnprotect(protectedText, out plainText);
            }
        }
    }
}
