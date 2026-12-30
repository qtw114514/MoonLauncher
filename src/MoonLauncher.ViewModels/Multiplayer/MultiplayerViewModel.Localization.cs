using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Multiplayer
{
    public sealed partial class MultiplayerViewModel
    {
        public string Title { get { return L.MultiplayerUi.Title; } }
        public string TaowareSectionLabel { get { return L.MultiplayerUi.TaowareTitle; } }
        public string LanSectionLabel { get { return L.MultiplayerUi.LanTitle; } }
        public string ServerSectionLabel { get { return L.MultiplayerUi.ServerTitle; } }
        public string FriendsLabel { get { return L.MultiplayerUi.Friends; } }
        public string RefreshFriendsLabel { get { return L.MultiplayerUi.RefreshFriends; } }
        public string EmptyFriendsLabel { get { return L.MultiplayerUi.EmptyFriends; } }
        public string CreateRoomLabel { get { return L.MultiplayerUi.CreateRoom; } }
        public string SessionNameLabel { get { return L.MultiplayerUi.SessionName; } }
        public string RoomCodeLabel { get { return L.MultiplayerUi.RoomCode; } }
        public string VirtualAddressLabel { get { return L.MultiplayerUi.VirtualAddress; } }
        public string PortLabel { get { return L.MultiplayerUi.Port; } }
        public string WorldNameLabel { get { return L.MultiplayerUi.WorldName; } }
        public string JoinRestrictionLabel { get { return L.MultiplayerUi.JoinRestriction; } }
        public string ConnectionIdLabel { get { return L.MultiplayerUi.ConnectionId; } }
        public string SubscriptionIdLabel { get { return L.MultiplayerUi.SubscriptionId; } }
        public string InviteFriendLabel { get { return L.MultiplayerUi.InviteFriend; } }
        public string CopyInviteLabel { get { return HasP2pRoomCode ? L.MultiplayerUi.CopyRoomCode : L.MultiplayerUi.CopyInvite; } }
        public string JoinRoomLabel { get { return L.MultiplayerUi.JoinRoom; } }
        public string ActivationUriLabel { get { return L.MultiplayerUi.ActivationUri; } }
        public string ActivationUriHint { get { return L.MultiplayerUi.ActivationUriHint; } }
        public string ActivateInviteLabel { get { return L.MultiplayerUi.ActivateInvite; } }
        public string AcceptInviteLabel { get { return L.MultiplayerUi.AcceptInvite; } }
        public string CloseRoomLabel { get { return L.MultiplayerUi.CloseRoom; } }
        public string ConnectionLogLabel { get { return L.MultiplayerUi.ConnectionLog; } }
        public string RegisterProtocolLabel { get { return L.MultiplayerUi.RegisterProtocol; } }
        public string CoreTitleLabel { get { return L.MultiplayerUi.CoreTitle; } }
        public string CoreDownloadActionLabel { get { return L.MultiplayerUi.CoreDownloadAction; } }
        public string CoreDownloadLabel { get { return L.MultiplayerUi.CoreDownload; } }
        public string FriendSearchPlaceholder { get { return L.MultiplayerUi.FriendSearchPlaceholder; } }
        public string FriendSearchEmptyLabel { get { return L.MultiplayerUi.FriendSearchEmpty; } }
        public string FriendOnlineLabel { get { return L.MultiplayerUi.FriendOnline; } }
        public string FriendOfflineLabel { get { return L.MultiplayerUi.FriendOffline; } }
        public string AddFriendLabel { get { return L.MultiplayerUi.AddFriend; } }
        public string MyFriendCodeLabel { get { return L.MultiplayerUi.MyFriendCode; } }
        public string FriendRequestsButtonLabel { get { return L.MultiplayerUi.FriendRequestsLabel; } }
        public string FriendRequestsEmptyLabel { get { return L.MultiplayerUi.FriendRequestsEmpty; } }
        public string AcceptFriendRequestLabel { get { return L.MultiplayerUi.AcceptFriendRequest; } }
        public string DeclineFriendRequestLabel { get { return L.MultiplayerUi.DeclineFriendRequest; } }
        public string CopyFriendCodeLabel { get { return L.MultiplayerUi.CopyFriendCode; } }
        public string AddFriendGamertagPlaceholder { get { return L.MultiplayerUi.AddFriendGamertagPlaceholder; } }
        public string AddFriendXuidPlaceholder { get { return L.MultiplayerUi.AddFriendXuidPlaceholder; } }
        public string RemoveFriendLabel { get { return L.MultiplayerUi.RemoveFriend; } }
        public string NoInstanceStateLabel { get { return L.MultiplayerUi.NoInstanceState; } }
        public string RoomCreatedLabel { get { return L.MultiplayerUi.RoomCreated; } }
        public string RoomDisclaimerLabel { get { return L.MultiplayerUi.RoomDisclaimer; } }
        public string LaunchInstanceLabel { get { return L.MultiplayerUi.LaunchInstance; } }
        public string LaunchGameLabel { get { return L.MultiplayerUi.LaunchGame; } }
        public string NoInstanceSelectedLabel { get { return L.MultiplayerUi.NoInstanceSelected; } }
        public string JoinInviteLabel { get { return L.MultiplayerUi.JoinInviteLabel; } }
        public string JoinInvitePlaceholder { get { return L.MultiplayerUi.JoinInvitePlaceholder; } }
        public string JoinInviteHintLabel { get { return L.MultiplayerUi.JoinInviteHint; } }
        public string LogNotConnectedLabel { get { return L.MultiplayerUi.LogNotConnected; } }
        public string MultiplayerSettingsLabel { get { return L.MultiplayerUi.MultiplayerSettings; } }
        public string PlaceholderTagLabel { get { return L.MultiplayerUi.PlaceholderTag; } }
        public string ReceivedManifestsLabel { get { return L.MultiplayerUi.ReceivedManifests; } }
        public string EmptyManifestsLabel { get { return L.MultiplayerUi.EmptyManifests; } }
        public string DirectConnectAddressLabel { get { return L.MultiplayerUi.DirectConnectAddress; } }
        public string PlayersLabel { get { return L.MultiplayerUi.Players; } }
        public string CopyInviteHandleLabel { get { return L.MultiplayerUi.CopyInviteHandle; } }
        public string PullInviteLabel { get { return L.MultiplayerUi.PullInvite; } }
        public string InviteHandlePlaceholder { get { return L.MultiplayerUi.InviteHandlePlaceholder; } }
        public string XboxInviteConfigHintText { get { return L.Multiplayer.InviteConfigMissing; } }
        public string FriendsSummaryText
        {
            get
            {
                int online = 0;
                foreach (Friend friend in Friends)
                {
                    if (friend.IsOnline)
                    {
                        online++;
                    }
                }

                return string.Format(L.MultiplayerUi.FriendsSummary, online, Friends.Count);
            }
        }
        public string RefreshServersLabel { get { return L.MultiplayerUi.RefreshServers; } }
        public string AddServerLabel { get { return L.MultiplayerUi.AddServer; } }
        public string RemoveServerLabel { get { return L.MultiplayerUi.RemoveServer; } }
        public string JoinServerLabel { get { return L.MultiplayerUi.JoinServer; } }
        public string ServerListLoadingLabel { get { return L.MultiplayerUi.ServerListLoading; } }
        public string ServerListAttributionLabel { get { return L.MultiplayerUi.ServerListAttribution; } }
        public string ServerListEmptyLabel { get { return L.MultiplayerUi.ServerListEmpty; } }
        public string AddServerNamePlaceholder { get { return L.MultiplayerUi.AddServerNamePlaceholder; } }
        public string AddServerAddressPlaceholder { get { return L.MultiplayerUi.AddServerAddressPlaceholder; } }
        public string ServerSearchPlaceholderLabel { get { return L.MultiplayerUi.ServerListSearchPlaceholder; } }
        public string CopyServerAddressLabel { get { return L.MultiplayerUi.ServerCopyAddress; } }
        public string OpenServerDetailLabel { get { return L.MultiplayerUi.ServerOpenDetail; } }

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("TaowareSectionLabel");
            RaisePropertyChanged("LanSectionLabel");
            RaisePropertyChanged("ServerSectionLabel");
            RaisePropertyChanged("FriendsLabel");
            RaisePropertyChanged("RefreshFriendsLabel");
            RaisePropertyChanged("EmptyFriendsLabel");
            RaisePropertyChanged("CreateRoomLabel");
            RaisePropertyChanged("SessionNameLabel");
            RaisePropertyChanged("RoomCodeLabel");
            RaisePropertyChanged("VirtualAddressLabel");
            RaisePropertyChanged("PortLabel");
            RaisePropertyChanged("WorldNameLabel");
            RaisePropertyChanged("JoinRestrictionLabel");
            RaisePropertyChanged("ConnectionIdLabel");
            RaisePropertyChanged("SubscriptionIdLabel");
            RaisePropertyChanged("InviteFriendLabel");
            RaisePropertyChanged("CopyInviteLabel");
            RaisePropertyChanged("JoinRoomLabel");
            RaisePropertyChanged("ActivationUriLabel");
            RaisePropertyChanged("ActivationUriHint");
            RaisePropertyChanged("ActivateInviteLabel");
            RaisePropertyChanged("AcceptInviteLabel");
            RaisePropertyChanged("CloseRoomLabel");
            RaisePropertyChanged("ConnectionLogLabel");
            RaisePropertyChanged("RegisterProtocolLabel");
            RaisePropertyChanged("CoreTitleLabel");
            RaisePropertyChanged("CoreDownloadActionLabel");
            RaisePropertyChanged("CoreDownloadLabel");
            RaisePropertyChanged("FriendSearchPlaceholder");
            RaisePropertyChanged("FriendSearchEmptyLabel");
            RaisePropertyChanged("FriendOnlineLabel");
            RaisePropertyChanged("FriendOfflineLabel");
            RaisePropertyChanged("AddFriendLabel");
            RaisePropertyChanged("MyFriendCodeLabel");
            RaisePropertyChanged("FriendRequestsButtonLabel");
            RaisePropertyChanged("FriendRequestsEmptyLabel");
            RaisePropertyChanged("AcceptFriendRequestLabel");
            RaisePropertyChanged("DeclineFriendRequestLabel");
            RaisePropertyChanged("FriendRequestsTitle");
            RaisePropertyChanged("CopyFriendCodeLabel");
            RaisePropertyChanged("AddFriendGamertagPlaceholder");
            RaisePropertyChanged("AddFriendXuidPlaceholder");
            RaisePropertyChanged("RemoveFriendLabel");
            RaisePropertyChanged("NoInstanceStateLabel");
            RaisePropertyChanged("RoomCreatedLabel");
            RaisePropertyChanged("RoomDisclaimerLabel");
            RaisePropertyChanged("LaunchInstanceLabel");
            RaisePropertyChanged("LaunchGameLabel");
            RaisePropertyChanged("NoInstanceSelectedLabel");
            RaisePropertyChanged("JoinInviteLabel");
            RaisePropertyChanged("JoinInvitePlaceholder");
            RaisePropertyChanged("JoinInviteHintLabel");
            RaisePropertyChanged("LogNotConnectedLabel");
            RaisePropertyChanged("MultiplayerSettingsLabel");
            RaisePropertyChanged("PlaceholderTagLabel");
            RaisePropertyChanged("ReceivedManifestsLabel");
            RaisePropertyChanged("EmptyManifestsLabel");
            RaisePropertyChanged("DirectConnectAddressLabel");
            RaisePropertyChanged("PlayersLabel");
            RaisePropertyChanged("RefreshServersLabel");
            RaisePropertyChanged("AddServerLabel");
            RaisePropertyChanged("RemoveServerLabel");
            RaisePropertyChanged("JoinServerLabel");
            RaisePropertyChanged("ServerListLoadingLabel");
            RaisePropertyChanged("ServerListAttributionLabel");
            RaisePropertyChanged("ServerListEmptyLabel");
            RaisePropertyChanged("AddServerNamePlaceholder");
            RaisePropertyChanged("AddServerAddressPlaceholder");
            RaisePropertyChanged("ServerSearchPlaceholderLabel");
            RaisePropertyChanged("CopyServerAddressLabel");
            RaisePropertyChanged("OpenServerDetailLabel");
            RaisePropertyChanged("CoreTitleText");
            RaisePropertyChanged("CoreActionText");
            RaisePropertyChanged("P2pStatusText");
            RaisePropertyChanged("P2pScanHintText");
            RaisePropertyChanged("P2pFailureDetail");
            RaisePropertyChanged("SelectedInstanceName");
            RaisePropertyChanged("BackendDisplayName");
            RaisePropertyChanged("BackendStatusText");
            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("CopyInviteHandleLabel");
            RaisePropertyChanged("PullInviteLabel");
            RaisePropertyChanged("InviteHandlePlaceholder");
            RaisePropertyChanged("XboxInviteConfigHintText");
            RaisePropertyChanged("EmptyFriendsText");
            RaisePropertyChanged("FriendsSummaryText");
            RaiseSectionProperties();
        }
    }
}
