using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.ViewModels.Accounts;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class AccountAvatarLoaderTests
    {
        [Fact]
        public async Task ConcurrentLoadsForSameAccountShareNetworkAndDecode()
        {
            var service = new ControlledAvatarService();
            var decoder = new ControlledImageDecoder();
            var account = new OfflineAccount("Steve") { Skin = SkinService.Steve };
            var sameAccount = new OfflineAccount("AnotherName") { Id = account.Id, Skin = SkinService.Steve };

            Task<byte[]> first = AccountAvatarLoader.LoadAsync(service, decoder, account);
            Task<byte[]> second = AccountAvatarLoader.LoadAsync(service, decoder, sameAccount);
            Task<byte[]> third = AccountAvatarLoader.LoadAsync(service, decoder, account);

            Assert.Equal(1, service.NetworkCalls);
            Assert.Equal(1, decoder.DecodeCalls);
            byte[] decoded = { 4, 5, 6 };
            decoder.DecodeSource.SetResult(decoded);
            Assert.Equal(decoded, await first);
            Assert.Equal(decoded, await second);
            Assert.Equal(decoded, await third);
            Assert.Equal(1, service.SaveCalls);
        }

        [Fact]
        public async Task DifferentAccountsDoNotShareInflightLoad()
        {
            var service = new ControlledAvatarService();
            var decoder = new ControlledImageDecoder();

            Task<byte[]> first = AccountAvatarLoader.LoadAsync(service, decoder, new OfflineAccount("Steve"));
            Task<byte[]> second = AccountAvatarLoader.LoadAsync(service, decoder, new OfflineAccount("Alex"));

            Assert.Equal(2, service.NetworkCalls);
            Assert.Equal(2, decoder.DecodeCalls);
            decoder.DecodeSource.SetResult(new byte[] { 7 });
            await Task.WhenAll(first, second);
        }

        [Fact]
        public async Task FailedLoadIsRemovedAndCanBeRetried()
        {
            var service = new ControlledAvatarService();
            var decoder = new ControlledImageDecoder();
            var account = new OfflineAccount("Steve");
            service.AvatarTask = Task.FromException<byte[]>(new InvalidOperationException("failed"));

            await Assert.ThrowsAsync<InvalidOperationException>(() => AccountAvatarLoader.LoadAsync(service, decoder, account));

            service.AvatarTask = Task.FromResult(new byte[] { 1, 2 });
            decoder.DecodeSource.SetResult(new byte[] { 8 });
            byte[] avatar = await AccountAvatarLoader.LoadAsync(service, decoder, account);

            Assert.Equal(new byte[] { 8 }, avatar);
            Assert.Equal(2, service.NetworkCalls);
        }

        [Fact]
        public async Task OfflineFallbackAvatarIsNotPersistedAsFreshCache()
        {
            var service = new ControlledAvatarService();
            var decoder = new ControlledImageDecoder();
            var account = new OfflineAccount("Steve");
            service.AvatarTask = Task.FromResult<byte[]>(null);
            decoder.DecodeSource.SetResult(new byte[] { 6, 6, 6 });

            byte[] avatar = await AccountAvatarLoader.LoadAsync(service, decoder, account);

            Assert.Equal(new byte[] { 6, 6, 6 }, avatar);
            Assert.Equal(0, service.SaveCalls);
        }

        [Fact]
        public async Task CustomAvatarTakesPriorityDuringInflightLoad()
        {
            var service = new ControlledAvatarService();
            var decoder = new ControlledImageDecoder();
            var account = new OfflineAccount("Steve");
            Task<byte[]> networkLoad = AccountAvatarLoader.LoadAsync(service, decoder, account);
            byte[] custom = { 9, 10 };
            service.Custom = custom;

            byte[] changedLoad = await AccountAvatarLoader.LoadAsync(service, decoder, account);
            decoder.DecodeSource.SetResult(new byte[] { 11 });
            byte[] originalLoad = await networkLoad;

            Assert.Same(custom, changedLoad);
            Assert.Same(custom, originalLoad);
            Assert.Equal(1, service.NetworkCalls);
            Assert.Equal(1, decoder.DecodeCalls);
            Assert.Equal(0, service.SaveCalls);
        }

        [Fact]
        public async Task OfflineSkinChangeStartsIndependentLoadWithOriginalDecodeModels()
        {
            var service = new ControlledAvatarService();
            var decoder = new SkinRaceImageDecoder();
            var account = new OfflineAccount("Player") { Skin = SkinService.Steve };
            Task<byte[]> steveLoad = AccountAvatarLoader.LoadAsync(service, decoder, account);

            account.Skin = SkinService.Alex;
            Task<byte[]> alexLoad = AccountAvatarLoader.LoadAsync(service, decoder, account);

            Assert.Equal(2, service.NetworkCalls);
            Assert.Equal(1, decoder.SteveDecodeCalls);
            Assert.Equal(1, decoder.AlexDecodeCalls);
            byte[] alexAvatar = { 13 };
            byte[] steveAvatar = { 14 };
            decoder.AlexSource.SetResult(alexAvatar);
            Assert.Same(alexAvatar, await alexLoad);
            decoder.SteveSource.SetResult(steveAvatar);
            Assert.Same(steveAvatar, await steveLoad);
        }

        [Fact]
        public async Task ExistingCustomAvatarSkipsNetworkAndDecode()
        {
            var service = new ControlledAvatarService { Custom = new byte[] { 12 } };
            var decoder = new ControlledImageDecoder();

            byte[] avatar = await AccountAvatarLoader.LoadAsync(service, decoder, new OfflineAccount("Steve"));

            Assert.Same(service.Custom, avatar);
            Assert.Equal(0, service.NetworkCalls);
            Assert.Equal(0, decoder.DecodeCalls);
        }

        private sealed class ControlledAvatarService : IAvatarService
        {
            public Task<byte[]> AvatarTask = Task.FromResult(new byte[] { 1, 2 });
            public byte[] Custom;
            public int NetworkCalls;
            public int SaveCalls;

            public event Action<IAccount> Changed
            {
                add { }
                remove { }
            }

            public Task<byte[]> GetAvatarAsync(IAccount account, CancellationToken cancellationToken)
            {
                NetworkCalls++;
                return AvatarTask;
            }

            public byte[] GetCustomAvatar(IAccount account)
            {
                return Custom;
            }

            public byte[] ReadCustomAvatar(string sourcePath)
            {
                throw new NotSupportedException();
            }

            public void SaveAvatar(IAccount account, byte[] avatar)
            {
                SaveCalls++;
            }

            public void SaveCustomAvatar(IAccount account, byte[] avatar)
            {
            }

            public void ResetCustomAvatar(IAccount account)
            {
            }

            public void ClearCache(IAccount account)
            {
            }
        }

        private sealed class SkinRaceImageDecoder : IImageDecoder
        {
            public readonly TaskCompletionSource<byte[]> SteveSource = new TaskCompletionSource<byte[]>();
            public readonly TaskCompletionSource<byte[]> AlexSource = new TaskCompletionSource<byte[]>();
            public int SteveDecodeCalls;
            public int AlexDecodeCalls;

            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
            {
                if (alex)
                {
                    AlexDecodeCalls++;
                    return AlexSource.Task;
                }

                SteveDecodeCalls++;
                return SteveSource.Task;
            }
        }

        private sealed class ControlledImageDecoder : IImageDecoder
        {
            public readonly TaskCompletionSource<byte[]> DecodeSource = new TaskCompletionSource<byte[]>();
            public int DecodeCalls;

            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
            {
                DecodeCalls++;
                return DecodeSource.Task;
            }
        }
    }
}
