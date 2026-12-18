using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Accounts
{
    public sealed class OfflineSkinStore
    {
        private readonly string _skinsDirectory;

        public OfflineSkinStore(string configDirectory)
        {
            if (string.IsNullOrEmpty(configDirectory))
            {
                throw new ArgumentNullException("configDirectory");
            }

            _skinsDirectory = Path.Combine(configDirectory, "Skins");
        }

        public string GetCustomSkinPath(OfflineAccount account)
        {
            return string.IsNullOrEmpty(account?.CustomSkinPath) ? null : account.CustomSkinPath;
        }

        public async Task<string> ImportAsync(OfflineAccount account, string sourcePath, bool slim, CancellationToken cancellationToken)
        {
            if (account == null)
            {
                throw new ArgumentNullException("account");
            }

            if (string.IsNullOrEmpty(sourcePath))
            {
                throw new ArgumentNullException("sourcePath");
            }

            byte[] source = await Task.Run(() => File.ReadAllBytes(sourcePath), cancellationToken).ConfigureAwait(false);
            if (!AvatarService.IsValidSkinPng(source))
            {
                throw new InvalidDataException(L.AccountsUi.SkinUploadInvalid);
            }

            Directory.CreateDirectory(_skinsDirectory);
            string target = Path.Combine(_skinsDirectory, account.Id + ".png");
            await Task.Run(() => File.WriteAllBytes(target, source), cancellationToken).ConfigureAwait(false);
            account.CustomSkinPath = target;
            account.CustomSlim = slim;
            return target;
        }

        public async Task<byte[]> ReadCustomSkinAsync(OfflineAccount account, CancellationToken cancellationToken)
        {
            string path = account == null ? null : account.CustomSkinPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            return await Task.Run(() => File.ReadAllBytes(path), cancellationToken).ConfigureAwait(false);
        }

        public void ClearCustomSkin(OfflineAccount account)
        {
            if (account == null)
            {
                return;
            }

            string path = account.CustomSkinPath;
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                try { File.Delete(path); } catch (Exception) { }
            }

            account.CustomSkinPath = null;
            account.CustomSlim = false;
            account.CustomCapePath = null;
        }
    }
}
