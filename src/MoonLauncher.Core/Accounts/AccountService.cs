using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Accounts
{
    public sealed class AccountService
    {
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

        public YggdrasilAuth YggdrasilAuth { get; set; }

        public event Action ReloginStateChanged;

        public IAccount SelectedAccount
        {
            get { return _store.Selected; }
            set { _store.Selected = value; }
        }

        public void SaveInteractiveLogin(IAccount account)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            _store.Add(account);
            SetReloginRequired(account.Id, false);
        }

        public void ClearReloginRequired(string id)
        {
            SetReloginRequired(id, false);
        }

        public bool NeedsRelogin(IAccount account)
        {
            if (account == null || string.IsNullOrEmpty(account.Id))
            {
                return false;
            }

            if (_store.HasInvalidCredentials(account.Id))
            {
                return true;
            }

            lock (_reloginGate)
            {
                return _reloginRequired.Contains(account.Id);
            }
        }

        public async Task<IGameSession> OpenSessionAsync(IAccount account, MicrosoftAuth microsoft, CancellationToken cancellationToken)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            var microsoftAccount = account as MicrosoftAccount;
            if (microsoftAccount != null)
            {
                bool missingAccess = string.IsNullOrEmpty(microsoftAccount.AccessToken);
                if (microsoftAccount.NeedsRefresh || missingAccess || _store.HasInvalidCredentials(microsoftAccount.Id))
                {
                    if (string.IsNullOrEmpty(microsoftAccount.RefreshToken))
                    {
                        SetReloginRequired(microsoftAccount.Id, true);
                        throw new AccountAuthException(L.Accounts.Microsoft.Relogin, true);
                    }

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

                if (string.IsNullOrEmpty(microsoftAccount.AccessToken))
                {
                    SetReloginRequired(microsoftAccount.Id, true);
                    throw new AccountAuthException(L.Accounts.Microsoft.Relogin, true);
                }
            }

            var yggdrasilAccount = account as YggdrasilAccount;
            if (yggdrasilAccount != null)
            {
                await RefreshYggdrasilAsync(yggdrasilAccount, cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrEmpty(yggdrasilAccount.AccessToken))
                {
                    SetReloginRequired(yggdrasilAccount.Id, true);
                    throw new AccountAuthException(L.Accounts.Yggdrasil.Relogin, true);
                }
            }

            return account.ToSession();
        }

        private async Task RefreshYggdrasilAsync(YggdrasilAccount account, CancellationToken cancellationToken)
        {
            if (NeedsRelogin(account))
            {
                SetReloginRequired(account.Id, true);
                throw new AccountAuthException(L.Accounts.Yggdrasil.Relogin, true);
            }

            if (YggdrasilAuth == null)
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
