using System;
using System.IO;
using System.Net.Http;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Accounts
{
    internal static class AuthErrors
    {
        // 网络层失败（连不上 / 超时 / 被对端断开），区别于服务器明确拒绝
        public static bool IsNetworkError(Exception ex)
        {
            if (ex is HttpStatusException)
            {
                return false;
            }

            return ex is HttpRequestException || ex is TimeoutException || ex is IOException
                || ex is System.Net.WebException || ex is System.Net.Sockets.SocketException;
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
