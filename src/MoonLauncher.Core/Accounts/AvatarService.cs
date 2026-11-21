using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;

namespace MoonLauncher.Core.Accounts
{
    public sealed class AvatarService : IAvatarService
    {
        private const string AvatarUrlFormat = "https://crafatar.com/avatars/{0}?size=64&overlay";

        private readonly IHttpClient _http;

        public AvatarService(IHttpClient http)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
        }

        public async Task<byte[]> GetAvatarAsync(IAccount account, CancellationToken cancellationToken)
        {
            var microsoft = account as MicrosoftAccount;
            if (microsoft == null || string.IsNullOrEmpty(microsoft.Uuid))
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                string flatUuid = microsoft.Uuid.Replace("-", string.Empty);
                byte[] avatar = await _http.GetBytesAsync(string.Format(AvatarUrlFormat, flatUuid)).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                return avatar;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                return null;
            }
        }
    }
}
