using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Accounts
{
    public sealed class AvatarService : IAvatarService
    {
        private const string MojangProfileUrl = "https://sessionserver.mojang.com/session/minecraft/profile/";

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

        public async Task<byte[]> GetAvatarAsync(IAccount account, CancellationToken cancellationToken)
        {
            string profileUrl = GetProfileUrl(account);
            if (profileUrl == null)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                JNode profile = await _http.GetJsonAsync(profileUrl).ConfigureAwait(false);
                string skinUrl = ReadSkinUrl(profile);
                if (!string.IsNullOrEmpty(skinUrl))
                {
                    byte[] skin = await _http.GetBytesAsync(skinUrl).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (skin != null && skin.Length > 0)
                    {
                        TryWrite(CachePath(account, ".skin.png"), skin);
                        return skin;
                    }
                }
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
            }

            cancellationToken.ThrowIfCancellationRequested();
            return TryRead(CachePath(account, ".skin.png")) ?? TryRead(CachePath(account, ".avatar.png"));
        }

        public void SaveAvatar(IAccount account, byte[] avatar)
        {
            if (avatar != null && avatar.Length > 0)
            {
                TryWrite(CachePath(account, ".avatar.png"), avatar);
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
