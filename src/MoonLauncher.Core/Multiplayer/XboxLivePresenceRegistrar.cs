using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class XboxLivePresenceRegistrar : IXboxLivePresenceRegistrar
    {
        private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan DeleteTimeout = TimeSpan.FromSeconds(3);

        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly IMultiplayerHttpTransport _transport;
        private readonly XboxLiveTokenProvider _tokenProvider;
        private readonly string _sessionBaseUrl;
        private readonly string _socialBaseUrl;
        private readonly int _refreshSeconds;

        private CancellationTokenSource _loopCts;
        private Task _loopTask;
        private MicrosoftAccount _activeAccount;
        private XboxInviteConfig _activeConfig;
        private SessionReference _activeRef;
        private bool _hasPublished;
        private bool _disposed;

        public XboxLivePresenceRegistrar(
            IHttpClient http,
            IMultiplayerHttpTransport transport = null,
            XboxLiveTokenProvider tokenProvider = null,
            string sessionBaseUrl = null,
            int refreshIntervalSeconds = XboxLivePresence.DefaultRefreshSeconds)
        {
            if (transport == null && tokenProvider == null && http == null)
            {
                throw new ArgumentNullException("http");
            }

            _transport = transport ?? new NetMultiplayerHttpTransport();
            _tokenProvider = tokenProvider ?? new XboxLiveTokenProvider(http);
            _sessionBaseUrl = sessionBaseUrl ?? MpsdSessionClient.DefaultSessionBaseUrl;
            _socialBaseUrl = MpsdSessionClient.DefaultSocialBaseUrl;
            _refreshSeconds = refreshIntervalSeconds > 0 ? refreshIntervalSeconds : XboxLivePresence.DefaultRefreshSeconds;
        }

        public async Task UpdateAsync(MicrosoftAccount account, XboxInviteConfig config, bool enabled, CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_disposed)
                {
                    return;
                }

                bool active = enabled && account != null && !string.IsNullOrWhiteSpace(account.Xuid) &&
                    config != null && config.IsValid;
                if (!active)
                {
                    await StopCoreAsync().ConfigureAwait(false);
                    return;
                }

                SessionReference nextRef = XboxLivePresence.ReferenceForUser(config, account.Xuid);
                bool sameSession = _activeRef != null && _loopCts != null &&
                    string.Equals(_activeRef.Scid, nextRef.Scid, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(_activeRef.TemplateName, nextRef.TemplateName, StringComparison.Ordinal) &&
                    string.Equals(_activeRef.Name, nextRef.Name, StringComparison.Ordinal) &&
                    string.Equals(_activeAccount.Xuid, account.Xuid, StringComparison.Ordinal);

                if (!sameSession)
                {
                    await StopLoopAsync().ConfigureAwait(false);
                    if (_hasPublished && _activeAccount != null && _activeRef != null)
                    {
                        await TryDeleteSafeAsync(_activeAccount, _activeRef).ConfigureAwait(false);
                    }

                    _activeAccount = account;
                    _activeConfig = config;
                    _activeRef = nextRef;
                    _hasPublished = false;
                    _loopCts = new CancellationTokenSource();
                    _loopTask = RunLoopAsync(_activeAccount, _activeConfig, _activeRef, _loopCts.Token);
                }
                else
                {
                    _activeAccount = account;
                    _activeConfig = config;
                }

                if (await TryPublishSafeAsync(account, config, nextRef).ConfigureAwait(false))
                {
                    _hasPublished = true;
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task StopAsync(CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await StopCoreAsync().ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        public void Dispose()
        {
            try
            {
                _gate.Wait();
                try
                {
                    if (!_disposed)
                    {
                        _disposed = true;
                        StopCoreAsync().GetAwaiter().GetResult();
                    }
                }
                finally
                {
                    _gate.Release();
                }
            }
            catch
            {
            }
        }

        private async Task StopCoreAsync()
        {
            await StopLoopAsync().ConfigureAwait(false);
            if (_hasPublished && _activeAccount != null && _activeRef != null)
            {
                await TryDeleteSafeAsync(_activeAccount, _activeRef).ConfigureAwait(false);
            }

            _activeAccount = null;
            _activeConfig = null;
            _activeRef = null;
            _hasPublished = false;
        }

        private async Task StopLoopAsync()
        {
            CancellationTokenSource cts = _loopCts;
            Task loop = _loopTask;
            _loopCts = null;
            _loopTask = null;
            if (cts != null)
            {
                cts.Cancel();
            }

            if (loop != null)
            {
                try
                {
                    await Task.WhenAny(loop, Task.Delay(TimeSpan.FromSeconds(3))).ConfigureAwait(false);
                }
                catch
                {
                }
            }
        }

        private async Task RunLoopAsync(MicrosoftAccount account, XboxInviteConfig config, SessionReference reference, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(_refreshSeconds), token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (token.IsCancellationRequested)
                {
                    break;
                }

                await TryPublishSafeAsync(account, config, reference, token).ConfigureAwait(false);
            }
        }

        private Task<bool> TryPublishSafeAsync(MicrosoftAccount account, XboxInviteConfig config, SessionReference reference, CancellationToken externalToken = default(CancellationToken))
        {
            return TryPublishCoreAsync(account, config, reference, externalToken);
        }

        private async Task<bool> TryPublishCoreAsync(MicrosoftAccount account, XboxInviteConfig config, SessionReference reference, CancellationToken externalToken)
        {
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(externalToken))
            {
                cts.CancelAfter(OperationTimeout);
                try
                {
                    XboxLiveTokenInfo token = await _tokenProvider.GetTokenAsync(account, cts.Token).ConfigureAwait(false);
                    var client = new MpsdSessionClient(_transport, CreateCredential(token, config), _sessionBaseUrl, _socialBaseUrl);
                    long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    await client.PutPresenceAsync(reference, now, cts.Token).ConfigureAwait(false);
                    return true;
                }
                catch (Exception ex)
                {
                    if (!externalToken.IsCancellationRequested)
                    {
                        Log.Warn("xbox presence publish failed: " + ex.Message);
                    }

                    return false;
                }
            }
        }

        private async Task TryDeleteSafeAsync(MicrosoftAccount account, SessionReference reference)
        {
            using (var cts = new CancellationTokenSource(DeleteTimeout))
            {
                try
                {
                    XboxLiveTokenInfo token = await _tokenProvider.GetTokenAsync(account, cts.Token).ConfigureAwait(false);
                    var client = new MpsdSessionClient(_transport, CreateCredential(token, null), _sessionBaseUrl, _socialBaseUrl);
                    await client.DeleteSessionAsync(reference, cts.Token).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Log.Warn("xbox presence delete failed: " + ex.Message);
                }
            }
        }

        private static XboxLiveCredential CreateCredential(XboxLiveTokenInfo token, XboxInviteConfig config)
        {
            return new XboxLiveCredential
            {
                Xuid = token.Xuid,
                UserHash = token.UserHash,
                XstsToken = token.XstsToken,
                Scid = config == null ? null : config.Scid,
                TemplateName = config == null ? null : config.TemplateName,
                TitleId = config == null ? 0 : config.TitleId,
            };
        }
    }
}
