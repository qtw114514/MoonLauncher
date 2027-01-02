using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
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
        private const string DefaultPeopleHubBaseUrl = "https://peoplehub.xboxlive.com";

        private readonly string _sessionBaseUrl;
        private readonly string _socialBaseUrl;
        private readonly string _peopleHubBaseUrl;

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
            _peopleHubBaseUrl = DefaultPeopleHubBaseUrl;
        }

        public async Task<XboxFriendAddResult> AddFriendByGamertagAsync(MicrosoftAccount account, string gamertag, CancellationToken cancellationToken)
        {
            string query = (gamertag ?? string.Empty).Trim();
            if (query.Length == 0)
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.MultiplayerUi.FriendInvalidGamertag);
            }

            XboxLiveTokenInfo token = await _tokenProvider.GetTokenAsync(account, cancellationToken).ConfigureAwait(false);
            string credential = CreateCredential(token, null).Authorization();
            string searchUrl = _peopleHubBaseUrl + "/users/me/people/search/decoration/detail,preferredColor?q=" +
                Uri.EscapeDataString(query) + "&maxItems=25";
            JNode searchResult = await SendPeopleRequestAsync("GET", searchUrl, credential, "3", cancellationToken).ConfigureAwait(false);
            JNode people = searchResult == null ? null : searchResult["people"];

            string xuid = null;
            string resolvedGamertag = null;
            if (people != null && people.Type == JNodeType.Array)
            {
                for (int i = 0; i < people.Count; i++)
                {
                    JNode person = people.Get(i);
                    string candidateGt = person["gamertag"] != null ? person["gamertag"].AsString() : null;
                    string modernGt = person["modernGamertag"] != null ? person["modernGamertag"].AsString() : null;
                    string uniqueModernGt = person["uniqueModernGamertag"] != null ? person["uniqueModernGamertag"].AsString() : null;
                    string modernSuffix = person["modernGamertagSuffix"] != null ? person["modernGamertagSuffix"].AsString() : null;
                    string combinedModernGt = !string.IsNullOrEmpty(modernGt) && !string.IsNullOrEmpty(modernSuffix)
                        ? modernGt + "#" + modernSuffix
                        : null;
                    if (string.Equals(candidateGt, query, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(modernGt, query, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(uniqueModernGt, query, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(combinedModernGt, query, StringComparison.OrdinalIgnoreCase))
                    {
                        xuid = person["xuid"] != null ? person["xuid"].AsString() : null;
                        resolvedGamertag = uniqueModernGt ?? combinedModernGt ?? candidateGt ?? modernGt;
                        break;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(xuid))
            {
                throw new MultiplayerException(MultiplayerError.NotFound, L.MultiplayerUi.FriendNotFound);
            }

            string addUrl = _socialBaseUrl + "/users/me/people/friends/v2/xuid(" + xuid + ")";
            JNode addResult = await SendPeopleRequestAsync("PUT", addUrl, credential, null, cancellationToken).ConfigureAwait(false);
            JNode isFriendNode = addResult == null ? null : addResult["isFriend"];
            return new XboxFriendAddResult
            {
                Gamertag = resolvedGamertag ?? query,
                Xuid = xuid,
                IsFriend = isFriendNode != null && isFriendNode.Type == JNodeType.Bool && isFriendNode.AsBool(),
            };
        }

        public async Task<IList<FriendRequest>> GetFriendRequestsAsync(MicrosoftAccount account, CancellationToken cancellationToken)
        {
            XboxLiveTokenInfo token = await _tokenProvider.GetTokenAsync(account, cancellationToken).ConfigureAwait(false);
            string credential = CreateCredential(token, null).Authorization();
            string url = _peopleHubBaseUrl + "/users/me/people/friendrequests(received)";
            JNode result = await SendPeopleRequestAsync("GET", url, credential, "7", cancellationToken).ConfigureAwait(false);
            var requests = new List<FriendRequest>();
            JNode people = result == null ? null : result["people"];
            if (people == null || people.Type != JNodeType.Array)
            {
                return requests;
            }

            for (int i = 0; i < people.Count; i++)
            {
                JNode person = people.Get(i);
                string xuid = person["xuid"] == null ? null : person["xuid"].AsString();
                if (string.IsNullOrWhiteSpace(xuid))
                {
                    continue;
                }

                string gamertag = person["gamertag"] == null ? null : person["gamertag"].AsString();
                if (string.IsNullOrWhiteSpace(gamertag) && person["modernGamertag"] != null)
                {
                    gamertag = person["modernGamertag"].AsString();
                }

                requests.Add(new FriendRequest
                {
                    Xuid = xuid,
                    Gamertag = string.IsNullOrWhiteSpace(gamertag) ? xuid : gamertag,
                    IsOnline = string.Equals(MultiplayerProtocol.String(person["presenceState"]), "Online", StringComparison.OrdinalIgnoreCase),
                });
            }

            return requests;
        }

        public async Task RespondFriendRequestAsync(MicrosoftAccount account, string xuid, bool accept, CancellationToken cancellationToken)
        {
            MultiplayerProtocol.ValidateXuid(xuid);
            XboxLiveTokenInfo token = await _tokenProvider.GetTokenAsync(account, cancellationToken).ConfigureAwait(false);
            string credential = CreateCredential(token, null).Authorization();
            string url = _socialBaseUrl + "/users/me/people/friends/v2/xuid(" + xuid + ")";
            await SendPeopleRequestAsync(accept ? "PUT" : "DELETE", url, credential, null, cancellationToken).ConfigureAwait(false);
        }

        private async Task<JNode> SendPeopleRequestAsync(string method, string url, string authorization, string contractVersion, CancellationToken cancellationToken)
        {
            var headers = new Dictionary<string, string>
            {
                { "Authorization", authorization },
                { "Accept", "application/json" },
            };
            if (contractVersion != null)
            {
                headers["x-xbl-contract-version"] = contractVersion;
            }

            MultiplayerHttpResponse response;
            try
            {
                response = await _transport.SendAsync(new MultiplayerHttpRequest
                {
                    Method = method,
                    Url = url,
                    Body = null,
                    Headers = headers,
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new MultiplayerException(MultiplayerError.RequestFailed, L.Multiplayer.RequestFailed, ex);
            }

            if (response == null || response.StatusCode < 200 || response.StatusCode >= 300)
            {
                int status = response == null ? 0 : response.StatusCode;
                if (status == 404 || status == 410)
                {
                    throw new MultiplayerException(MultiplayerError.NotFound, L.MultiplayerUi.FriendNotFound) { HttpStatus = status };
                }

                throw MultiplayerException.FromStatus(status);
            }

            if (string.IsNullOrWhiteSpace(response.Body))
            {
                return null;
            }

            try
            {
                return JNode.Parse(response.Body);
            }
            catch (FormatException ex)
            {
                throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.InvalidResponse, ex);
            }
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
                    friend.IsMlOnline = false;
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
                    friends[i].IsMlOnline = results[i];
                    friends[i].IsOnline = results[i] || friends[i].IsOnline;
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
