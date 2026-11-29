using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Updates
{
    public static class UpdateErrorMessage
    {
        public static string Describe(Exception error)
        {
            if (error == null)
            {
                return L.Updates.ApplyFailed;
            }

            List<Exception> chain = Chain(error);
            Exception denied = FirstOf<UnauthorizedAccessException>(chain);
            if (denied != null)
            {
                return Join(L.Updates.AccessDenied, denied.Message);
            }

            Exception network = FirstOf<HttpRequestException>(chain);
            if (network != null)
            {
                return Join(L.Updates.NetworkFailed, network.Message);
            }

            // 外层 InvalidDataException 常是 DownloadValidationFailed 兜底包装，最深的内层才带 hash/size 等具体原因
            Exception invalidData = LastOf<InvalidDataException>(chain);
            if (invalidData != null)
            {
                return Join(invalidData.Message, DeepestInnerMessage(invalidData));
            }

            Exception io = FirstOf<IOException>(chain);
            if (io != null)
            {
                return Join(L.Updates.StagingFailed, io.Message);
            }

            return Join(L.Updates.ApplyFailed, error.Message);
        }

        private static string Join(string summary, string detail)
        {
            if (string.IsNullOrEmpty(detail) || string.Equals(detail, summary, StringComparison.Ordinal))
            {
                return summary;
            }

            return string.Format(L.Updates.FailedWithDetail, summary, detail);
        }

        private static List<Exception> Chain(Exception error)
        {
            var chain = new List<Exception>();
            for (Exception current = error; current != null; current = current.InnerException)
            {
                chain.Add(current);
            }

            return chain;
        }

        private static Exception FirstOf<T>(List<Exception> chain) where T : Exception
        {
            for (int i = 0; i < chain.Count; i++)
            {
                if (chain[i] is T)
                {
                    return chain[i];
                }
            }

            return null;
        }

        private static Exception LastOf<T>(List<Exception> chain) where T : Exception
        {
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                if (chain[i] is T)
                {
                    return chain[i];
                }
            }

            return null;
        }

        private static string DeepestInnerMessage(Exception error)
        {
            string message = null;
            for (Exception current = error.InnerException; current != null; current = current.InnerException)
            {
                if (!string.IsNullOrEmpty(current.Message))
                {
                    message = current.Message;
                }
            }

            return message;
        }
    }
}
