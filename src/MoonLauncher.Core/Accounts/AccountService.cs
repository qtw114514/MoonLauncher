using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Accounts
{
    using Settings = MoonLauncher.Core.Settings.Settings;

    // 账户域门面：选中的账户 + 过期凭据刷新 + 会话生成。VM 层只跟这个类打交道。
    public sealed class AccountService
    {
        public const string MicrosoftClientIdKey = "accounts.microsoftClientId";

        private readonly AccountStore _store;
        private readonly Settings _settings;

        public AccountService(AccountStore store, Settings settings)
        {
            if (store == null)
            {
                throw new ArgumentNullException("store");
            }

            _store = store;
            _settings = settings;
        }

        public AccountStore Store
        {
            get { return _store; }
        }

        public string MicrosoftClientId
        {
            get { return _settings == null ? string.Empty : (_settings.GetString(MicrosoftClientIdKey, string.Empty) ?? string.Empty).Trim(); }
        }

        public IAccount SelectedAccount
        {
            get { return _store.Selected; }
            set { _store.Selected = value; }
        }

        // 令牌即将过期的微软账户先刷新再取会话；刷新失败抛 AccountAuthException（NeedsRelogin=true 时需重新登录）
        public async Task<IGameSession> OpenSessionAsync(IAccount account, MicrosoftAuth microsoft, CancellationToken cancellationToken)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            var microsoftAccount = account as MicrosoftAccount;
            if (microsoftAccount != null && microsoftAccount.NeedsRefresh)
            {
                await microsoft.RefreshAsync(microsoftAccount, MicrosoftClientId, cancellationToken).ConfigureAwait(false);
                _store.Update(microsoftAccount);
            }

            return account.ToSession();
        }
    }
}
