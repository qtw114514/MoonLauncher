using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Accounts
{
    internal static class AuthErrors
    {
        public static bool IsNetworkError(Exception ex)
        {
            if (ex is HttpStatusException)
            {
                return false;
            }

            return ex is HttpRequestException || ex is TimeoutException || ex is IOException
                || ex is WebException || ex is SocketException;
        }

        public static string DescribeNetworkError(Exception ex)
        {
            for (Exception current = ex; current != null; current = current.InnerException)
            {
                if (current is AuthenticationException)
                {
                    return L.Accounts.Microsoft.SslCertificateError;
                }

                var socket = current as SocketException;
                if (socket != null && socket.SocketErrorCode == SocketError.ConnectionRefused)
                {
                    return L.Accounts.Microsoft.ProxyConnectionError;
                }

                if (current is TimeoutException)
                {
                    return L.Accounts.Microsoft.TimeoutError;
                }

                var web = current as WebException;
                if (web != null && web.Status == WebExceptionStatus.Timeout)
                {
                    return L.Accounts.Microsoft.TimeoutError;
                }

                string message = current.Message ?? string.Empty;
                if (message.IndexOf("certificate", StringComparison.OrdinalIgnoreCase) >= 0
                    || message.IndexOf("证书", StringComparison.Ordinal) >= 0)
                {
                    return L.Accounts.Microsoft.SslCertificateError;
                }

                if (web != null && (web.Status == WebExceptionStatus.ConnectFailure || web.Status == WebExceptionStatus.ProxyNameResolutionFailure))
                {
                    return L.Accounts.Microsoft.ProxyConnectionError;
                }
            }

            return L.Accounts.Microsoft.SslHandshakeError;
        }

        // 从错误响应里挑一句能给人看的消息
        public static string ErrorText(string body)
        {
            JNode node = TryParse(body);
            if (node == null)
            {
                return null;
            }

            foreach (string key in new[] { "errorMessage", "error_description", "developerMessage", "message", "error" })
            {
                JNode value = node[key];
                if (value != null && value.Type == JNodeType.String && !string.IsNullOrWhiteSpace(value.AsString()))
                {
                    return value.AsString().Trim();
                }
            }

            return null;
        }

        public static string OAuthError(string body)
        {
            JNode node = TryParse(body);
            JNode error = node == null ? null : node["error"];
            return error != null && error.Type == JNodeType.String ? error.AsString() : null;
        }

        public static string Str(JNode node)
        {
            return node != null && node.Type == JNodeType.String ? node.AsString() : null;
        }

        private static JNode TryParse(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return null;
            }

            try
            {
                return JNode.Parse(body);
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}
