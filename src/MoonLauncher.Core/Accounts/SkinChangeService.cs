using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Accounts
{
    public sealed class CapeInfo
    {
        public string Id { get; set; }

        public string Alias { get; set; }

        public string Url { get; set; }

        public bool IsActive { get; set; }
    }

    public sealed class SkinUploadResult
    {
        public SkinTextureInfo Skin { get; set; }
    }

    public sealed class SkinChangeService
    {
        private const string MicrosoftProfileUrl = "https://api.minecraftservices.com/minecraft/profile";
        private const string MicrosoftSkinUrl = "https://api.minecraftservices.com/minecraft/profile/skins";
        private const string MicrosoftCapeUrl = "https://api.minecraftservices.com/minecraft/profile/capes/active";

        private readonly IHttpClient _http;

        public SkinChangeService(IHttpClient http)
        {
            _http = http ?? throw new ArgumentNullException("http");
        }

        public static byte[] NormalizeUpload(byte[] bgra, int width, int height, int stride, out bool isSlim)
        {
            byte[] normalized = SkinNormalizer.Normalize(bgra, width, height, stride);
            if (normalized == null)
            {
                isSlim = false;
                return null;
            }

            isSlim = AvatarComposer.DetectSlim(normalized, 64, 64, 64 * 4);
            return normalized;
        }

        public async Task<SkinUploadResult> UploadPickedFileAsync(IAccount account, string path, ISkinImageDecoder decoder, CancellationToken cancellationToken)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentNullException("path");
            }

            byte[] source = File.ReadAllBytes(path);
            SkinUploadData data = await decoder.DecodeForUploadAsync(source).ConfigureAwait(false);
            if (data == null || data.PngBytes == null || data.PngBytes.Length == 0)
            {
                throw new InvalidDataException(L.AccountsUi.SkinUploadInvalid);
            }

            switch (account.Kind)
            {
                case AccountKind.Microsoft:
                    var microsoft = account as MicrosoftAccount;
                    if (microsoft == null || string.IsNullOrEmpty(microsoft.AccessToken) || microsoft.NeedsRefresh)
                    {
                        throw new InvalidOperationException(L.AccountsUi.SkinUploadNeedsLogin);
                    }

                    return await UploadMicrosoftSkinAsync(microsoft.AccessToken, data.PngBytes, data.IsSlim, cancellationToken).ConfigureAwait(false);
                case AccountKind.Yggdrasil:
                    var yggdrasil = account as YggdrasilAccount;
                    if (yggdrasil == null || string.IsNullOrEmpty(yggdrasil.BaseUrl) || string.IsNullOrEmpty(yggdrasil.AccessToken))
                    {
                        throw new InvalidOperationException(L.AccountsUi.SkinUploadNeedsLogin);
                    }

                    return await UploadYggdrasilSkinAsync(yggdrasil.BaseUrl, yggdrasil.Uuid, yggdrasil.AccessToken, data.PngBytes, data.IsSlim, cancellationToken).ConfigureAwait(false);
                default:
                    throw new InvalidOperationException(L.AccountsUi.SkinChangeUnsupported);
            }
        }

        public async Task<SkinUploadResult> UploadMicrosoftSkinAsync(string accessToken, byte[] pngBytes, bool isSlim, CancellationToken cancellationToken)
        {
            IHttpRawClient raw = RequireRawClient();
            byte[] body = BuildMultipart(new Dictionary<string, string> { { "variant", isSlim ? "slim" : "classic" } }, "file", "skin.png", pngBytes, out string contentType);
            JNode response = await raw.SendRawAsync(
                "POST",
                MicrosoftSkinUrl,
                contentType,
                body,
                new Dictionary<string, string> { { "Authorization", "Bearer " + accessToken } },
                cancellationToken).ConfigureAwait(false);
            return new SkinUploadResult { Skin = AvatarService.ReadActiveSkinInfo(response) };
        }

        public async Task<SkinUploadResult> UploadYggdrasilSkinAsync(string baseUrl, string uuid, string accessToken, byte[] pngBytes, bool isSlim, CancellationToken cancellationToken)
        {
            IHttpRawClient raw = RequireRawClient();
            byte[] body = BuildMultipart(new Dictionary<string, string> { { "model", isSlim ? "slim" : string.Empty } }, "file", "skin.png", pngBytes, out string contentType);
            string url = baseUrl.TrimEnd('/') + "/api/user/profile/" + AccountUuid.Flat(uuid) + "/skin";
            await raw.SendRawAsync(
                "PUT",
                url,
                contentType,
                body,
                new Dictionary<string, string> { { "Authorization", "Bearer " + accessToken } },
                cancellationToken).ConfigureAwait(false);
            return new SkinUploadResult { Skin = new SkinTextureInfo { SkinUrl = null, IsSlim = isSlim } };
        }

        public async Task<IList<CapeInfo>> ListMicrosoftCapesAsync(string accessToken, CancellationToken cancellationToken)
        {
            IHttpRawClient raw = RequireRawClient();
            JNode profile = await raw.SendRawAsync(
                "GET",
                MicrosoftProfileUrl,
                null,
                null,
                new Dictionary<string, string> { { "Authorization", "Bearer " + accessToken } },
                cancellationToken).ConfigureAwait(false);
            JNode capes = profile == null ? null : profile["capes"];
            var result = new List<CapeInfo>();
            if (capes != null && capes.Type == JNodeType.Array)
            {
                for (int i = 0; i < capes.Count; i++)
                {
                    JNode cape = capes.Get(i);
                    string id = JsonFields.String(cape, "id");
                    if (!string.IsNullOrEmpty(id))
                    {
                        result.Add(new CapeInfo
                        {
                            Id = id,
                            Alias = JsonFields.String(cape, "alias") ?? string.Empty,
                            Url = JsonFields.String(cape, "url"),
                            IsActive = string.Equals(JsonFields.String(cape, "state"), "ACTIVE", StringComparison.OrdinalIgnoreCase),
                        });
                    }
                }
            }

            return result;
        }

        public async Task SetMicrosoftCapeAsync(string accessToken, string capeId, CancellationToken cancellationToken)
        {
            IHttpRawClient raw = RequireRawClient();
            byte[] body = null;
            if (!string.IsNullOrEmpty(capeId))
            {
                var json = JNode.CreateObject();
                json["capeId"] = JNode.CreateString(capeId);
                body = Encoding.UTF8.GetBytes(json.Serialize());
            }

            await raw.SendRawAsync(
                string.IsNullOrEmpty(capeId) ? "DELETE" : "PUT",
                MicrosoftCapeUrl,
                "application/json",
                body,
                new Dictionary<string, string> { { "Authorization", "Bearer " + accessToken } },
                cancellationToken).ConfigureAwait(false);
        }

        private IHttpRawClient RequireRawClient()
        {
            var raw = _http as IHttpRawClient;
            if (raw == null)
            {
                throw new InvalidOperationException(L.AccountsUi.SkinChangeUnsupported);
            }

            return raw;
        }

        private static byte[] BuildMultipart(Dictionary<string, string> fields, string fileField, string fileName, byte[] fileBytes, out string contentType)
        {
            string boundary = "----MoonLauncherSkin" + Guid.NewGuid().ToString("N");
            contentType = "multipart/form-data; boundary=" + boundary;
            var body = new List<byte>();
            foreach (var pair in fields)
            {
                AppendText(body, "--" + boundary + "\r\nContent-Disposition: form-data; name=\"" + pair.Key + "\"\r\n\r\n" + pair.Value + "\r\n");
            }

            AppendText(body, "--" + boundary + "\r\nContent-Disposition: form-data; name=\"" + fileField + "\"; filename=\"" + fileName + "\"\r\nContent-Type: image/png\r\n\r\n");
            body.AddRange(fileBytes ?? new byte[0]);
            AppendText(body, "\r\n--" + boundary + "--\r\n");
            return body.ToArray();
        }

        private static void AppendText(List<byte> body, string text)
        {
            body.AddRange(Encoding.UTF8.GetBytes(text));
        }
    }
}
