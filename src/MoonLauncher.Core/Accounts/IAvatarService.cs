using System;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Accounts
{
    public interface IAvatarService
    {
        event Action<IAccount> Changed;

        // 在线账户返回原始皮肤 PNG；离线账户或网络与缓存均不可用时返回 null
        Task<byte[]> GetAvatarAsync(IAccount account, CancellationToken cancellationToken);

        byte[] GetCustomAvatar(IAccount account);

        byte[] ReadCustomAvatar(string sourcePath);

        void SaveAvatar(IAccount account, byte[] avatar);

        void SaveCustomAvatar(IAccount account, byte[] avatar);

        void ResetCustomAvatar(IAccount account);

        void ClearCache(IAccount account);
    }
}
