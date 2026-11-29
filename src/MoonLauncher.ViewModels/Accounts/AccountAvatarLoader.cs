using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;

namespace MoonLauncher.ViewModels.Accounts
{
    internal static class AccountAvatarLoader
    {
        public static async Task<byte[]> LoadAsync(
            IAvatarService avatarService,
            IImageDecoder imageDecoder,
            IAccount account)
        {
            byte[] source = await avatarService.GetAvatarAsync(account, CancellationToken.None).ConfigureAwait(false);
            bool alex = string.Equals(SkinService.GetDefaultSkin(account), SkinService.Alex, StringComparison.Ordinal);
            byte[] avatar = await imageDecoder.DecodeAvatarAsync(source, alex).ConfigureAwait(false);
            if (avatar != null && avatar.Length > 0)
            {
                avatarService.SaveAvatar(account, avatar);
            }

            return avatar;
        }
    }
}
