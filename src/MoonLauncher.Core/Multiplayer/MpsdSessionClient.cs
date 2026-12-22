using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class MpsdSessionClient
    {
        public const string DefaultSessionBaseUrl = "https://sessiondirectory.xboxlive.com";
        public const string DefaultSocialBaseUrl = "https://social.xboxlive.com";

        private readonly IMultiplayerHttpTransport _http;
        private readonly XboxLiveCredential _credential;
        private readonly InviteReplayGuard _replayGuard;
        private readonly string _sessionBaseUrl;
        private readonly string _socialBaseUrl;

        public MpsdSessionClient(IMultiplayerHttpTransport http, XboxLiveCredential credential)
            : this(http, credential, DefaultSessionBaseUrl, DefaultSocialBaseUrl)
        {
        }

        public MpsdSessionClient(IMultiplayerHttpTransport http, XboxLiveCredential credential, string sessionBaseUrl, string socialBaseUrl, InviteReplayGuard replayGuard = null)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            if (credential == null)
            {
                throw new ArgumentNullException("credential");
            }

            credential.ValidateIdentity();
            _http = http;
            _credential = credential;
            _replayGuard = replayGuard ?? new InviteReplayGuard();
            _sessionBaseUrl = (sessionBaseUrl ?? string.Empty).TrimEnd('/');
            _socialBaseUrl = (socialBaseUrl ?? string.Empty).TrimEnd('/');
        }

        public async Task<IList<Friend>> GetFriendsAsync(CancellationToken cancellationToken)
        {
            string url = _socialBaseUrl + "/users/xuid(" + _credential.Xuid + ")/people?view=Friends";
            JNode response = await SendJson("GET", url, null, "3", cancellationToken, false).ConfigureAwait(false);
            JNode people = response == null ? null : response["people"];
            if (people == null || people.Type != JNodeType.Array)
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            var friends = new List<Friend>();
            for (int i = 0; i < people.Count; i++)
            {
                JNode person = people.Get(i);
                string xuid = MultiplayerProtocol.RequiredString(person["xuid"]);
                MultiplayerProtocol.ValidateXuid(xuid);
                friends.Add(new Friend
                {
                    Xuid = xuid,
                    Gamertag = MultiplayerProtocol.RequiredString(person["gamertag"]),
                    IsOnline = string.Equals(MultiplayerProtocol.String(person["presenceState"]), "Online", StringComparison.OrdinalIgnoreCase),
                    CanInvite = true,
                });
            }

            return friends;
        }

        public Task<Room> CreateRoomAsync(RoomOptions options, CancellationToken cancellationToken)
        {
            ValidateOptions(options);
            _credential.Validate();
            var reference = new SessionReference
            {
                Scid = _credential.Scid,
                TemplateName = _credential.TemplateName,
                Name = string.IsNullOrEmpty(options.SessionName) ? Guid.NewGuid().ToString("N") : options.SessionName,
            };
            MultiplayerProtocol.ValidateReference(reference);

            var body = JNode.CreateObject();
            var constants = JNode.CreateObject();
            var constantSystem = JNode.CreateObject();
            var capabilities = JNode.CreateObject();
            capabilities["userAuthorizationStyle"] = JNode.CreateBool(true);
            constantSystem["capabilities"] = capabilities;
            constants["system"] = constantSystem;
            body["constants"] = constants;

            var properties = JNode.CreateObject();
            var system = JNode.CreateObject();
            system["joinRestriction"] = JNode.CreateString(options.JoinRestriction == RoomJoinRestriction.Local ? "local" : "followed");
            system["readRestriction"] = JNode.CreateString(options.JoinRestriction == RoomJoinRestriction.Local ? "local" : "followed");
            system["closed"] = JNode.CreateBool(false);
            properties["system"] = system;
            properties["custom"] = CustomProperties(options);
            body["properties"] = properties;
            body["members"] = HostMember(options);

            return PutRoom(reference, body, cancellationToken);
        }

        public async Task<Room> GetRoomAsync(SessionReference reference, CancellationToken cancellationToken)
        {
            MultiplayerProtocol.ValidateReference(reference);
            JNode response = await SendJson("GET", SessionUrl(reference), null, "107", cancellationToken).ConfigureAwait(false);
            return MultiplayerProtocol.RoomFromSession(response, reference);
        }

        public async Task<MultiplayerInvite> InviteAsync(SessionReference reference, string invitedXuid, CancellationToken cancellationToken)
        {
            MultiplayerProtocol.ValidateReference(reference);
            MultiplayerProtocol.ValidateXuid(invitedXuid);
            if (_credential.TitleId == 0)
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InviteConfigMissing);
            }
            var body = JNode.CreateObject();
            body["version"] = JNode.CreateNumber(1);
            body["type"] = JNode.CreateString("invite");
            body["sessionRef"] = MultiplayerProtocol.ReferenceNode(reference);
            var attributes = JNode.CreateObject();
            attributes["titleId"] = JNode.CreateNumber(_credential.TitleId);
            attributes["context"] = JNode.CreateString("moonlauncher");
            body["inviteAttributes"] = attributes;
            body["invitedXuid"] = JNode.CreateString(invitedXuid);

            JNode response = await SendJson("POST", _sessionBaseUrl + "/handles", body, "107", cancellationToken).ConfigureAwait(false);
            return ParseInvite(response, reference, invitedXuid);
        }

        public async Task<MultiplayerInvite> GetInviteAsync(string handleId, CancellationToken cancellationToken)
        {
            string handle = NormalizeHandle(handleId);
            JNode response = await SendJson("GET", _sessionBaseUrl + "/handles/" + handle, null, "107", cancellationToken).ConfigureAwait(false);
            return ParseInvite(response, null, null);
        }

        public async Task<Room> AcceptInviteAsync(MultiplayerInvite invite, CancellationToken cancellationToken)
        {
            if (invite == null)
            {
                throw new ArgumentNullException("invite");
            }

            if (_replayGuard.IsReplay(invite.HandleId))
            {
                throw new MultiplayerException(MultiplayerError.InviteReplayed, L.Multiplayer.InviteUnavailable);
            }

            MultiplayerInvite resolved = await GetInviteAsync(invite.HandleId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(resolved.InvitedXuid, _credential.Xuid, StringComparison.Ordinal))
            {
                throw new MultiplayerException(MultiplayerError.InviteWrongUser, L.Multiplayer.InviteUnavailable);
            }

            Room room = await GetRoomAsync(resolved.Session, cancellationToken).ConfigureAwait(false);
            if (!_replayGuard.TryAccept(resolved, _credential.Xuid))
            {
                throw new MultiplayerException(MultiplayerError.InviteReplayed, L.Multiplayer.InviteUnavailable);
            }

            return room;
        }

        public async Task CloseRoomAsync(SessionReference reference, CancellationToken cancellationToken)
        {
            MultiplayerProtocol.ValidateReference(reference);
            var body = JNode.CreateObject();
            var properties = JNode.CreateObject();
            var system = JNode.CreateObject();
            system["closed"] = JNode.CreateBool(true);
            properties["system"] = system;
            body["properties"] = properties;
            await SendJson("PUT", SessionUrl(reference), body, "107", cancellationToken).ConfigureAwait(false);
        }

        internal async Task PutPresenceAsync(SessionReference reference, long timestampSeconds, CancellationToken cancellationToken)
        {
            MultiplayerProtocol.ValidateReference(reference);
            var system = JNode.CreateObject();
            system["joinRestriction"] = JNode.CreateString("followed");
            system["readRestriction"] = JNode.CreateString("followed");
            system["closed"] = JNode.CreateBool(false);
            var custom = JNode.CreateObject();
            custom["client"] = JNode.CreateString(XboxLivePresence.ClientName);
            custom["protocolVersion"] = JNode.CreateNumber(XboxLivePresence.ProtocolVersion);
            custom["lastSeen"] = JNode.CreateNumber(timestampSeconds);
            var properties = JNode.CreateObject();
            properties["system"] = system;
            properties["custom"] = custom;
            var body = JNode.CreateObject();
            body["properties"] = properties;
            await SendJson("PUT", SessionUrl(reference), body, "107", cancellationToken).ConfigureAwait(false);
        }

        internal async Task<bool> IsPresenceOnlineAsync(SessionReference reference, long nowSeconds, long maxAgeSeconds, CancellationToken cancellationToken)
        {
            MultiplayerProtocol.ValidateReference(reference);
            JNode response;
            try
            {
                response = await SendJson("GET", SessionUrl(reference), null, "107", cancellationToken, false).ConfigureAwait(false);
            }
            catch (MultiplayerException ex) when (ex.HttpStatus == 404 || ex.HttpStatus == 410)
            {
                return false;
            }

            JNode properties = response == null ? null : response["properties"];
            JNode system = properties == null ? null : properties["system"];
            JNode custom = properties == null ? null : properties["custom"];
            JNode closedNode = system == null ? null : system["closed"];
            if (closedNode != null && closedNode.Type == JNodeType.Bool && closedNode.AsBool())
            {
                return false;
            }

            string client = custom == null ? null : MultiplayerProtocol.String(custom["client"]);
            JNode versionNode = custom == null ? null : custom["protocolVersion"];
            JNode lastSeenNode = custom == null ? null : custom["lastSeen"];
            if (!string.Equals(client, XboxLivePresence.ClientName, StringComparison.Ordinal) ||
                versionNode == null || versionNode.Type != JNodeType.Number || versionNode.AsNumber() != XboxLivePresence.ProtocolVersion ||
                lastSeenNode == null || lastSeenNode.Type != JNodeType.Number)
            {
                return false;
            }

            double lastSeen = lastSeenNode.AsNumber();
            double age = nowSeconds - lastSeen;
            return lastSeen > 0 && age >= -30 && age <= maxAgeSeconds;
        }

        internal async Task DeleteSessionAsync(SessionReference reference, CancellationToken cancellationToken)
        {
            MultiplayerProtocol.ValidateReference(reference);
            try
            {
                await SendJson("DELETE", SessionUrl(reference), null, "107", cancellationToken).ConfigureAwait(false);
            }
            catch (MultiplayerException ex) when (ex.HttpStatus == 404 || ex.HttpStatus == 410)
            {
            }
        }

        private Task<Room> PutRoom(SessionReference reference, JNode body, CancellationToken cancellationToken)
        {
            return PutRoomCore(reference, body, cancellationToken);
        }

        private async Task<Room> PutRoomCore(SessionReference reference, JNode body, CancellationToken cancellationToken)
        {
            JNode response = await SendJson("PUT", SessionUrl(reference), body, "107", cancellationToken).ConfigureAwait(false);
            return MultiplayerProtocol.RoomFromSession(response, reference);
        }

        private async Task<JNode> SendJson(string method, string url, JNode body, string contractVersion, CancellationToken cancellationToken, bool userAuthorizationStyle = true)
        {
            MultiplayerHttpResponse response;
            try
            {
                response = await _http.SendAsync(new MultiplayerHttpRequest
                {
                    Method = method,
                    Url = userAuthorizationStyle ? url + (url.IndexOf('?') >= 0 ? "&" : "?") + "userAuthorizationStyle=true" : url,
                    Body = body,
                    Headers = new Dictionary<string, string>
                    {
                        { "Authorization", _credential.Authorization() },
                        { "x-xbl-contract-version", contractVersion },
                        { "Accept", "application/json" },
                    },
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is InvalidOperationException)
            {
                throw new MultiplayerException(MultiplayerError.RequestFailed, L.Multiplayer.RequestFailed, ex);
            }

            if (response == null)
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            if (response.StatusCode < 200 || response.StatusCode >= 300)
            {
                throw MultiplayerException.FromStatus(response.StatusCode);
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

        private MultiplayerInvite ParseInvite(JNode response, SessionReference fallback, string invitedFallback)
        {
            if (response == null || response.Type != JNodeType.Object)
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            string type = MultiplayerProtocol.String(response["type"]);
            if (type != null && !string.Equals(type, "invite", StringComparison.OrdinalIgnoreCase))
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            string handle = NormalizeHandle(MultiplayerProtocol.RequiredString(response["id"]));
            var invite = new MultiplayerInvite
            {
                HandleId = handle,
                Session = response["sessionRef"] == null ? fallback : MultiplayerProtocol.Reference(response["sessionRef"]),
                SenderXuid = MultiplayerProtocol.String(response["senderXuid"]) ?? _credential.Xuid,
                InvitedXuid = MultiplayerProtocol.String(response["invitedXuid"]) ?? invitedFallback,
                Context = MultiplayerProtocol.String(response["inviteAttributes"] == null ? null : response["inviteAttributes"]["context"]),
                ReceivedAtUtc = DateTime.UtcNow,
            };

            if (invite.Session == null || string.IsNullOrEmpty(invite.InvitedXuid))
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            MultiplayerProtocol.ValidateXuid(invite.InvitedXuid);
            MultiplayerProtocol.ValidateXuid(invite.SenderXuid);
            DateTime expiration;
            string expirationText = MultiplayerProtocol.String(response["expiration"]);
            if (!DateTime.TryParse(expirationText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out expiration))
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            invite.ExpiresAtUtc = expiration.ToUniversalTime();
            if (invite.ExpiresAtUtc == default(DateTime))
            {
                throw MultiplayerProtocol.InvalidResponse();
            }

            return invite;
        }

        private string SessionUrl(SessionReference reference)
        {
            return _sessionBaseUrl + "/serviceconfigs/" + Uri.EscapeDataString(reference.Scid) +
                "/sessionTemplates/" + MultiplayerProtocol.Segment(reference.TemplateName) +
                "/sessions/" + MultiplayerProtocol.Segment(reference.Name);
        }

        private static JNode CustomProperties(RoomOptions options)
        {
            var custom = JNode.CreateObject();
            custom["code"] = JNode.CreateString(options.Code);
            custom["vip"] = JNode.CreateString(options.VirtualAddress);
            custom["port"] = JNode.CreateNumber(options.Port);
            custom["world"] = JNode.CreateString(options.WorldName);
            return custom;
        }

        private static JNode HostMember(RoomOptions options)
        {
            var members = JNode.CreateObject();
            var me = JNode.CreateObject();
            var properties = JNode.CreateObject();
            var system = JNode.CreateObject();
            system["active"] = JNode.CreateBool(true);
            if (!string.IsNullOrEmpty(options.ConnectionId))
            {
                Guid connection;
                if (!Guid.TryParse(options.ConnectionId, out connection))
                {
                    throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidConnection);
                }

                system["connection"] = JNode.CreateString(connection.ToString("D"));
            }

            if (!string.IsNullOrEmpty(options.SubscriptionId))
            {
                var subscription = JNode.CreateObject();
                subscription["id"] = JNode.CreateString(options.SubscriptionId);
                var changes = JNode.CreateArray();
                changes.Add(JNode.CreateString("everything"));
                subscription["changeTypes"] = changes;
                system["subscription"] = subscription;
            }

            properties["system"] = system;
            me["properties"] = properties;
            members["me"] = me;
            return members;
        }

        private static void ValidateOptions(RoomOptions options)
        {
            if (options == null || string.IsNullOrWhiteSpace(options.Code) || options.Code.Length > 128 ||
                string.IsNullOrWhiteSpace(options.VirtualAddress) || options.VirtualAddress.Length > 255 ||
                options.Port < 1 || options.Port > 65535 || string.IsNullOrWhiteSpace(options.WorldName) || options.WorldName.Length > 256)
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidRoom);
            }
        }

        private static string NormalizeHandle(string value)
        {
            Guid handle;
            if (!Guid.TryParse(value, out handle))
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidInvite);
            }

            return handle.ToString("D");
        }
    }
}
