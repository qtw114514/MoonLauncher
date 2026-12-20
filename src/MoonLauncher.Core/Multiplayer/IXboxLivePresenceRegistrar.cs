using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;

namespace MoonLauncher.Core.Multiplayer
{
    public interface IXboxLivePresenceRegistrar : IDisposable
    {
        Task UpdateAsync(MicrosoftAccount account, XboxInviteConfig config, bool enabled, CancellationToken cancellationToken);

        Task StopAsync(CancellationToken cancellationToken);
    }
}
