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
    // 外置登录（Yggdrasil / authlib-injector 规范），如 LittleSkin、Blessing Skin 皮肤站。
    // 密码只用于本次 authenticate 请求，绝不落盘；存储的 accessToken 失效后提示重输密码。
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

        public async Task<YggdrasilAccount> LoginAsync(string baseUrl, string loginName, string password, CancellationToken cancellationToken)
        {
            baseUrl = NormalizeBaseUrl(baseUrl);
            loginName = (loginName ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(loginName) || string.IsNullOrEmpty(password))
            {
                throw new AccountAuthException(L.Accounts.Yggdrasil.EmptyInput);
            }

            string serverName = null;
            try
            {
                JNode meta = await _http.GetJsonAsync(baseUrl).ConfigureAwait(false);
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

            JNode response = await Post(baseUrl + "/authserver/authenticate", body, false).ConfigureAwait(false);
            string accessToken = AuthErrors.Str(response["accessToken"]);
            if (string.IsNullOrEmpty(accessToken))
            {
                throw new AccountAuthException(L.Accounts.Yggdrasil.LoginFailedUnexpected);
            }

            JNode selected = response["selectedProfile"];
            string id = AuthErrors.Str(selected == null ? null : selected["id"]);
            string name = AuthErrors.Str(selected == null ? null : selected["name"]);
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name))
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

        // /authserver/refresh 保活；403/401 表示令牌已失效，抛 NeedsRelogin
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

            JNode body = JNode.CreateObject();
            body["accessToken"] = JNode.CreateString(account.AccessToken);
            body["requestUser"] = JNode.CreateBool(true);
            if (!string.IsNullOrEmpty(account.ClientToken))
            {
                body["clientToken"] = JNode.CreateString(account.ClientToken);
            }

            JNode response = await Post(baseUrl + "/authserver/refresh", body, true).ConfigureAwait(false);
            string token = AuthErrors.Str(response["accessToken"]);
            if (!string.IsNullOrEmpty(token))
            {
                account.AccessToken = token;
            }

            JNode selected = response["selectedProfile"];
            string id = AuthErrors.Str(selected == null ? null : selected["id"]);
            if (!string.IsNullOrEmpty(id))
            {
                account.Uuid = AccountUuid.Dashed(id);
                account.UserName = AuthErrors.Str(selected["name"]) ?? account.UserName;
            }

            Log.Info("yggdrasil token refreshed: " + account.UserName);
        }

        private async Task<JNode> Post(string url, JNode body, bool relogin)
        {
            try
            {
                return await _http.PostJsonAsync(url, body, null).ConfigureAwait(false);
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

        private static string NormalizeBaseUrl(string baseUrl)
        {
            if (string.IsNullOrEmpty(baseUrl))
            {
                return null;
            }

            return baseUrl.Trim().TrimEnd('/');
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
