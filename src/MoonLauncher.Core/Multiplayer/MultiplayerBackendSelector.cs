using System;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Accounts;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class MultiplayerBackendSelector
    {
        private readonly Func<MicrosoftAccount, IMultiplayerBackend> _xboxFactory;
        private readonly Func<IAccount, IMultiplayerBackend> _tunnelFactory;

        public MultiplayerBackendSelector(
            Func<MicrosoftAccount, IMultiplayerBackend> xboxFactory,
            Func<IAccount, IMultiplayerBackend> tunnelFactory)
        {
            if (xboxFactory == null)
            {
                throw new ArgumentNullException("xboxFactory");
            }

            if (tunnelFactory == null)
            {
                throw new ArgumentNullException("tunnelFactory");
            }

            _xboxFactory = xboxFactory;
            _tunnelFactory = tunnelFactory;
        }

        public IMultiplayerBackend Select(IAccount account)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            var microsoft = account as MicrosoftAccount;
            if (HasXboxCapability(microsoft))
            {
                return _xboxFactory(microsoft);
            }

            return _tunnelFactory(account);
        }

        public static MultiplayerBackendKind SelectKind(IAccount account)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            return HasXboxCapability(account as MicrosoftAccount) ? MultiplayerBackendKind.XboxLive : MultiplayerBackendKind.FriendTunnel;
        }

        private static bool HasXboxCapability(MicrosoftAccount account)
        {
            return account != null && !string.IsNullOrWhiteSpace(account.Xuid) &&
                !string.IsNullOrWhiteSpace(account.XstsUhs) && !string.IsNullOrWhiteSpace(account.XstsToken);
        }
    }
}
