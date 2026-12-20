using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Multiplayer.Scaffolding;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class XboxLiveFriendService : IXboxLiveFriendService
    {
        private const string DefaultVirtualAddress = "10.0.0.1";
        private const int DefaultPort = 25565;
        private const string DefaultWorldName = "MoonLauncher";

        private readonly IMultiplayerHttpTransport _transport;
        private readonly XboxLiveTokenProvider _tokenProvider;
        private readonly string _sessionBaseUrl;
        private readonly string _socialBaseUrl;

        public XboxLiveFriendService(
            IHttpClient http,
            IMultiplayerHttpTransport transport = null,
            string sessionBaseUrl = null,
            string socialBaseUrl = null,
            XboxLiveTokenProvider tokenProvider = null)
        {
            if (transport == null && http == null && tokenProvider == null)
            {
                throw new ArgumentNullException("http");
            }

            _transport = transport ?? new NetMultiplayerHttpTransport();
            _tokenProvider = tokenProvider ?? new XboxLiveTokenProvider(http);
            _sessionBaseUrl = sessionBaseUrl ?? MpsdSessionClient.DefaultSessionBaseUrl;
            _socialBaseUrl = socialBaseUrl ?? MpsdSessionClient.DefaultSocialBaseUrl;
        }

        public async Task<IList<Friend>> GetFriendsAsync(MicrosoftAccount account, XboxInviteConfig config, CancellationToken cancellationToken)
        {
            bool configValid = config != null && config.IsValid;
            XboxLiveTokenInfo token = await _tokenProvider.GetTokenAsync(account, cancellationToken).ConfigureAwait(false);
            var client = new MpsdSessionClient(_transport, CreateCredential(token, configValid ? config : null), _sessionBaseUrl, _socialBaseUrl);
            IList<Friend> friends = await client.GetFriendsAsync(cancellationToken).ConfigureAwait(false);
            friends = friends ?? new List<Friend>();
            if (!configValid || friends.Count == 0)
            {
                foreach (Friend friend in friends)
                {
                    friend.IsOnline = false;
                    friend.CanInvite = false;
                }

                return friends;
            }

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            using (var throttle = new SemaphoreSlim(8, 8))
            {
                var tasks = new Task<bool>[friends.Count];
                for (int i = 0; i < friends.Count; i++)
                {
                    string xuid = friends[i].Xuid;
                    tasks[i] = CheckFriendOnlineAsync(client, config, xuid, now, throttle, cancellationToken);
                }

                bool[] results = await Task.WhenAll(tasks).ConfigureAwait(false);
                for (int i = 0; i < friends.Count; i++)
                {
                    friends[i].IsOnline = results[i];
                    friends[i].CanInvite = results[i];
                }
            }

            return friends;
        }

        private static async Task<bool> CheckFriendOnlineAsync(
            MpsdSessionClient client,
            XboxInviteConfig config,
            string xuid,
            long nowSeconds,
            SemaphoreSlim throttle,
            CancellationToken cancellationToken)
        {
            await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                SessionReference reference = XboxLivePresence.ReferenceForUser(config, xuid);
                return await client.IsPresenceOnlineAsync(reference, nowSeconds, XboxLivePresence.DefaultMaxAgeSeconds, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return false;
            }
            finally
            {
                throttle.Release();
            }
        }

        public async Task<MultiplayerInvite> SendInviteAsync(
            MicrosoftAccount account,
            XboxInviteConfig config,
            string roomCode,
            string invitedXuid,
            CancellationToken cancellationToken)
        {
            if (config == null || !config.IsValid)
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InviteConfigMissing);
            }

            string normalizedCode = (roomCode ?? string.Empty).Trim();
            ScaffoldingRoomCode ignored;
            if (!ScaffoldingRoomCode.TryParse(normalizedCode, out ignored))
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidRoom);
            }

            MultiplayerProtocol.ValidateXuid(invitedXuid);
            XboxLiveTokenInfo token = await _tokenProvider.GetTokenAsync(account, cancellationToken).ConfigureAwait(false);
            var client = new MpsdSessionClient(_transport, CreateCredential(token, config), _sessionBaseUrl, _socialBaseUrl);
            var options = new RoomOptions
            {
                SessionName = Guid.NewGuid().ToString("N"),
                Code = normalizedCode,
                VirtualAddress = DefaultVirtualAddress,
                Port = DefaultPort,
                WorldName = DefaultWorldName,
                JoinRestriction = RoomJoinRestriction.Followed,
            };
            Room room = await client.CreateRoomAsync(options, cancellationToken).ConfigureAwait(false);
            return await client.InviteAsync(room.Reference, invitedXuid, cancellationToken).ConfigureAwait(false);
        }

        public async Task<string> ResolveInviteRoomCodeAsync(MicrosoftAccount account, string handleId, CancellationToken cancellationToken)
        {
            XboxLiveTokenInfo token = await _tokenProvider.GetTokenAsync(account, cancellationToken).ConfigureAwait(false);
            var credential = CreateCredential(token, null);
            var client = new MpsdSessionClient(_transport, credential, _sessionBaseUrl, _socialBaseUrl);
            MultiplayerInvite invite = await client.GetInviteAsync(handleId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(invite.InvitedXuid, credential.Xuid, StringComparison.Ordinal))
            {
                throw new MultiplayerException(MultiplayerError.InviteWrongUser, L.Multiplayer.InviteUnavailable);
            }

            if (invite.ExpiresAtUtc != default(DateTime) && invite.ExpiresAtUtc <= DateTime.UtcNow)
            {
                throw new MultiplayerException(MultiplayerError.InviteExpired, L.Multiplayer.InviteUnavailable);
            }

            Room room = await client.GetRoomAsync(invite.Session, cancellationToken).ConfigureAwait(false);
            return room.Code;
        }

        private static XboxLiveCredential CreateCredential(XboxLiveTokenInfo token, XboxInviteConfig config)
        {
            return new XboxLiveCredential
            {
                Xuid = token.Xuid,
                UserHash = token.UserHash,
                XstsToken = token.XstsToken,
                Scid = config == null ? null : config.Scid,
                TemplateName = config == null ? null : config.TemplateName,
                TitleId = config == null ? 0 : config.TitleId,
            };
        }
    }
}
