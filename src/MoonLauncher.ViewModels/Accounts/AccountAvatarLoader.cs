using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;

namespace MoonLauncher.ViewModels.Accounts
{
    internal static class AccountAvatarLoader
    {
        private static readonly object InflightSync = new object();
        private static readonly Dictionary<LoadKey, Task<byte[]>> Inflight = new Dictionary<LoadKey, Task<byte[]>>();

        public static Task<byte[]> LoadAsync(
            IAvatarService avatarService,
            IImageDecoder imageDecoder,
            IAccount account,
            bool forceRefresh = false)
        {
            if (forceRefresh)
            {
                avatarService.ClearCache(account);
            }

            byte[] custom = avatarService.GetCustomAvatar(account);
            if (custom != null && custom.Length > 0)
            {
                return Task.FromResult(custom);
            }

            string defaultSkin = SkinService.GetDefaultSkin(account);
            var key = new LoadKey(avatarService, imageDecoder, account, defaultSkin);
            Task<byte[]> task;
            lock (InflightSync)
            {
                if (forceRefresh || !Inflight.TryGetValue(key, out task))
                {
                    task = LoadCoreAsync(avatarService, imageDecoder, account, defaultSkin);
                    Inflight[key] = task;
                }
            }

            return AwaitLoadAsync(key, task);
        }

        private static async Task<byte[]> AwaitLoadAsync(LoadKey key, Task<byte[]> task)
        {
            try
            {
                return await task.ConfigureAwait(false);
            }
            finally
            {
                lock (InflightSync)
                {
                    Task<byte[]> current;
                    if (Inflight.TryGetValue(key, out current) && ReferenceEquals(current, task))
                    {
                        Inflight.Remove(key);
                    }
                }
            }
        }

        private static async Task<byte[]> LoadCoreAsync(
            IAvatarService avatarService,
            IImageDecoder imageDecoder,
            IAccount account,
            string defaultSkin)
        {
            byte[] custom = avatarService.GetCustomAvatar(account);
            if (custom != null && custom.Length > 0)
            {
                return custom;
            }

            byte[] source = await avatarService.GetAvatarAsync(account, CancellationToken.None).ConfigureAwait(false);
            custom = avatarService.GetCustomAvatar(account);
            if (custom != null && custom.Length > 0)
            {
                return custom;
            }

            bool alex = string.Equals(defaultSkin, SkinService.Alex, StringComparison.Ordinal);
            byte[] avatar = await imageDecoder.DecodeAvatarAsync(source, alex).ConfigureAwait(false);
            custom = avatarService.GetCustomAvatar(account);
            if (custom != null && custom.Length > 0)
            {
                return custom;
            }

            if (avatar != null && avatar.Length > 0 && source != null && source.Length > 0)
            {
                avatarService.SaveAvatar(account, avatar);
            }

            return avatar;
        }

        private sealed class LoadKey : IEquatable<LoadKey>
        {
            private readonly IAvatarService _avatarService;
            private readonly IImageDecoder _imageDecoder;
            private readonly string _accountId;
            private readonly AccountKind _accountKind;
            private readonly string _defaultSkin;

            public LoadKey(
                IAvatarService avatarService,
                IImageDecoder imageDecoder,
                IAccount account,
                string defaultSkin)
            {
                _avatarService = avatarService;
                _imageDecoder = imageDecoder;
                _accountId = account.Id ?? string.Empty;
                _accountKind = account.Kind;
                _defaultSkin = defaultSkin ?? string.Empty;
            }

            public bool Equals(LoadKey other)
            {
                return other != null
                    && ReferenceEquals(_avatarService, other._avatarService)
                    && ReferenceEquals(_imageDecoder, other._imageDecoder)
                    && _accountKind == other._accountKind
                    && string.Equals(_accountId, other._accountId, StringComparison.Ordinal)
                    && string.Equals(_defaultSkin, other._defaultSkin, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return Equals(obj as LoadKey);
            }

            public override int GetHashCode()
            {
                int hash = RuntimeHelpers.GetHashCode(_avatarService);
                hash = (hash * 397) ^ RuntimeHelpers.GetHashCode(_imageDecoder);
                hash = (hash * 397) ^ _accountKind.GetHashCode();
                hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(_accountId);
                return (hash * 397) ^ StringComparer.Ordinal.GetHashCode(_defaultSkin);
            }
        }
    }
}
