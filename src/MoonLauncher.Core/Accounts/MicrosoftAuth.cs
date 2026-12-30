using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Accounts
{
    public sealed class MicrosoftAuth
    {
        public const string DeviceCodeUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/devicecode";
        public const string TokenUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token";
        public const string XblUrl = "https://user.auth.xboxlive.com/user/authenticate";
        public const string XstsUrl = "https://xsts.auth.xboxlive.com/xsts/authorize";
        public const string McLoginUrl = "https://api.minecraftservices.com/authentication/login_with_xbox";
        public const string EntitlementsUrl = "https://api.minecraftservices.com/entitlements/mcstore";
        public const string ProfileUrl = "https://api.minecraftservices.com/minecraft/profile";

        public const string Scope = "XboxLive.signin offline_access";
        public const string DeviceGrantType = "urn:ietf:params:oauth:grant-type:device_code";

        private const double DefaultMcTokenLifetimeSeconds = 86400;
        private const int MaxNetworkAttempts = 3;

        private readonly IHttpClient _http;

        public MicrosoftAuth(IHttpClient http)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
        }

        public async Task<DeviceCode> BeginAsync(string clientId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(clientId))
            {
                throw new AccountAuthException(L.Accounts.Microsoft.ClientIdMissing);
            }

            clientId = clientId.Trim();
            var form = new Dictionary<string, string>
            {
                { "client_id", clientId },
                { "scope", Scope },
            };

            JNode response = await PostForm(DeviceCodeUrl, form, MapBeginError, cancellationToken).ConfigureAwait(false);
            var code = new DeviceCode
            {
                Code = AuthErrors.Str(response["device_code"]),
                UserCode = AuthErrors.Str(response["user_code"]),
                VerificationUri = AuthErrors.Str(response["verification_uri"]) ?? "https://www.microsoft.com/link",
                Message = AuthErrors.Str(response["message"]),
                IntervalSeconds = (int)Number(response["interval"], 5),
                ClientId = clientId,
            };
            code.ExpiresAtUtc = DateTime.UtcNow.AddSeconds(Math.Max(30, Number(response["expires_in"], 900)));
            if (string.IsNullOrEmpty(code.Code) || string.IsNullOrEmpty(code.UserCode))
            {
                throw new AccountAuthException(L.Accounts.Microsoft.BadResponse);
            }

            Log.Info("microsoft login: device code issued, waiting for user confirmation");
            return code;
        }

        public async Task<MicrosoftAccount> CompleteAsync(DeviceCode code, IProgress<string> status, CancellationToken cancellationToken)
        {
            if (code == null)
            {
                throw new ArgumentNullException("code");
            }

            int interval = Math.Max(0, code.IntervalSeconds);
            if (status != null)
            {
                status.Report(L.Accounts.Microsoft.WaitingUser);
            }

            JNode token = null;
            var form = new Dictionary<string, string>
            {
                { "grant_type", DeviceGrantType },
                { "client_id", code.ClientId },
                { "device_code", code.Code },
            };

            while (token == null)
            {
                await Task.Delay(TimeSpan.FromSeconds(interval), cancellationToken).ConfigureAwait(false);
                if (DateTime.UtcNow >= code.ExpiresAtUtc)
                {
                    throw new AccountAuthException(L.Accounts.Microsoft.Expired);
                }

                try
                {
                    token = await SendWithRetryAsync(
                        () => _http.PostFormAsync(TokenUrl, form, null, cancellationToken),
                        cancellationToken).ConfigureAwait(false);
                }
                catch (HttpStatusException ex)
                {
                    switch (AuthErrors.OAuthError(ex.Body))
                    {
                        case "authorization_pending":
                            continue;
                        case "slow_down":
                            interval += 5;
                            continue;
                        case "expired_token":
                        case "code_expired":
                            throw new AccountAuthException(L.Accounts.Microsoft.Expired, false, ex);
                        case "authorization_declined":
                        case "access_denied":
                            throw new AccountAuthException(L.Accounts.Microsoft.Declined, false, ex);
                        default:
                            if (ex.Status == 408 || ex.Status == 429 || (ex.Status >= 500 && ex.Status < 600))
                            {
                                interval = Math.Min(interval + 5, 30);
                                continue;
                            }

                            throw new AccountAuthException(
                                string.Format(L.Accounts.Microsoft.RequestFailed, AuthErrors.ErrorText(ex.Body) ?? ("HTTP " + ex.Status)), false, ex);
                    }
                }
            }

            return await FinishLogin(token, code.ClientId, status, cancellationToken).ConfigureAwait(false);
        }

        public Task RefreshAsync(MicrosoftAccount account, string clientId, CancellationToken cancellationToken)
        {
            return RefreshAsync(account, clientId, cancellationToken, null);
        }

        public async Task RefreshAsync(MicrosoftAccount account, string clientId, CancellationToken cancellationToken, Action<string> onRefreshTokenRotated)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            if (string.IsNullOrEmpty(account.RefreshToken))
            {
                throw new AccountAuthException(L.Accounts.Microsoft.Relogin, true);
            }

            if (string.IsNullOrWhiteSpace(clientId))
            {
                throw new AccountAuthException(L.Accounts.Microsoft.ClientIdMissing);
            }

            var form = new Dictionary<string, string>
            {
                { "grant_type", "refresh_token" },
                { "client_id", clientId.Trim() },
                { "refresh_token", account.RefreshToken },
                { "scope", Scope },
            };

            JNode token;
            try
            {
                token = await SendWithRetryAsync(
                    () => _http.PostFormAsync(TokenUrl, form, null, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (HttpStatusException ex)
            {
                string error = AuthErrors.OAuthError(ex.Body);
                if (error == "invalid_grant" || error == "interaction_required")
                {
                    throw new AccountAuthException(L.Accounts.Microsoft.Relogin, true, ex);
                }

                throw new AccountAuthException(
                    string.Format(L.Accounts.Microsoft.RequestFailed, AuthErrors.ErrorText(ex.Body) ?? ("HTTP " + ex.Status)), false, ex);
            }

            string rotatedRefresh = AuthErrors.Str(token["refresh_token"]);
            if (!string.IsNullOrEmpty(rotatedRefresh) && !string.Equals(rotatedRefresh, account.RefreshToken, StringComparison.Ordinal))
            {
                account.RefreshToken = rotatedRefresh;
                if (onRefreshTokenRotated != null)
                {
                    onRefreshTokenRotated(rotatedRefresh);
                }
            }

            var next = new MicrosoftAccount
            {
                Id = account.Id,
                Xuid = account.Xuid,
                RefreshToken = string.IsNullOrEmpty(rotatedRefresh) ? account.RefreshToken : rotatedRefresh,
            };
            await FillAccount(next, AuthErrors.Str(token["access_token"]), null, cancellationToken).ConfigureAwait(false);

            account.UserName = next.UserName;
            account.Uuid = next.Uuid;
            account.AccessToken = next.AccessToken;
            account.RefreshToken = next.RefreshToken;
            account.XstsToken = next.XstsToken;
            account.XstsUhs = next.XstsUhs;
            account.Xuid = next.Xuid;
            account.ExpiresAtUtc = next.ExpiresAtUtc;
            Log.Info("microsoft account refreshed: " + account.UserName);
        }

        private async Task<MicrosoftAccount> FinishLogin(JNode token, string clientId, IProgress<string> status, CancellationToken cancellationToken)
        {
            string microsoftAccess = AuthErrors.Str(token["access_token"]);
            if (string.IsNullOrEmpty(microsoftAccess))
            {
                throw new AccountAuthException(L.Accounts.Microsoft.BadResponse);
            }

            var account = new MicrosoftAccount
            {
                RefreshToken = AuthErrors.Str(token["refresh_token"]),
            };
            await FillAccount(account, microsoftAccess, status, cancellationToken).ConfigureAwait(false);
            Log.Info("microsoft login succeeded: " + account.UserName);
            return account;
        }

        private async Task FillAccount(MicrosoftAccount account, string microsoftAccess, IProgress<string> status, CancellationToken cancellationToken)
        {
            if (status != null)
            {
                status.Report(L.Accounts.Microsoft.StageXbox);
            }

            JNode xblBody = JNode.CreateObject();
            JNode xblProps = JNode.CreateObject();
            xblProps["AuthMethod"] = JNode.CreateString("RPS");
            xblProps["SiteName"] = JNode.CreateString("user.auth.xboxlive.com");
            xblProps["RpsTicket"] = JNode.CreateString("d=" + microsoftAccess);
            xblBody["Properties"] = xblProps;
            xblBody["RelyingParty"] = JNode.CreateString("http://auth.xboxlive.com");
            xblBody["TokenType"] = JNode.CreateString("JWT");

            JNode xbl = await PostJson(XblUrl, xblBody, cancellationToken).ConfigureAwait(false);
            string xblToken = AuthErrors.Str(xbl["Token"]);
            string xblUhs = FirstXuiValue(xbl, "uhs");
            if (string.IsNullOrEmpty(xblToken) || string.IsNullOrEmpty(xblUhs))
            {
                throw new AccountAuthException(L.Accounts.Microsoft.BadResponse);
            }

            if (status != null)
            {
                status.Report(L.Accounts.Microsoft.StageXsts);
            }

            JNode xstsBody = JNode.CreateObject();
            JNode xstsProps = JNode.CreateObject();
            xstsProps["SandboxId"] = JNode.CreateString("RETAIL");
            JNode userTokens = JNode.CreateArray();
            userTokens.Add(JNode.CreateString(xblToken));
            xstsProps["UserTokens"] = userTokens;
            xstsBody["Properties"] = xstsProps;
            xstsBody["RelyingParty"] = JNode.CreateString("rp://api.minecraftservices.com/");
            xstsBody["TokenType"] = JNode.CreateString("JWT");

            JNode xsts;
            try
            {
                xsts = await _http.PostJsonAsync(XstsUrl, xstsBody, null, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpStatusException ex)
            {
                throw MapXstsError(ex);
            }
            catch (Exception ex) when (AuthErrors.IsNetworkError(ex))
            {
                throw new AccountAuthException(string.Format(L.Accounts.Microsoft.RequestFailed, ex.Message), false, ex);
            }

            string xstsToken = AuthErrors.Str(xsts["Token"]);
            if (string.IsNullOrEmpty(xstsToken))
            {
                throw new AccountAuthException(L.Accounts.Microsoft.BadResponse);
            }

            account.XstsToken = xstsToken;
            account.XstsUhs = FirstXuiValue(xsts, "uhs") ?? xblUhs;
            string xuid = FirstXuiValue(xsts, "xid");
            if (!string.IsNullOrEmpty(xuid))
            {
                account.Xuid = xuid;
            }

            if (status != null)
            {
                status.Report(L.Accounts.Microsoft.StageMinecraft);
            }

            JNode mcBody = JNode.CreateObject();
            mcBody["identityToken"] = JNode.CreateString("XBL3.0 x=" + account.XstsUhs + ";" + xstsToken);

            JNode mc = await PostJson(McLoginUrl, mcBody, cancellationToken).ConfigureAwait(false);
            string mcToken = AuthErrors.Str(mc["access_token"]);
            if (string.IsNullOrEmpty(mcToken))
            {
                throw new AccountAuthException(L.Accounts.Microsoft.BadResponse);
            }

            double lifetime = Number(mc["expires_in"], DefaultMcTokenLifetimeSeconds);

            JNode entitlements = await GetJson(EntitlementsUrl, mcToken, cancellationToken).ConfigureAwait(false);
            JNode items = entitlements == null ? null : entitlements["items"];
            if (items == null || items.Type != JNodeType.Array || items.Count == 0)
            {
                throw new AccountAuthException(L.Accounts.Microsoft.NotOwned);
            }

            JNode profile;
            try
            {
                profile = await _http.GetJsonAsync(ProfileUrl, BearerHeaders(mcToken), cancellationToken).ConfigureAwait(false);
            }
            catch (HttpStatusException ex) when (ex.Status == 404)
            {
                throw new AccountAuthException(L.Accounts.Microsoft.NotOwned, false, ex);
            }
            catch (HttpStatusException ex) when (ex.Status == 401 || ex.Status == 403)
            {
                throw new AccountAuthException(L.Accounts.Microsoft.Relogin, true, ex);
            }
            catch (HttpStatusException ex)
            {
                throw new AccountAuthException(
                    string.Format(L.Accounts.Microsoft.RequestFailed, AuthErrors.ErrorText(ex.Body) ?? ("HTTP " + ex.Status)), false, ex);
            }
            catch (Exception ex) when (AuthErrors.IsNetworkError(ex))
            {
                throw new AccountAuthException(string.Format(L.Accounts.Microsoft.RequestFailed, ex.Message), false, ex);
            }

            string id = AccountUuid.Flat(AuthErrors.Str(profile == null ? null : profile["id"]));
            string name = AuthErrors.Str(profile == null ? null : profile["name"]);
            if (id == null || id.Length != 32 || string.IsNullOrEmpty(name))
            {
                throw new AccountAuthException(L.Accounts.Microsoft.NotOwned);
            }

            account.UserName = name;
            account.Uuid = AccountUuid.Dashed(id);
            account.AccessToken = mcToken;
            account.ExpiresAtUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, lifetime));
        }

        private static AccountAuthException MapXstsError(HttpStatusException ex)
        {
            long xerr = 0;
            JNode body = ParseBody(ex.Body);
            JNode node = body == null ? null : body["XErr"];
            if (node != null && node.Type == JNodeType.Number)
            {
                xerr = (long)node.AsNumber();
            }

            switch (xerr)
            {
                case 2148916233:
                    return new AccountAuthException(L.Accounts.Microsoft.NoXboxProfile, false, ex);
                case 2148916235:
                    return new AccountAuthException(L.Accounts.Microsoft.RegionUnavailable, false, ex);
                case 2148916236:
                case 2148916237:
                    return new AccountAuthException(L.Accounts.Microsoft.AdultVerification, false, ex);
                case 2148916238:
                    return new AccountAuthException(L.Accounts.Microsoft.ChildAccount, false, ex);
                default:
                    string detail = xerr != 0 ? "XErr " + xerr.ToString() : "HTTP " + ex.Status;
                    return new AccountAuthException(string.Format(L.Accounts.Microsoft.XstsRejected, detail), false, ex);
            }
        }

        private AccountAuthException MapBeginError(HttpStatusException ex)
        {
            string error = AuthErrors.OAuthError(ex.Body);
            if (error == "invalid_client" || error == "unauthorized_client")
            {
                return new AccountAuthException(L.Accounts.Microsoft.ClientIdRejected, false, ex);
            }

            return new AccountAuthException(
                string.Format(L.Accounts.Microsoft.RequestFailed, AuthErrors.ErrorText(ex.Body) ?? ("HTTP " + ex.Status)), false, ex);
        }

        private static async Task<T> SendWithRetryAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
        {
            for (int attempt = 1; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return await action().ConfigureAwait(false);
                }
                catch (Exception ex) when (attempt < MaxNetworkAttempts && AuthErrors.IsNetworkError(ex))
                {
                    Log.Warn("microsoft auth network error, retrying (" + attempt + "/" + MaxNetworkAttempts + "): " + ex.Message);
                    await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (AuthErrors.IsNetworkError(ex))
                {
                    throw new AccountAuthException(
                        string.Format(L.Accounts.Microsoft.RequestFailed, AuthErrors.DescribeNetworkError(ex)), false, ex);
                }
            }
        }

        private async Task<JNode> PostForm(string url, Dictionary<string, string> form, Func<HttpStatusException, AccountAuthException> mapError, CancellationToken cancellationToken)
        {
            try
            {
                return await SendWithRetryAsync(
                    () => _http.PostFormAsync(url, form, null, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (HttpStatusException ex)
            {
                throw mapError(ex);
            }
        }

        private async Task<JNode> PostJson(string url, JNode body, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return await SendWithRetryAsync(
                    () => _http.PostJsonAsync(url, body, null, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (HttpStatusException ex)
            {
                throw new AccountAuthException(
                    string.Format(L.Accounts.Microsoft.RequestFailed, AuthErrors.ErrorText(ex.Body) ?? ("HTTP " + ex.Status)), false, ex);
            }
        }

        private async Task<JNode> GetJson(string url, string bearerToken, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return await SendWithRetryAsync(
                    () => _http.GetJsonAsync(url, BearerHeaders(bearerToken), cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (HttpStatusException ex)
            {
                throw new AccountAuthException(
                    string.Format(L.Accounts.Microsoft.RequestFailed, AuthErrors.ErrorText(ex.Body) ?? ("HTTP " + ex.Status)), false, ex);
            }
        }

        private static Dictionary<string, string> BearerHeaders(string token)
        {
            return new Dictionary<string, string> { { "Authorization", "Bearer " + token } };
        }

        private static string FirstXuiValue(JNode response, string key)
        {
            JNode claims = response == null ? null : response["DisplayClaims"];
            JNode xui = claims == null ? null : claims["xui"];
            if (xui == null || xui.Type != JNodeType.Array || xui.Count == 0)
            {
                return null;
            }

            return AuthErrors.Str(xui.Get(0)[key]);
        }

        private static double Number(JNode node, double fallback)
        {
            return node != null && node.Type == JNodeType.Number ? node.AsNumber() : fallback;
        }

        private static JNode ParseBody(string body)
        {
            try
            {
                return string.IsNullOrWhiteSpace(body) ? null : JNode.Parse(body);
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}
