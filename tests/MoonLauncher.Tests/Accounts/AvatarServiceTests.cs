using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public class AvatarServiceTests
    {
        [Fact]
        public async Task MicrosoftAvatarUsesFlatUuid()
        {
            var fake = new FakeHttpClient();
            byte[] png = { 1, 2, 3 };
            fake.Blobs["https://crafatar.com/avatars/069a79f444e94726a5befca90e38aaf5?size=64&overlay"] = png;
            var service = new AvatarService(fake);
            var account = new MicrosoftAccount { Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5" };

            Assert.Equal(png, await service.GetAvatarAsync(account, CancellationToken.None));
        }

        [Fact]
        public async Task UnsupportedAccountAndDownloadFailureReturnNull()
        {
            var service = new AvatarService(new FakeHttpClient());

            Assert.Null(await service.GetAvatarAsync(new OfflineAccount("Steve"), CancellationToken.None));
            Assert.Null(await service.GetAvatarAsync(new MicrosoftAccount { Uuid = "abc" }, CancellationToken.None));
        }

        [Fact]
        public async Task CancellationIsNotSwallowed()
        {
            var service = new AvatarService(new FakeHttpClient());

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetAvatarAsync(
                new MicrosoftAccount { Uuid = "abc" }, new CancellationToken(true)));
        }
    }
}
