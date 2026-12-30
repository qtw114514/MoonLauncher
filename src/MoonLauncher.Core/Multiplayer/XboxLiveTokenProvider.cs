using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class XboxLiveTokenInfo
    {
        public string UserHash { get; set; }

        public string XstsToken { get; set; }

        public string Xuid { get; set; }

        public DateTime ExpiresAtUtc { get; set; }
    }

    public sealed class XboxLiveTokenProvider
    {
        public const string XboxLiveRelyingParty = "http://xboxlive.com";
        public const string XboxAuthRelyingParty = "http://auth.xboxlive.com";
        public const string XboxAuthSiteName = "user.auth.xboxlive.com";

        private const string SandboxRetail = "RETAIL";
        private const double DefaultXstsLifetimeSeconds = 3600;
        private static readonly TimeSpan ExpirySkew = TimeSpan.FromMinutes(5);

        private readonly IHttpClient _http;
        private readonly Action<MicrosoftAccount> _onRefreshTokenRotated;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private string _cachedAccountId;
        private XboxLiveTokenInfo _cachedToken;

        public XboxLiveTokenProvider(IHttpClient http, Action<MicrosoftAccount> onRefreshTokenRotated = null)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
            _onRefreshTokenRotated = onRefreshTokenRotated;
        }

        public async Task<XboxLiveTokenInfo> GetTokenAsync(MicrosoftAccount account, CancellationToken cancellationToken)
        {
            if (account == null || string.IsNullOrWhiteSpace(account.RefreshToken))
            {
                throw new MultiplayerException(MultiplayerError.AuthenticationRequired, L.Multiplayer.AuthenticationRequired);
            }

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_cachedToken != null &&
                    string.Equals(_cachedAccountId, account.Id, StringComparison.Ordinal) &&
                    DateTime.UtcNow < _cachedToken.ExpiresAtUtc.Subtract(ExpirySkew))
                {
                    return _cachedToken;
                }

                JNode tokenResponse = await ExchangeOAuthTokenAsync(account, cancellationToken).ConfigureAwait(false);
                string accessToken = AuthErrors.Str(tokenResponse["access_token"]);
                if (string.IsNullOrWhiteSpace(accessToken))
                {
                    throw new MultiplayerException(MultiplayerError.AuthenticationRequired, L.Multiplayer.AuthenticationRequired);
                }

                JNode xbl = await PostJsonAsync(MicrosoftAuth.XblUrl, BuildXblBody(accessToken), cancellationToken).ConfigureAwait(false);
                string userToken = AuthErrors.Str(xbl["Token"]);
                string userHash = FirstXuiValue(xbl, "uhs");
                if (string.IsNullOrWhiteSpace(userToken) || string.IsNullOrWhiteSpace(userHash))
                {
                    throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.InvalidResponse);
                }

                JNode xsts = await PostJsonAsync(MicrosoftAuth.XstsUrl, BuildXstsBody(userToken), cancellationToken).ConfigureAwait(false);
                string xstsToken = AuthErrors.Str(xsts["Token"]);
                string xstsHash = FirstXuiValue(xsts, "uhs") ?? userHash;
                string xuid = FirstXuiValue(xsts, "xid") ?? account.Xuid;
                if (string.IsNullOrWhiteSpace(xstsToken) || string.IsNullOrWhiteSpace(xstsHash))
                {
                    throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.InvalidResponse);
                }

                MultiplayerProtocol.ValidateXuid(xuid);
                var info = new XboxLiveTokenInfo
                {
                    UserHash = xstsHash,
                    XstsToken = xstsToken,
                    Xuid = xuid,
                    ExpiresAtUtc = ReadExpiration(xsts),
                };
                _cachedAccountId = account.Id;
                _cachedToken = info;
                return info;
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<JNode> ExchangeOAuthTokenAsync(MicrosoftAccount account, CancellationToken cancellationToken)
        {
            var form = new Dictionary<string, string>
            {
                { "grant_type", "refresh_token" },
                { "client_id", AccountService.MicrosoftClientId },
                { "refresh_token", account.RefreshToken },
                { "scope", MicrosoftAuth.Scope },
            };

            try
            {
                JNode token = await _http.PostFormAsync(MicrosoftAuth.TokenUrl, form, null, cancellationToken).ConfigureAwait(false);
                string rotated = AuthErrors.Str(token["refresh_token"]);
                if (!string.IsNullOrEmpty(rotated) && !string.Equals(rotated, account.RefreshToken, StringComparison.Ordinal))
                {
                    account.RefreshToken = rotated;
                    if (_onRefreshTokenRotated != null)
                    {
                        try
                        {
                            _onRefreshTokenRotated(account);
                        }
                        catch
                        {
                        }
                    }
                }

                return token;
            }
            catch (HttpStatusException ex)
            {
                throw MapHttpError(ex);
            }
            catch (HttpRequestException ex)
            {
                throw new MultiplayerException(MultiplayerError.RequestFailed, L.Multiplayer.RequestFailed, ex);
            }
        }

        private async Task<JNode> PostJsonAsync(string url, JNode body, CancellationToken cancellationToken)
        {
            try
            {
                return await _http.PostJsonAsync(url, body, null, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpStatusException ex)
            {
                throw MapHttpError(ex);
            }
            catch (HttpRequestException ex)
            {
                throw new MultiplayerException(MultiplayerError.RequestFailed, L.Multiplayer.RequestFailed, ex);
            }
        }

        private static MultiplayerException MapHttpError(HttpStatusException ex)
        {
            if (ex.Status == 401 || ex.Status == 403 || string.Equals(AuthErrors.OAuthError(ex.Body), "invalid_grant", StringComparison.Ordinal))
            {
                return new MultiplayerException(MultiplayerError.AuthenticationRequired, L.Multiplayer.AuthenticationRequired, ex);
            }

            return new MultiplayerException(MultiplayerError.RequestFailed, L.Multiplayer.RequestFailed, ex);
        }

        private static JNode BuildXblBody(string accessToken)
        {
            var props = JNode.CreateObject();
            props["AuthMethod"] = JNode.CreateString("RPS");
            props["SiteName"] = JNode.CreateString(XboxAuthSiteName);
            props["RpsTicket"] = JNode.CreateString("d=" + accessToken);
            var body = JNode.CreateObject();
            body["Properties"] = props;
            body["RelyingParty"] = JNode.CreateString(XboxAuthRelyingParty);
            body["TokenType"] = JNode.CreateString("JWT");
            return body;
        }

        private static JNode BuildXstsBody(string userToken)
        {
            var userTokens = JNode.CreateArray();
            userTokens.Add(JNode.CreateString(userToken));
            var props = JNode.CreateObject();
            props["SandboxId"] = JNode.CreateString(SandboxRetail);
            props["UserTokens"] = userTokens;
            var body = JNode.CreateObject();
            body["Properties"] = props;
            body["RelyingParty"] = JNode.CreateString(XboxLiveRelyingParty);
            body["TokenType"] = JNode.CreateString("JWT");
            return body;
        }

        private static DateTime ReadExpiration(JNode xsts)
        {
            string text = MultiplayerProtocol.String(xsts == null ? null : xsts["Expiration"]);
            DateTime parsed;
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
            {
                return parsed.ToUniversalTime();
            }

            return DateTime.UtcNow.AddSeconds(DefaultXstsLifetimeSeconds);
        }

        private static string FirstXuiValue(JNode response, string key)
        {
            JNode claims = response == null ? null : response["DisplayClaims"];
            JNode xui = claims == null ? null : claims["xui"];
            if (xui == null || xui.Type != JNodeType.Array || xui.Count == 0)
            {
                return null;
            }

            return MultiplayerProtocol.String(xui.Get(0)[key]);
        }
    }
}
