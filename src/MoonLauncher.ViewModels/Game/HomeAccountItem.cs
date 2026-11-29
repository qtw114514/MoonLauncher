using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Game
{
    public sealed class HomeAccountItem : ViewModelBase
    {
        private readonly HomeViewModel _owner;
        private byte[] _avatar;
        private bool _isCurrent;

        internal HomeAccountItem(HomeViewModel owner, IAccount account)
        {
            _owner = owner;
            Account = account;
            SelectCommand = new RelayCommand(() => _owner.SelectAccount(this), null);
            SelectSteveCommand = new RelayCommand(() => _owner.SetOfflineSkin(this, SkinService.Steve), null);
            SelectAlexCommand = new RelayCommand(() => _owner.SetOfflineSkin(this, SkinService.Alex), null);
            OpenSkinSiteCommand = new RelayCommand(() => _owner.OpenSkinSite(this), null);
        }

        public IAccount Account { get; private set; }
        public string UserName { get { return Account.UserName; } }
        public bool IsOffline { get { return Account.Kind == AccountKind.Offline; } }
        public bool IsYggdrasil { get { return Account.Kind == AccountKind.Yggdrasil; } }
        public bool IsCurrent { get { return _isCurrent; } }
        public byte[] Avatar { get { return _avatar; } }
        public bool HasAvatar { get { return _avatar != null && _avatar.Length > 0; } }
        public string ChangeSkinLabel { get { return L.AccountsUi.ChangeSkin; } }
        public string SteveSkinLabel { get { return L.AccountsUi.SkinSteve; } }
        public string AlexSkinLabel { get { return L.AccountsUi.SkinAlex; } }
        public string CurrentLabel { get { return L.AccountsUi.Current; } }
        public RelayCommand SelectCommand { get; private set; }
        public RelayCommand SelectSteveCommand { get; private set; }
        public RelayCommand SelectAlexCommand { get; private set; }
        public RelayCommand OpenSkinSiteCommand { get; private set; }

        public string TypeLabel
        {
            get
            {
                switch (Account.Kind)
                {
                    case AccountKind.Microsoft:
                        return L.AccountsUi.KindMicrosoft;
                    case AccountKind.Yggdrasil:
                        return L.AccountsUi.KindYggdrasil;
                    default:
                        return L.AccountsUi.KindOffline;
                }
            }
        }

        public void SetCurrent(bool value)
        {
            if (_isCurrent == value)
            {
                return;
            }

            _isCurrent = value;
            RaisePropertyChanged("IsCurrent");
        }

        public void SetAvatar(byte[] value)
        {
            _avatar = value;
            RaisePropertyChanged("Avatar");
            RaisePropertyChanged("HasAvatar");
        }
    }
}
