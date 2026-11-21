using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Accounts
{
    public interface IAvatarService
    {
        Task<byte[]> GetAvatarAsync(IAccount account, CancellationToken cancellationToken);
    }
}
