using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Accounts
{
    public sealed class AvatarService : IAvatarService
    {
        private const string MojangProfileUrl = "https://sessionserver.mojang.com/session/minecraft/profile/";
        private const string MinecraftProfileUrl = "https://api.minecraftservices.com/minecraft/profile";
        private static readonly TimeSpan CacheFreshFor = TimeSpan.FromHours(24);
        private static readonly TimeSpan ProfileTimeout = TimeSpan.FromSeconds(30);

        private readonly IHttpClient _http;
        private readonly string _cacheDirectory;

        public AvatarService(IHttpClient http, string cacheDirectory = null)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
            _cacheDirectory = cacheDirectory;
        }

        public event Action<IAccount> Changed;

        public async Task<byte[]> GetAvatarAsync(IAccount account, CancellationToken cancellationToken)
        {
            var offline = account as OfflineAccount;
            if (offline != null && !string.IsNullOrEmpty(offline.CustomSkinPath))
            {
                try
                {
                    byte[] customSkin = File.ReadAllBytes(offline.CustomSkinPath);
                    if (IsValidSkinPng(customSkin))
                    {
                        return customSkin;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("offline custom skin read failed: " + ex.Message);
                }
            }

            string cachedSkinPath = CachePath(account, ".skin.png");
            string cachedAvatarPath = CachePath(account, ".avatar.png");
            byte[] fresh = ReadFresh(cachedSkinPath) ?? ReadFresh(cachedAvatarPath);
            if (fresh != null)
            {
                return fresh;
            }

            string profileUrl = GetProfileUrl(account);
            if (profileUrl == null)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                SkinTextureInfo info = await FetchSkinInfoAsync(account, profileUrl, cancellationToken).ConfigureAwait(false);
                if (info != null && IsAllowedSkinUrl(info.SkinUrl))
                {
                    byte[] skin = await _http.GetBytesAsync(info.SkinUrl, cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (skin != null && skin.Length <= MaxSkinBytes && IsValidSkinPng(skin))
                    {
                        TryWrite(cachedSkinPath, skin);
                        TryWriteMetadata(CachePath(account, ".skin.json"), info);
                        return skin;
                    }

                    if (skin != null && skin.Length > MaxSkinBytes)
                    {
                        Log.Warn("avatar skin exceeds size limit: " + skin.Length);
                    }
                    else
                    {
                        Log.Warn("ignore invalid skin image for " + account.Kind);
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn("avatar fetch failed for " + account.Kind + ": " + ex.Message);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return TryRead(cachedSkinPath) ?? TryRead(cachedAvatarPath);
        }

        public const int MaxSkinBytes = 5 * 1024 * 1024;

        internal static bool IsAllowedSkinUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return false;
            }

            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                return false;
            }

            if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                && (uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase));
        }

        public async Task<SkinTextureInfo> GetSkinInfoAsync(IAccount account, CancellationToken cancellationToken)
        {
            if (account == null)
            {
                return null;
            }

            string metadataPath = CachePath(account, ".skin.json");
            SkinTextureInfo cached = ReadMetadata(metadataPath);
            if (cached != null && !string.IsNullOrEmpty(cached.SkinUrl)
                && File.Exists(CachePath(account, ".skin.png"))
                && DateTime.UtcNow - File.GetLastWriteTimeUtc(CachePath(account, ".skin.png")) < CacheFreshFor)
            {
                return cached;
            }

            string profileUrl = GetProfileUrl(account);
            if (profileUrl == null)
            {
                return null;
            }

            try
            {
                SkinTextureInfo info = await FetchSkinInfoAsync(account, profileUrl, cancellationToken).ConfigureAwait(false);
                if (info != null && !string.IsNullOrEmpty(info.SkinUrl))
                {
                    TryWriteMetadata(metadataPath, info);
                }

                return info;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn("skin info fetch failed: " + ex.Message);
                return cached;
            }
        }

        private async Task<SkinTextureInfo> FetchSkinInfoAsync(IAccount account, string profileUrl, CancellationToken cancellationToken)
        {
            SkinTextureInfo info = null;
            try
            {
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeout.CancelAfter(ProfileTimeout);
                    JNode profile = await _http.GetJsonAsync(profileUrl, timeout.Token).ConfigureAwait(false);
                    info = ReadSkinTextureInfo(profile);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn("session server profile fetch failed: " + ex.Message);
            }

            var microsoft = account as MicrosoftAccount;
            if ((info == null || string.IsNullOrEmpty(info.SkinUrl)) && microsoft != null && !string.IsNullOrEmpty(microsoft.AccessToken) && !microsoft.NeedsRefresh)
            {
                try
                {
                    using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                    {
                        timeout.CancelAfter(ProfileTimeout);
                        JNode liveProfile = await _http.GetJsonAsync(
                            MinecraftProfileUrl,
                            new System.Collections.Generic.Dictionary<string, string> { { "Authorization", "Bearer " + microsoft.AccessToken } },
                            timeout.Token).ConfigureAwait(false);
                        info = ReadActiveSkinInfo(liveProfile) ?? info;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Log.Warn("live minecraft profile fetch failed: " + ex.Message);
                }
            }

            return info;
        }

        internal static string ReadActiveSkinUrl(JNode profile)
        {
            SkinTextureInfo info = ReadActiveSkinInfo(profile);
            return info == null ? null : info.SkinUrl;
        }

        internal static SkinTextureInfo ReadActiveSkinInfo(JNode profile)
        {
            JNode skins = profile == null ? null : profile["skins"];
            if (skins == null || skins.Type != JNodeType.Array)
            {
                return null;
            }

            SkinTextureInfo fallback = null;
            for (int i = 0; i < skins.Count; i++)
            {
                JNode skin = skins.Get(i);
                string url = NormalizeTextureUrl(AuthErrors.Str(skin == null ? null : skin["url"]));
                if (string.IsNullOrEmpty(url))
                {
                    continue;
                }

                var info = new SkinTextureInfo
                {
                    SkinUrl = url,
                    IsSlim = string.Equals(AuthErrors.Str(skin["variant"]), "SLIM", StringComparison.OrdinalIgnoreCase),
                };
                if (string.Equals(AuthErrors.Str(skin["state"]), "ACTIVE", StringComparison.Ordinal))
                {
                    return info;
                }

                fallback = fallback ?? info;
            }

            return fallback;
        }

        public byte[] GetCustomAvatar(IAccount account)
        {
            return TryRead(CachePath(account, ".custom.png"));
        }

        public byte[] ReadCustomAvatar(string sourcePath)
        {
            return File.ReadAllBytes(sourcePath);
        }

        public void SaveAvatar(IAccount account, byte[] avatar)
        {
            if (avatar != null && avatar.Length > 0)
            {
                TryWrite(CachePath(account, ".avatar.png"), avatar);
            }
        }

        public void SaveCustomAvatar(IAccount account, byte[] avatar)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            if (avatar == null || avatar.Length == 0)
            {
                throw new ArgumentException("Avatar cannot be empty", "avatar");
            }

            string path = CachePath(account, ".custom.png");
            if (path == null)
            {
                throw new InvalidOperationException("Avatar cache directory is unavailable");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, avatar);
            RaiseChanged(account);
        }

        public void ResetCustomAvatar(IAccount account)
        {
            string path = CachePath(account, ".custom.png");
            if (path != null && File.Exists(path))
            {
                File.Delete(path);
            }

            if (account != null)
            {
                RaiseChanged(account);
            }
        }

        public void ClearCache(IAccount account)
        {
            TryDelete(CachePath(account, ".skin.png"));
            TryDelete(CachePath(account, ".avatar.png"));
            TryDelete(CachePath(account, ".skin.json"));
        }

        private static void TryDelete(string path)
        {
            if (path == null || !File.Exists(path))
            {
                return;
            }

            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
            }
        }

        internal static string ReadSkinUrl(JNode profile)
        {
            SkinTextureInfo info = ReadSkinTextureInfo(profile);
            return info == null ? null : info.SkinUrl;
        }

        internal static SkinTextureInfo ReadSkinTextureInfo(JNode profile)
        {
            JNode properties = profile == null ? null : profile["properties"];
            if (properties == null || properties.Type != JNodeType.Array)
            {
                return null;
            }

            for (int i = 0; i < properties.Count; i++)
            {
                JNode property = properties.Get(i);
                if (!string.Equals(AuthErrors.Str(property["name"]), "textures", StringComparison.Ordinal))
                {
                    continue;
                }

                try
                {
                    string encoded = AuthErrors.Str(property["value"]);
                    JNode root = JNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                    JNode skin = root["textures"]["SKIN"];
                    string url = NormalizeTextureUrl(AuthErrors.Str(skin == null ? null : skin["url"]));
                    if (string.IsNullOrEmpty(url))
                    {
                        return null;
                    }

                    JNode metadata = skin["metadata"];
                    JNode cape = root["textures"]["CAPE"];
                    return new SkinTextureInfo
                    {
                        SkinUrl = url,
                        IsSlim = string.Equals(AuthErrors.Str(metadata == null ? null : metadata["model"]), "slim", StringComparison.OrdinalIgnoreCase),
                        CapeUrl = NormalizeTextureUrl(AuthErrors.Str(cape == null ? null : cape["url"])),
                    };
                }
                catch (Exception)
                {
                    return null;
                }
            }

            return null;
        }

        private static string NormalizeTextureUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return url;
            }

            Uri parsed;
            if (Uri.TryCreate(url, UriKind.Absolute, out parsed)
                && parsed.Scheme == "http"
                && parsed.Host.EndsWith(".minecraft.net", StringComparison.OrdinalIgnoreCase))
            {
                return "https://" + url.Substring("http://".Length);
            }

            return url;
        }

        internal static bool IsValidSkinPng(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 24
                || bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47
                || bytes[12] != (byte)'I' || bytes[13] != (byte)'H' || bytes[14] != (byte)'D' || bytes[15] != (byte)'R')
            {
                return false;
            }

            int width = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
            int height = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
            return width <= 4096 && height <= 4096 && AvatarComposer.IsValidSkinSize(width, height);
        }

        private static void TryWriteMetadata(string path, SkinTextureInfo info)
        {
            if (path == null || info == null)
            {
                return;
            }

            try
            {
                var json = JNode.CreateObject();
                json["skinUrl"] = JNode.CreateString(info.SkinUrl);
                json["isSlim"] = JNode.CreateBool(info.IsSlim);
                if (!string.IsNullOrEmpty(info.CapeUrl))
                {
                    json["capeUrl"] = JNode.CreateString(info.CapeUrl);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, json.Serialize(), Encoding.UTF8);
            }
            catch (Exception)
            {
            }
        }

        private static SkinTextureInfo ReadMetadata(string path)
        {
            try
            {
                if (path == null || !File.Exists(path))
                {
                    return null;
                }

                JNode json = JNode.Parse(File.ReadAllText(path));
                return new SkinTextureInfo
                {
                    SkinUrl = JsonFields.String(json, "skinUrl"),
                    IsSlim = JsonFields.Bool(json, "isSlim", false),
                    CapeUrl = JsonFields.String(json, "capeUrl"),
                };
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string GetProfileUrl(IAccount account)
        {
            var microsoft = account as MicrosoftAccount;
            if (microsoft != null && AccountUuid.Flat(microsoft.Uuid) != null)
            {
                return MojangProfileUrl + AccountUuid.Flat(microsoft.Uuid);
            }

            var yggdrasil = account as YggdrasilAccount;
            if (yggdrasil != null && !string.IsNullOrEmpty(yggdrasil.BaseUrl) && AccountUuid.Flat(yggdrasil.Uuid) != null)
            {
                return yggdrasil.BaseUrl.TrimEnd('/') + "/sessionserver/session/minecraft/profile/" + AccountUuid.Flat(yggdrasil.Uuid);
            }

            return null;
        }

        private string CachePath(IAccount account, string suffix)
        {
            if (account == null || string.IsNullOrEmpty(_cacheDirectory))
            {
                return null;
            }

            string identity = (account.Id ?? string.Empty) + "|" + account.Kind + "|" + account.UserName;
            byte[] hash;
            using (SHA256 sha = SHA256.Create())
            {
                hash = sha.ComputeHash(Encoding.UTF8.GetBytes(identity));
            }

            var name = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
            {
                name.Append(hash[i].ToString("x2"));
            }

            return Path.Combine(_cacheDirectory, name + suffix);
        }

        private void RaiseChanged(IAccount account)
        {
            var handler = Changed;
            if (handler != null)
            {
                handler(account);
            }
        }

        private static byte[] ReadFresh(string path)
        {
            if (path == null || !File.Exists(path))
            {
                return null;
            }

            try
            {
                return DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < CacheFreshFor
                    ? File.ReadAllBytes(path)
                    : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static byte[] TryRead(string path)
        {
            if (path == null)
            {
                return null;
            }

            try
            {
                return File.Exists(path) ? File.ReadAllBytes(path) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void TryWrite(string path, byte[] bytes)
        {
            if (path == null)
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, bytes);
            }
            catch (Exception)
            {
            }
        }
    }
}
