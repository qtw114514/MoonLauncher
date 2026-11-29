using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Accounts
{
    // 账户域门面：选中的账户 + 过期凭据刷新 + 会话生成。VM 层只跟这个类打交道。
    public sealed class AccountService
    {
        // 内置 Azure 应用（客户端）ID，公开客户端流，已过 Minecraft API 审核
        public const string MicrosoftClientId = "74c9ddf3-3e64-4bc8-9236-136525dc5883";

        private readonly AccountStore _store;
        private readonly object _reloginGate = new object();
        private readonly HashSet<string> _reloginRequired = new HashSet<string>(StringComparer.Ordinal);

        public AccountService(AccountStore store)
        {
            if (store == null)
            {
                throw new ArgumentNullException("store");
            }

            _store = store;
        }

        public AccountStore Store
        {
            get { return _store; }
        }

        // 外置账户启动前刷新令牌用；未注入时跳过刷新，直接拿现有令牌启动
        public YggdrasilAuth YggdrasilAuth { get; set; }

        // 刷新真正失败才触发；回调可能在后台线程，订阅方自行切回 UI
        public event Action ReloginStateChanged;

        public IAccount SelectedAccount
        {
            get { return _store.Selected; }
            set { _store.Selected = value; }
        }

        // 只反映刷新失败的结果；临期但可自动刷新的账户不算
        public bool NeedsRelogin(IAccount account)
        {
            if (account == null || string.IsNullOrEmpty(account.Id))
            {
                return false;
            }

            lock (_reloginGate)
            {
                return _reloginRequired.Contains(account.Id);
            }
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
                try
                {
                    await microsoft.RefreshAsync(microsoftAccount, MicrosoftClientId, cancellationToken).ConfigureAwait(false);
                    _store.Update(microsoftAccount);
                    SetReloginRequired(microsoftAccount.Id, false);
                }
                catch (AccountAuthException ex)
                {
                    if (ex.NeedsRelogin)
                    {
                        SetReloginRequired(microsoftAccount.Id, true);
                    }

                    throw;
                }
            }

            var yggdrasilAccount = account as YggdrasilAccount;
            if (yggdrasilAccount != null)
            {
                await RefreshYggdrasilAsync(yggdrasilAccount, cancellationToken).ConfigureAwait(false);
            }

            return account.ToSession();
        }

        private async Task RefreshYggdrasilAsync(YggdrasilAccount account, CancellationToken cancellationToken)
        {
            if (NeedsRelogin(account))
            {
                throw new AccountAuthException(L.Accounts.Yggdrasil.Relogin, true);
            }

            if (YggdrasilAuth == null || string.IsNullOrEmpty(account.AccessToken))
            {
                return;
            }

            try
            {
                await YggdrasilAuth.RefreshAsync(account, cancellationToken).ConfigureAwait(false);
                _store.Update(account);
                SetReloginRequired(account.Id, false);
            }
            catch (AccountAuthException ex) when (ex.NeedsRelogin)
            {
                SetReloginRequired(account.Id, true);
                throw;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException && cancellationToken.IsCancellationRequested))
            {
                // 网络问题不挡启动：手里的令牌可能仍有效，进服失败由服务器侧反馈
                Log.Warn("yggdrasil refresh failed, launching with existing token: " + ex.Message);
            }
        }

        private void SetReloginRequired(string id, bool required)
        {
            if (string.IsNullOrEmpty(id))
            {
                return;
            }

            bool changed;
            lock (_reloginGate)
            {
                changed = required ? _reloginRequired.Add(id) : _reloginRequired.Remove(id);
            }

            if (!changed)
            {
                return;
            }

            var handler = ReloginStateChanged;
            if (handler != null)
            {
                handler();
            }
        }
    }
}
