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
    public sealed class YggdrasilAuth
    {
        private readonly IHttpClient _http;

        public YggdrasilAuth(IHttpClient http)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
        }

        public bool AllowInsecureHttp { get; set; }

        public async Task<YggdrasilAccount> LoginAsync(string baseUrl, string loginName, string password, CancellationToken cancellationToken)
        {
            baseUrl = NormalizeBaseUrl(baseUrl);
            loginName = (loginName ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(loginName) || string.IsNullOrEmpty(password))
            {
                throw new AccountAuthException(L.Accounts.Yggdrasil.EmptyInput);
            }

            ValidateTransportSecurity(baseUrl);

            string serverName = null;
            try
            {
                JNode meta = await _http.GetJsonAsync(baseUrl, cancellationToken).ConfigureAwait(false);
                JNode metaNode = meta == null ? null : meta["meta"];
                serverName = AuthErrors.Str(metaNode == null ? null : metaNode["serverName"]);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException && cancellationToken.IsCancellationRequested))
            {
                Log.Warn("yggdrasil metadata fetch failed, falling back to host name: " + ex.Message);
            }

            if (string.IsNullOrWhiteSpace(serverName))
            {
                serverName = HostOf(baseUrl);
            }

            string clientToken = Guid.NewGuid().ToString("N");
            JNode body = JNode.CreateObject();
            JNode agent = JNode.CreateObject();
            agent["name"] = JNode.CreateString("Minecraft");
            agent["version"] = JNode.CreateNumber(1);
            body["agent"] = agent;
            body["username"] = JNode.CreateString(loginName);
            body["password"] = JNode.CreateString(password);
            body["clientToken"] = JNode.CreateString(clientToken);
            body["requestUser"] = JNode.CreateBool(true);

            JNode response = await Post(baseUrl + "/authserver/authenticate", body, false, cancellationToken).ConfigureAwait(false);
            string accessToken = AuthErrors.Str(response["accessToken"]);
            if (string.IsNullOrEmpty(accessToken))
            {
                throw new AccountAuthException(L.Accounts.Yggdrasil.LoginFailedUnexpected);
            }

            JNode selected = response["selectedProfile"];
            string id = AuthErrors.Str(selected == null ? null : selected["id"]);
            string name = AuthErrors.Str(selected == null ? null : selected["name"]);
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name) || !AccountUuid.IsValid(id))
            {
                throw new AccountAuthException(L.Accounts.Yggdrasil.NoProfile);
            }

            return new YggdrasilAccount
            {
                UserName = name,
                Uuid = AccountUuid.Dashed(id),
                AccessToken = accessToken,
                ClientToken = AuthErrors.Str(response["clientToken"]) ?? clientToken,
                BaseUrl = baseUrl,
                ServerName = serverName,
            };
        }

        public async Task RefreshAsync(YggdrasilAccount account, CancellationToken cancellationToken)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            string baseUrl = NormalizeBaseUrl(account.BaseUrl);
            if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(account.AccessToken))
            {
                throw new AccountAuthException(L.Accounts.Yggdrasil.Relogin, true);
            }

            ValidateTransportSecurity(baseUrl);

            JNode body = JNode.CreateObject();
            body["accessToken"] = JNode.CreateString(account.AccessToken);
            body["requestUser"] = JNode.CreateBool(true);
            if (!string.IsNullOrEmpty(account.ClientToken))
            {
                body["clientToken"] = JNode.CreateString(account.ClientToken);
            }

            JNode response = await Post(baseUrl + "/authserver/refresh", body, true, cancellationToken).ConfigureAwait(false);
            string token = AuthErrors.Str(response["accessToken"]);
            if (!string.IsNullOrEmpty(token))
            {
                account.AccessToken = token;
            }

            JNode selected = response["selectedProfile"];
            string id = AuthErrors.Str(selected == null ? null : selected["id"]);
            if (!string.IsNullOrEmpty(id))
            {
                if (!AccountUuid.IsValid(id))
                {
                    throw new AccountAuthException(L.Accounts.Yggdrasil.Relogin, true);
                }

                account.Uuid = AccountUuid.Dashed(id);
                account.UserName = AuthErrors.Str(selected["name"]) ?? account.UserName;
            }

            Log.Info("yggdrasil token refreshed: " + account.UserName);
        }

        private async Task<JNode> Post(string url, JNode body, bool relogin, CancellationToken cancellationToken)
        {
            try
            {
                return await _http.PostJsonAsync(url, body, null, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpStatusException ex) when (ex.Status >= 400 && ex.Status < 500)
            {
                if (relogin && (ex.Status == 401 || ex.Status == 403))
                {
                    throw new AccountAuthException(L.Accounts.Yggdrasil.Relogin, true, ex);
                }

                string text = AuthErrors.ErrorText(ex.Body);
                throw new AccountAuthException(
                    string.Format(L.Accounts.Yggdrasil.LoginFailed, text ?? ("HTTP " + ex.Status)), false, ex);
            }
            catch (HttpStatusException ex)
            {
                throw new AccountAuthException(
                    string.Format(L.Accounts.Yggdrasil.LoginFailed, "HTTP " + ex.Status), false, ex);
            }
            catch (Exception ex) when (AuthErrors.IsNetworkError(ex))
            {
                throw new AccountAuthException(string.Format(L.Accounts.Yggdrasil.LoginFailed, ex.Message), false, ex);
            }
        }

        private void ValidateTransportSecurity(string baseUrl)
        {
            Uri uri;
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out uri))
            {
                throw new AccountAuthException(L.Accounts.Yggdrasil.HttpsRequired, true);
            }

            if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                && (AllowInsecureHttp || uri.IsLoopback))
            {
                return;
            }

            throw new AccountAuthException(L.Accounts.Yggdrasil.HttpsRequired, true);
        }

        private static string NormalizeBaseUrl(string baseUrl)
        {
            if (string.IsNullOrEmpty(baseUrl))
            {
                return null;
            }

            string trimmed = baseUrl.Trim().TrimEnd('/');
            if (trimmed.Length == 0)
            {
                return null;
            }

            if (trimmed.IndexOf("://", StringComparison.Ordinal) < 0)
            {
                trimmed = "https://" + trimmed;
            }

            return trimmed;
        }

        private static string HostOf(string url)
        {
            try
            {
                return new Uri(url).Host;
            }
            catch (UriFormatException)
            {
                return url;
            }
        }
    }
}
