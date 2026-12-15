using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Tests.Accounts;
using MoonLauncher.ViewModels.Accounts;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class AccountsViewModelTests : IDisposable
    {
        private const string ProfileId = "069a79f444e94726a5befca90e38aaf5";

        private readonly string _dir;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly AccountStore _store;
        private readonly AccountService _accountService;

        public AccountsViewModelTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-accounts-vm-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            _store = new AccountStore(_settings, new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            _accountService = new AccountService(_store);
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public async Task AddOfflinePutsAccountIntoStore()
        {
            var dialogs = new FakeDialogService();
            AccountsViewModel viewModel = CreateViewModel(dialogs, new FakeAccountHttp());
            viewModel.OfflineName = "Steve";

            await viewModel.AddOfflineAsync();

            var account = Assert.Single(_store.List());
            var offline = Assert.IsType<OfflineAccount>(account);
            Assert.Equal("Steve", offline.UserName);
            Assert.Equal(string.Empty, viewModel.OfflineName);
            Assert.Equal(string.Format(L.AccountsUi.Added, "Steve"), viewModel.StatusText);
            Assert.Empty(dialogs.Messages);
        }

        [Fact]
        public async Task AddOfflineInvalidNameShowsEntry()
        {
            var dialogs = new FakeDialogService();
            AccountsViewModel viewModel = CreateViewModel(dialogs, new FakeAccountHttp());
            viewModel.OfflineName = "bad name";

            await viewModel.AddOfflineAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Equal(L.Accounts.Offline.InvalidName, shown.Item2);
            Assert.Empty(_store.List());
        }

        [Fact]
        public async Task MicrosoftDeviceCodeFlowAddsAccount()
        {
            var http = HttpWithChain();
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), http);

            await viewModel.AddMicrosoftAsync();

            var account = Assert.IsType<MicrosoftAccount>(Assert.Single(_store.List()));
            Assert.Equal("Notch", account.UserName);
            Assert.False(viewModel.IsWaitingDeviceCode);
            Assert.Null(viewModel.ActiveDeviceCode);
        }

        [Fact]
        public async Task ReloginMicrosoftUsesMicrosoftFlow()
        {
            _store.Add(new MicrosoftAccount
            {
                UserName = "OldUser",
                Uuid = AccountUuid.Dashed(ProfileId),
            });
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), HttpWithChain());
            var row = Assert.Single(viewModel.Accounts);

            await viewModel.ReloginAccountAsync(row);

            var account = Assert.IsType<MicrosoftAccount>(Assert.Single(_store.List()));
            Assert.Equal("Notch", account.UserName);
            Assert.False(viewModel.IsAddDialogOpen);
        }

        [Fact]
        public async Task ReloginYggdrasilPrefillsServerAndClearsReloginState()
        {
            const string baseUrl = "https://littleskin.cn/api/yggdrasil";
            _store.Add(new YggdrasilAccount
            {
                UserName = "OldUser",
                Uuid = AccountUuid.Dashed(ProfileId),
                BaseUrl = baseUrl,
            });
            await Assert.ThrowsAsync<AccountAuthException>(() =>
                _accountService.OpenSessionAsync(_store.List()[0], null, CancellationToken.None));
            var http = new FakeAccountHttp();
            http.Enqueue(baseUrl, "{\"meta\":{\"serverName\":\"LittleSkin\"}}");
            http.Enqueue(baseUrl + "/authserver/authenticate",
                "{\"accessToken\":\"tok\",\"clientToken\":\"ct\","
                + "\"selectedProfile\":{\"id\":\"" + ProfileId + "\",\"name\":\"SkinUser\"}}");
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), http);
            var row = Assert.Single(viewModel.Accounts);
            Assert.True(row.NeedsRelogin);

            await viewModel.ReloginAccountAsync(row);

            Assert.True(viewModel.IsAddDialogOpen);
            Assert.True(viewModel.IsYggdrasilKind);
            Assert.Equal(baseUrl, viewModel.YggdrasilBaseUrl);
            viewModel.YggdrasilUserName = "me@example.com";
            viewModel.YggdrasilPassword = "secret";
            await viewModel.AddYggdrasilAsync();

            Assert.False(viewModel.IsAddDialogOpen);
            Assert.Equal(string.Empty, viewModel.YggdrasilPassword);
            Assert.False(Assert.Single(viewModel.Accounts).NeedsRelogin);
            Assert.Equal("SkinUser", Assert.Single(_store.List()).UserName);
        }

        [Fact]
        public async Task MicrosoftLoginRaisesPropertyChangedOnUiThread()
        {
            var dispatcher = new AffinityDispatcher();
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), HttpWithChain(), dispatcher);
            bool offThreadEvent = false;
            viewModel.PropertyChanged += (sender, args) =>
            {
                if (!dispatcher.IsUiThread)
                {
                    offThreadEvent = true;
                }
            };

            await viewModel.AddMicrosoftAsync();
            dispatcher.Drain();

            Assert.False(offThreadEvent);
        }

        [Fact]
        public async Task YggdrasilLoginRaisesPropertyChangedOnUiThread()
        {
            const string baseUrl = "https://littleskin.cn/api/yggdrasil";
            var http = new FakeAccountHttp();
            http.Enqueue(baseUrl, "{\"meta\":{\"serverName\":\"LittleSkin\"}}");
            http.Enqueue(baseUrl + "/authserver/authenticate",
                "{\"accessToken\":\"tok\",\"clientToken\":\"ct\","
                + "\"selectedProfile\":{\"id\":\"" + ProfileId + "\",\"name\":\"SkinUser\"}}");
            var dispatcher = new AffinityDispatcher();
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), http, dispatcher);
            viewModel.YggdrasilUserName = "me@example.com";
            viewModel.YggdrasilPassword = "secret";
            bool offThreadEvent = false;
            viewModel.PropertyChanged += (sender, args) =>
            {
                if (!dispatcher.IsUiThread)
                {
                    offThreadEvent = true;
                }
            };

            await viewModel.AddYggdrasilAsync();
            dispatcher.Drain();

            Assert.False(offThreadEvent);
        }

        [Fact]
        public async Task MicrosoftDeclinedShowsLocalizedEntry()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.DeviceCodeUrl, "{\"device_code\":\"dc-1\",\"user_code\":\"ABCD-EFGH\","
                + "\"verification_uri\":\"https://www.microsoft.com/link\",\"interval\":0,\"expires_in\":900}");
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"authorization_declined\"}"));
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), http);

            await viewModel.AddMicrosoftAsync();

            Assert.Equal(L.Accounts.Microsoft.Declined, viewModel.StatusText);
            Assert.False(viewModel.IsWaitingDeviceCode);
            Assert.Empty(_store.List());
        }

        [Fact]
        public async Task MicrosoftCancelClosesDeviceCodePanel()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.DeviceCodeUrl, "{\"device_code\":\"dc-1\",\"user_code\":\"ABCD-EFGH\","
                + "\"verification_uri\":\"https://www.microsoft.com/link\",\"interval\":30,\"expires_in\":900}");
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"authorization_pending\"}"));
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), http);

            Task running = viewModel.AddMicrosoftAsync();
            viewModel.CancelMicrosoftCommand.Execute(null);
            await running;

            Assert.False(viewModel.IsWaitingDeviceCode);
            Assert.Null(viewModel.ActiveDeviceCode);
            Assert.Empty(_store.List());
        }

        [Fact]
        public async Task YggdrasilLoginAddsAccountAndClearsPassword()
        {
            var http = new FakeAccountHttp();
            const string baseUrl = "https://littleskin.cn/api/yggdrasil";
            http.Enqueue(baseUrl, "{\"meta\":{\"serverName\":\"LittleSkin\"}}");
            http.Enqueue(baseUrl + "/authserver/authenticate",
                "{\"accessToken\":\"tok\",\"clientToken\":\"ct\","
                + "\"selectedProfile\":{\"id\":\"" + ProfileId + "\",\"name\":\"SkinUser\"}}");
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), http);
            viewModel.YggdrasilBaseUrl = baseUrl;
            viewModel.YggdrasilUserName = "me@example.com";
            viewModel.YggdrasilPassword = "secret";

            await viewModel.AddYggdrasilAsync();

            var account = Assert.IsType<YggdrasilAccount>(Assert.Single(_store.List()));
            Assert.Equal("SkinUser", account.UserName);
            Assert.Equal("LittleSkin", account.ServerName);
            Assert.Equal(string.Empty, viewModel.YggdrasilPassword);
            Assert.Empty(http.PostedForms);
        }

        [Fact]
        public async Task YggdrasilEmptyInputShowsEntry()
        {
            var dialogs = new FakeDialogService();
            AccountsViewModel viewModel = CreateViewModel(dialogs, new FakeAccountHttp());
            viewModel.YggdrasilBaseUrl = "https://littleskin.cn/api/yggdrasil";
            viewModel.YggdrasilUserName = "me@example.com";

            await viewModel.AddYggdrasilAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Equal(L.Accounts.Yggdrasil.EmptyInput, shown.Item2);
            Assert.Empty(_store.List());
        }

        [Fact]
        public void ManagerDialogListsAccountsAndMarksCurrent()
        {
            _store.Add(new OfflineAccount("Steve"));
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeAccountHttp());

            viewModel.OpenManagerCommand.Execute(null);

            Assert.True(viewModel.IsManagerDialogOpen);
            Assert.Single(viewModel.Accounts);
            Assert.True(viewModel.Accounts[0].IsCurrent);

            viewModel.CloseManagerCommand.Execute(null);

            Assert.False(viewModel.IsManagerDialogOpen);
        }

        [Fact]
        public async Task AddDialogOfflineFlowClosesAndNotifies()
        {
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeAccountHttp());
            string toast = null;
            viewModel.ToastRequested = message => toast = message;
            viewModel.OpenAddDialogCommand.Execute(null);
            viewModel.OfflineName = "Steve";

            await viewModel.ConfirmAddAsync();

            Assert.False(viewModel.IsAddDialogOpen);
            Assert.Single(_store.List());
            Assert.Equal(string.Format(L.AccountsUi.Added, "Steve"), toast);
        }

        [Fact]
        public async Task AddDialogInvalidNameShowsInlineError()
        {
            var dialogs = new FakeDialogService();
            AccountsViewModel viewModel = CreateViewModel(dialogs, new FakeAccountHttp());
            viewModel.OpenAddDialogCommand.Execute(null);
            viewModel.OfflineName = "bad name";

            await viewModel.AddOfflineAsync();

            Assert.True(viewModel.IsAddDialogOpen);
            Assert.True(viewModel.HasAddError);
            Assert.Equal(L.Accounts.Offline.InvalidName, viewModel.AddErrorText);
            Assert.Empty(dialogs.Messages);
            Assert.Empty(_store.List());
        }

        [Fact]
        public void AddDialogKindSwitchesConfirmLabel()
        {
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeAccountHttp());
            viewModel.OpenAddDialogCommand.Execute(null);

            Assert.True(viewModel.IsOfflineKind);
            Assert.Equal(L.AccountsUi.AddConfirm, viewModel.AddConfirmLabel);

            viewModel.SelectAddKindCommand.Execute(AccountsViewModel.AddKindMicrosoft);

            Assert.True(viewModel.IsMicrosoftKind);
            Assert.Equal(L.AccountsUi.AddConfirmMicrosoft, viewModel.AddConfirmLabel);

            viewModel.SelectAddKindCommand.Execute(AccountsViewModel.AddKindYggdrasil);

            Assert.True(viewModel.IsYggdrasilKind);
            Assert.Equal(L.AccountsUi.AddConfirmYggdrasil, viewModel.AddConfirmLabel);
        }

        [Fact]
        public void SwitchingSelectedAccountNotifies()
        {
            _store.Add(new OfflineAccount("Steve"));
            _store.Add(new OfflineAccount("Alex"));
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeAccountHttp());
            string toast = null;
            viewModel.ToastRequested = message => toast = message;

            viewModel.SelectAccountCommand.Execute(viewModel.Accounts[1]);

            Assert.Equal(string.Format(L.AccountsUi.Switched, "Alex"), toast);
            Assert.Equal("Alex", _accountService.SelectedAccount.UserName);
        }

        [Fact]
        public async Task DeleteConfirmedRemovesAccount()
        {
            _store.Add(new OfflineAccount("Steve"));
            var dialogs = new FakeDialogService { ConfirmResult = true };
            AccountsViewModel viewModel = CreateViewModel(dialogs, new FakeAccountHttp());
            var row = Assert.Single(viewModel.Accounts);

            await viewModel.DeleteAccountAsync(row);

            Assert.Empty(_store.List());
            Assert.Empty(viewModel.Accounts);
            Assert.Equal(string.Format(L.AccountsUi.Removed, "Steve"), viewModel.StatusText);
        }

        [Fact]
        public async Task DeleteCancelledKeepsAccount()
        {
            _store.Add(new OfflineAccount("Steve"));
            var dialogs = new FakeDialogService { ConfirmResult = false };
            AccountsViewModel viewModel = CreateViewModel(dialogs, new FakeAccountHttp());

            await viewModel.DeleteAccountAsync(Assert.Single(viewModel.Accounts));

            Assert.Single(_store.List());
        }

        [Fact]
        public void ExpiredMicrosoftAccountHasNoBadgeBeforeRefreshFails()
        {
            _store.Add(new MicrosoftAccount { UserName = "Notch", ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-10) });
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeAccountHttp());

            var row = Assert.IsType<AccountsViewModel.AccountRow>(Assert.Single(viewModel.Accounts));

            // 临期/过期但还能自动刷新的账户不亮徽标；只有刷新真正失败才亮
            Assert.False(row.NeedsRelogin);
            Assert.Equal(L.AccountsUi.KindMicrosoft, row.TypeLabel);
        }

        [Fact]
        public async Task FailedRefreshMarksReloginBadge()
        {
            _store.Add(new MicrosoftAccount
            {
                UserName = "Notch",
                RefreshToken = "ms-refresh-1",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-10),
            });
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeAccountHttp());

            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"invalid_grant\"}"));
            AccountAuthException error = await Assert.ThrowsAsync<AccountAuthException>(
                () => _accountService.OpenSessionAsync(_store.List()[0], new MicrosoftAuth(http), CancellationToken.None));

            Assert.True(error.NeedsRelogin);
            var row = Assert.Single(viewModel.Accounts);
            Assert.True(row.NeedsRelogin);
        }

        [Fact]
        public async Task MicrosoftLoginAutomaticallyCopiesUserCode()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.DeviceCodeUrl, "{\"device_code\":\"dc-1\",\"user_code\":\"ABCD-EFGH\","
                + "\"verification_uri\":\"https://www.microsoft.com/link\",\"interval\":30,\"expires_in\":900}");
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"authorization_pending\"}"));
            var clipboard = new FakeClipboardService();
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), http, new InlineDispatcher(), clipboard);
            string toast = null;
            viewModel.ToastRequested = message => toast = message;

            Task running = viewModel.AddMicrosoftAsync();
            viewModel.CancelMicrosoftCommand.Execute(null);
            await running;

            Assert.Equal("ABCD-EFGH", clipboard.LastText);
            Assert.Equal(L.AccountsUi.CodeCopied, toast);
        }

        [Fact]
        public void SelectedAccountWritesThroughToStore()
        {
            _store.Add(new OfflineAccount("Steve"));
            _store.Add(new OfflineAccount("Alex"));
            AccountsViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeAccountHttp());

            viewModel.SelectedAccount = viewModel.Accounts[1];

            Assert.Equal("Alex", _accountService.SelectedAccount.UserName);
        }

        private AccountsViewModel CreateViewModel(FakeDialogService dialogs, FakeAccountHttp http)
        {
            return CreateViewModel(dialogs, http, new InlineDispatcher());
        }

        private AccountsViewModel CreateViewModel(FakeDialogService dialogs, FakeAccountHttp http, IUiDispatcher dispatcher)
        {
            return CreateViewModel(dialogs, http, dispatcher, new FakeClipboardService());
        }

        private AccountsViewModel CreateViewModel(FakeDialogService dialogs, FakeAccountHttp http, IUiDispatcher dispatcher, IClipboardService clipboard)
        {
            return new AccountsViewModel(
                dispatcher,
                _accountService,
                new MicrosoftAuth(http),
                new YggdrasilAuth(http),
                new FakeAvatarService(),
                new FakeImageDecoder(),
                new FakeShellService(),
                clipboard,
                dialogs);
        }

        private static FakeAccountHttp HttpWithChain()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.DeviceCodeUrl, "{\"device_code\":\"dc-1\",\"user_code\":\"ABCD-EFGH\","
                + "\"verification_uri\":\"https://www.microsoft.com/link\",\"message\":\"go\","
                + "\"interval\":0,\"expires_in\":900}");
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"authorization_pending\"}"));
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access\",\"refresh_token\":\"ms-refresh\","
                + "\"token_type\":\"Bearer\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\","
                + "\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.XstsUrl, "{\"Token\":\"xsts-token\","
                + "\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\",\"xid\":\"253327479\"}]}}");
            http.Enqueue(MicrosoftAuth.McLoginUrl, "{\"access_token\":\"mc-token\",\"expires_in\":86400}");
            http.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http.Enqueue(MicrosoftAuth.ProfileUrl, "{\"id\":\"" + ProfileId + "\",\"name\":\"Notch\"}");
            return http;
        }

        // 构造线程视为 UI 线程；Post 入队由 Drain 在构造线程执行。
        // Avalonia 对非 UI 线程的 PropertyChanged 直接抛异常，这里模拟该约束。
        private sealed class AffinityDispatcher : IUiDispatcher
        {
            private readonly int _uiThreadId = Thread.CurrentThread.ManagedThreadId;
            private readonly List<Action> _posted = new List<Action>();

            public bool IsUiThread
            {
                get { return Thread.CurrentThread.ManagedThreadId == _uiThreadId; }
            }

            public void Post(Action action)
            {
                if (action == null)
                {
                    return;
                }

                lock (_posted)
                {
                    _posted.Add(action);
                }
            }

            public void Send(Action action)
            {
                action();
            }

            public void Drain()
            {
                while (true)
                {
                    Action action;
                    lock (_posted)
                    {
                        if (_posted.Count == 0)
                        {
                            return;
                        }

                        action = _posted[0];
                        _posted.RemoveAt(0);
                    }

                    action();
                }
            }
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread
            {
                get { return true; }
            }

            public void Post(Action action)
            {
                action();
            }

            public void Send(Action action)
            {
                action();
            }
        }

        private sealed class PlainCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText)
            {
                protectedText = plainText;
                return true;
            }

            public bool TryUnprotect(string protectedText, out string plainText)
            {
                plainText = protectedText;
                return true;
            }
        }

        private sealed class FakeAvatarService : IAvatarService
        {
            public event Action<IAccount> Changed
            {
                add { }
                remove { }
            }

            public Task<byte[]> GetAvatarAsync(IAccount account, CancellationToken cancellationToken)
            {
                return Task.FromResult<byte[]>(null);
            }

            public byte[] GetCustomAvatar(IAccount account)
            {
                return null;
            }

            public byte[] ReadCustomAvatar(string sourcePath)
            {
                return File.ReadAllBytes(sourcePath);
            }

            public void SaveAvatar(IAccount account, byte[] avatar)
            {
            }

            public void SaveCustomAvatar(IAccount account, byte[] avatar)
            {
            }

            public void ResetCustomAvatar(IAccount account)
            {
            }

            public void ClearCache(IAccount account)
            {
            }
        }

        private sealed class FakeClipboardService : IClipboardService
        {
            public string LastText;

            public void SetText(string text)
            {
                LastText = text;
            }
        }

        private sealed class FakeImageDecoder : IImageDecoder
        {
            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
            {
                return Task.FromResult(source);
            }

            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
            {
                return Task.FromResult(source ?? new byte[] { 1 });
            }
        }

        private sealed class FakeShellService : IShellService
        {
            public readonly List<string> OpenedUrls = new List<string>();

            public void OpenUrl(string url)
            {
                OpenedUrls.Add(url);
            }

            public void OpenFolder(string path)
            {
            }

            public Task<bool> RegisterProtocolAsync(string scheme)
            {
                return Task.FromResult(false);
            }

            public bool TryMoveToRecycle(string path)
            {
                return false;
            }
        }

        private sealed class FakeDialogService : IDialogService
        {
            public readonly List<Tuple<string, string>> Messages = new List<Tuple<string, string>>();
            public readonly List<Tuple<string, string>> Confirms = new List<Tuple<string, string>>();
            public bool ConfirmResult;

            public Task ShowMessageAsync(string title, string message)
            {
                Messages.Add(Tuple.Create(title, message));
                return Task.CompletedTask;
            }

            public Task<bool> ShowRetryAsync(string title, string message, string retryText)
            {
                return Task.FromResult(false);
            }

            public Task<bool> ShowConfirmAsync(string title, string message)
            {
                Confirms.Add(Tuple.Create(title, message));
                return Task.FromResult(ConfirmResult);
            }

            public Task ShowCrashAsync(CrashReport report)
            {
                return Task.CompletedTask;
            }
        }
    }
}
