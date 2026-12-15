using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
        private static readonly TimeSpan ProfileTimeout = TimeSpan.FromSeconds(10);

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
                string skinUrl = null;
                try
                {
                    using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                    {
                        timeout.CancelAfter(ProfileTimeout);
                        JNode profile = await _http.GetJsonAsync(profileUrl, timeout.Token).ConfigureAwait(false);
                        skinUrl = ReadSkinUrl(profile);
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
                if (string.IsNullOrEmpty(skinUrl) && microsoft != null && !string.IsNullOrEmpty(microsoft.AccessToken) && !microsoft.NeedsRefresh)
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
                            skinUrl = ReadActiveSkinUrl(liveProfile);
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

                if (!string.IsNullOrEmpty(skinUrl))
                {
                    byte[] skin = await _http.GetBytesAsync(skinUrl, cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (skin != null && skin.Length > 0)
                    {
                        TryWrite(cachedSkinPath, skin);
                        return skin;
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

        internal static string ReadActiveSkinUrl(JNode profile)
        {
            JNode skins = profile == null ? null : profile["skins"];
            if (skins == null || skins.Type != JNodeType.Array)
            {
                return null;
            }

            string fallback = null;
            for (int i = 0; i < skins.Count; i++)
            {
                JNode skin = skins.Get(i);
                string url = AuthErrors.Str(skin == null ? null : skin["url"]);
                if (string.IsNullOrEmpty(url))
                {
                    continue;
                }

                if (string.Equals(AuthErrors.Str(skin["state"]), "ACTIVE", StringComparison.Ordinal))
                {
                    return url;
                }

                fallback = fallback ?? url;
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
                    JNode textures = JNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                    return AuthErrors.Str(textures["textures"]["SKIN"]["url"]);
                }
                catch (Exception)
                {
                    return null;
                }
            }

            return null;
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
