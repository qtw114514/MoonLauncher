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
        public string CopyInviteLabel { get { return L.MultiplayerUi.CopyInvite; } }
        public string JoinRoomLabel { get { return L.MultiplayerUi.JoinRoom; } }
        public string ActivationUriLabel { get { return L.MultiplayerUi.ActivationUri; } }
        public string ActivationUriHint { get { return L.MultiplayerUi.ActivationUriHint; } }
        public string ActivateInviteLabel { get { return L.MultiplayerUi.ActivateInvite; } }
        public string AcceptInviteLabel { get { return L.MultiplayerUi.AcceptInvite; } }
        public string CloseRoomLabel { get { return L.MultiplayerUi.CloseRoom; } }
        public string ConnectionLogLabel { get { return L.MultiplayerUi.ConnectionLog; } }
        public string RegisterProtocolLabel { get { return L.MultiplayerUi.RegisterProtocol; } }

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
            RaisePropertyChanged("BackendDisplayName");
            RaisePropertyChanged("BackendStatusText");
            RaisePropertyChanged("StatusText");
            RaiseSectionProperties();
        }
    }
}
