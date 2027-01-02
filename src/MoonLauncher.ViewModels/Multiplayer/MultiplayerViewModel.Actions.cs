using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Multiplayer;

namespace MoonLauncher.ViewModels.Multiplayer
{
    public sealed partial class MultiplayerViewModel
    {
        private async Task InitializeAsync()
        {
            RunOnUi(() => RefreshAccount());
            if (!HasBackend)
            {
                RunOnUi(() => SetStatus(StatusKind.NoAccount));
                return;
            }

            await LoadFriendsAsync().ConfigureAwait(false);
        }

        private const int FriendsAutoRefreshMilliseconds = 45000;
        private bool _isLoadingFriends;
        private int _friendsLoadVersion;
        private Timer _friendsTimer;

        public void RefreshFriendsNow()
        {
            if (IsXboxAccount && !_isLoadingFriends)
            {
                _ = LoadFriendsAsync();
            }
        }

        private void OnFriendsTimerTick(object state)
        {
            if (!IsXboxAccount || _isLoadingFriends || IsBusy)
            {
                return;
            }

            _ = LoadFriendsSilentlyAsync();
        }

        private async Task LoadFriendsSilentlyAsync()
        {
            if (_isLoadingFriends)
            {
                return;
            }

            _isLoadingFriends = true;
            try
            {
                await LoadFriendsCoreAsync(CurrentAccount, false, false).ConfigureAwait(false);
            }
            finally
            {
                RunOnUi(() => { _isLoadingFriends = false; });
            }
        }

        private async Task LoadFriendsAsync()
        {
            if (_isLoadingFriends)
            {
                return;
            }

            _isLoadingFriends = true;
            try
            {
                await LoadFriendsCoreAsync(CurrentAccount, true, true).ConfigureAwait(false);
            }
            finally
            {
                RunOnUi(() =>
                {
                    _isLoadingFriends = false;
                    LoadFriendsCommand.RaiseCanExecuteChanged();
                });
            }
        }

        private async Task<bool> LoadFriendsCoreAsync(IAccount accountSnapshot, bool reportStatus, bool reportError = false)
        {
            int version = ++_friendsLoadVersion;
            var microsoft = accountSnapshot as MicrosoftAccount;
            bool isXboxAccount = microsoft != null && !string.IsNullOrWhiteSpace(microsoft.RefreshToken);
            if (reportStatus)
            {
                RunOnUi(() => SetStatus(StatusKind.LoadingFriends));
            }

            try
            {
                XboxInviteConfig config = XboxInviteConfig.Load(_settings);
                await _presence.UpdateAsync(microsoft, config, isXboxAccount && config.IsValid, CancellationToken.None).ConfigureAwait(false);
                IList<Friend> loaded = isXboxAccount
                    ? await _xboxFriends.GetFriendsAsync(microsoft, config, CancellationToken.None).ConfigureAwait(false)
                    : new List<Friend>();
                IList<FriendRequest> requests = new List<FriendRequest>();
                if (isXboxAccount)
                {
                    try
                    {
                        requests = await _xboxFriends.GetFriendRequestsAsync(microsoft, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch
                    {
                    }
                }

                bool applied = false;
                RunOnUi(() =>
                {
                    if (version == _friendsLoadVersion && ReferenceEquals(CurrentAccount, accountSnapshot))
                    {
                        Friends = loaded ?? new List<Friend>();
                        FriendRequests = requests ?? new List<FriendRequest>();
                        if (reportStatus)
                        {
                            SetStatus(StatusKind.Ready);
                        }

                        applied = true;
                    }
                });
                return applied;
            }
            catch (Exception ex)
            {
                if (reportError)
                {
                    RunOnUi(() =>
                    {
                        if (version == _friendsLoadVersion && ReferenceEquals(CurrentAccount, accountSnapshot))
                        {
                            SetError(ex.Message);
                        }
                    });
                }

                return false;
            }
        }

        private Task OpenMultiplayerSettingsAsync()
        {
            RunOnUi(() =>
            {
                if (OpenMultiplayerSettingsRequested != null)
                {
                    OpenMultiplayerSettingsRequested();
                }
            });
            return Task.CompletedTask;
        }

        private async Task RespondFriendRequestAsync(FriendRequest request, bool accept)
        {
            IAccount accountSnapshot = CurrentAccount;
            var microsoft = accountSnapshot as MicrosoftAccount;
            if (IsBusy || request == null || microsoft == null)
            {
                return;
            }

            RunOnUi(() => IsBusy = true);
            try
            {
                await _xboxFriends.RespondFriendRequestAsync(microsoft, request.Xuid, accept, CancellationToken.None).ConfigureAwait(false);
                bool refreshed = await LoadFriendsCoreAsync(accountSnapshot, false, true).ConfigureAwait(false);
                if (refreshed)
                {
                    RunOnUi(() =>
                    {
                        if (ReferenceEquals(CurrentAccount, accountSnapshot))
                        {
                            SetStatus(accept ? StatusKind.FriendAdded : StatusKind.Ready);
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                RunOnUi(() =>
                {
                    if (ReferenceEquals(CurrentAccount, accountSnapshot))
                    {
                        SetError(ex.Message);
                    }
                });
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        private async Task AddFriendAsync()
        {
            IAccount accountSnapshot = CurrentAccount;
            var microsoft = accountSnapshot as MicrosoftAccount;
            if (IsBusy || !CanAddXboxFriend || microsoft == null)
            {
                return;
            }

            string gamertag = (NewFriendGamertag ?? string.Empty).Trim();
            if (gamertag.Length == 0)
            {
                SetError(L.MultiplayerUi.FriendInvalidGamertag);
                return;
            }

            RunOnUi(() => IsBusy = true);
            try
            {
                XboxFriendAddResult result = await _xboxFriends.AddFriendByGamertagAsync(microsoft, gamertag, CancellationToken.None).ConfigureAwait(false);
                bool refreshed = false;
                bool stillCurrent = ReferenceEquals(CurrentAccount, accountSnapshot);
                RunOnUi(() =>
                {
                    stillCurrent = ReferenceEquals(CurrentAccount, accountSnapshot);
                    if (stillCurrent)
                    {
                        NewFriendGamertag = string.Empty;
                        NewFriendXuid = string.Empty;
                    }
                });
                if (stillCurrent)
                {
                    refreshed = await LoadFriendsCoreAsync(accountSnapshot, false, true).ConfigureAwait(false);
                    RunOnUi(() =>
                    {
                        if (refreshed && ReferenceEquals(CurrentAccount, accountSnapshot))
                        {
                            SetStatus(result != null && result.IsFriend ? StatusKind.FriendAdded : StatusKind.FriendRequestSent);
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                RunOnUi(() =>
                {
                    if (ReferenceEquals(CurrentAccount, accountSnapshot))
                    {
                        SetError(ex.Message);
                    }
                });
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        private async Task RemoveFriendAsync(Friend friend)
        {
            if (IsBusy || friend == null || !CanManageFriends)
            {
                return;
            }

            try
            {
                _friendStore.Remove(friend.Xuid, friend.Gamertag);
                if (SelectedFriend != null &&
                    (( !string.IsNullOrEmpty(friend.Xuid) && string.Equals(SelectedFriend.Xuid, friend.Xuid, StringComparison.OrdinalIgnoreCase)) ||
                     string.Equals(SelectedFriend.Gamertag, friend.Gamertag, StringComparison.OrdinalIgnoreCase)))
                {
                    _dispatcher.Post(() => SelectedFriend = null);
                }

                await LoadFriendsAsync().ConfigureAwait(false);
                SetStatus(StatusKind.FriendRemoved);
            }
            catch (Exception ex)
            {
                SetError(ex.Message);
            }
        }

        private async Task CreateBackendRoomAsync()
        {
            if (Backend == null)
            {
                RunOnUi(() => SetError(L.MultiplayerUi.NoAccount));
                return;
            }

            if (string.IsNullOrWhiteSpace(RoomCode) || string.IsNullOrWhiteSpace(VirtualAddress)
                || Port < 1 || Port > 65535 || string.IsNullOrWhiteSpace(WorldName))
            {
                RunOnUi(() => SetError(L.MultiplayerUi.OperationFailed));
                return;
            }

            RunOnUi(() =>
            {
                IsBusy = true;
                SetStatus(StatusKind.CreatingRoom);
            });
            AppendLog(L.MultiplayerUi.LogCreating);
            try
            {
                var options = new RoomOptions
                {
                    SessionName = string.IsNullOrWhiteSpace(SessionName) ? null : SessionName.Trim(),
                    Code = RoomCode.Trim(),
                    VirtualAddress = VirtualAddress.Trim(),
                    Port = Port,
                    WorldName = WorldName.Trim(),
                    JoinRestriction = JoinRestriction,
                    ConnectionId = string.IsNullOrWhiteSpace(ConnectionId) ? null : ConnectionId.Trim(),
                    SubscriptionId = string.IsNullOrWhiteSpace(SubscriptionId) ? null : SubscriptionId.Trim(),
                };
                Room room = await Backend.CreateRoomAsync(options, CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    CurrentRoom = room;
                    LastInvite = null;
                    InviteUri = string.Empty;
                    SetStatus(StatusKind.RoomCreated);
                });
                AppendLog(L.MultiplayerUi.LogCreated);
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        internal async Task InviteFriendAsync(Friend friend)
        {
            var account = CurrentAccount as MicrosoftAccount;
            if (account == null || !IsXboxAccount || friend == null || !friend.CanInvite || !HasP2pRoomCode)
            {
                RunOnUi(() => SetError(L.MultiplayerUi.FriendCannotInvite));
                return;
            }

            if (!FriendStore.IsValidXuid(friend.Xuid))
            {
                RunOnUi(() => SetError(L.MultiplayerUi.FriendInvalidXuid));
                return;
            }

            XboxInviteConfig config = XboxInviteConfig.Load(_settings);
            if (!config.IsValid)
            {
                RunOnUi(() => SetError(L.Multiplayer.InviteConfigMissing));
                return;
            }

            RunOnUi(() =>
            {
                IsBusy = true;
                SetStatus(StatusKind.Inviting);
            });
            AppendLog(L.MultiplayerUi.LogInviting);
            try
            {
                MultiplayerInvite invite = await _xboxFriends.SendInviteAsync(account, config, P2pRoomCode, friend.Xuid, CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    LastInvite = invite;
                    InviteHandleId = invite.HandleId ?? string.Empty;
                    SetStatus(StatusKind.InviteSent);
                });
                AppendLog(L.MultiplayerUi.LogInvited);
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        internal async Task PullInviteAsync()
        {
            var account = CurrentAccount as MicrosoftAccount;
            if (account == null || !IsXboxAccount || string.IsNullOrWhiteSpace(InviteHandleInput))
            {
                RunOnUi(() => SetError(L.MultiplayerUi.InvalidInvite));
                return;
            }

            RunOnUi(() =>
            {
                IsBusy = true;
                SetStatus(StatusKind.Accepting);
            });
            try
            {
                string code = await _xboxFriends.ResolveInviteRoomCodeAsync(account, InviteHandleInput.Trim(), CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    ActivationUri = code;
                    SetStatus(StatusKind.InviteCodeLoaded);
                });
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        private async Task AcceptInviteAsync(MultiplayerInvite invite)
        {
            if (Backend == null || invite == null)
            {
                RunOnUi(() => SetError(L.MultiplayerUi.InvalidInvite));
                return;
            }

            RunOnUi(() =>
            {
                IsBusy = true;
                SetStatus(StatusKind.Accepting);
            });
            AppendLog(L.MultiplayerUi.LogAccepting);
            try
            {
                Room room = await Backend.AcceptInviteAsync(invite, CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    CurrentRoom = room;
                    PendingInvite = null;
                    SetStatus(StatusKind.InviteAccepted);
                });
                AppendLog(L.MultiplayerUi.LogAccepted);
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        internal async Task ActivateInviteAsync()
        {
            await JoinP2pRoomAsync().ConfigureAwait(false);
        }

        internal async Task CloseRoomAsync()
        {
            if (IsP2pSessionActive)
            {
                await CloseP2pRoomAsync().ConfigureAwait(false);
                return;
            }

            await CloseBackendRoomAsync().ConfigureAwait(false);
        }

        private async Task CloseBackendRoomAsync()
        {
            if (Backend == null || CurrentRoom == null)
            {
                return;
            }

            SessionReference reference = CurrentRoom.Reference;
            RunOnUi(() =>
            {
                IsBusy = true;
                SetStatus(StatusKind.Closing);
            });
            AppendLog(L.MultiplayerUi.LogClosing);
            try
            {
                await Backend.CloseRoomAsync(reference, CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    CurrentRoom = null;
                    LastInvite = null;
                    InviteUri = string.Empty;
                    SetStatus(StatusKind.RoomClosed);
                });
                AppendLog(L.MultiplayerUi.LogClosed);
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        private async Task RegisterProtocolAsync()
        {
            RunOnUi(() =>
            {
                IsBusy = true;
                SetStatus(StatusKind.RegisteringProtocol);
            });
            try
            {
                bool registered = await _shell.RegisterProtocolAsync(MoonLauncherUriParser.Scheme).ConfigureAwait(false);
                RunOnUi(() => SetStatus(registered ? StatusKind.ProtocolRegistered : StatusKind.ProtocolUnavailable));
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetError(ex.Message));
            }
            finally
            {
                RunOnUi(() => IsBusy = false);
            }
        }

        private void CopyInviteHandle()
        {
            if (HasInviteHandleId)
            {
                CopyText(InviteHandleId, L.MultiplayerUi.CopyInviteHandle, L.MultiplayerUi.InviteHandleCopied);
            }
        }

        private void CopyInvite()
        {
            if (HasP2pRoomCode)
            {
                CopyText(P2pRoomCode, L.MultiplayerUi.CopyRoomCode, L.MultiplayerUi.RoomCodeCopied);
                return;
            }

            if (HasInviteUri)
            {
                CopyText(InviteUri, L.MultiplayerUi.CopyInvite, L.MultiplayerUi.InviteCopied);
            }
        }

        private void CopyOwnFriendCode()
        {
            if (HasOwnFriendCode)
            {
                CopyText(OwnFriendCode, L.MultiplayerUi.MyFriendCode, L.MultiplayerUi.FriendCodeCopied);
            }
        }

        private void CopyText(string text, string title, string message)
        {
            try
            {
                _clipboard.SetText(text);
                _notifications.Show(title, message);
            }
            catch (Exception)
            {
            }
        }

        private void AppendLog(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + message;
            _dispatcher.Post(() =>
            {
                _connectionLogBuffer.AppendLine(line);
                ConnectionLogText = _connectionLogBuffer.Snapshot();
            });
        }
    }
}
