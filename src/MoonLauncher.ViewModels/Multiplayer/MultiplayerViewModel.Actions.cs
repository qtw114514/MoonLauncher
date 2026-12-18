using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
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

        private async Task LoadFriendsAsync()
        {
            if (Backend == null || IsBusy)
            {
                return;
            }

            RunOnUi(() =>
            {
                IsBusy = true;
                SetStatus(StatusKind.LoadingFriends);
            });
            try
            {
                IList<Friend> friends = await Backend.GetFriendsAsync(CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    Friends = friends ?? new List<Friend>();
                    SetStatus(StatusKind.Ready);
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

        private async Task InviteFriendAsync(Friend friend)
        {
            if (Backend == null || CurrentRoom == null || friend == null)
            {
                RunOnUi(() => SetError(L.MultiplayerUi.FriendCannotInvite));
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
                MultiplayerInvite invite = await Backend.InviteAsync(CurrentRoom.Reference, friend.Xuid, CancellationToken.None).ConfigureAwait(false);
                string uri = MoonLauncherUriParser.CreateInviteUri(invite);
                RunOnUi(() =>
                {
                    LastInvite = invite;
                    InviteUri = uri;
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
