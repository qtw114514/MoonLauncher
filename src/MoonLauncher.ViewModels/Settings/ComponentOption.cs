using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed class ComponentOption : ViewModelBase
    {
        private readonly SettingsViewModel _owner;

        internal ComponentOption(SettingsViewModel owner, string id)
        {
            _owner = owner;
            Id = id;
        }

        public string Id { get; private set; }

        public string Label
        {
            get
            {
                switch (Id)
                {
                    case "clock":
                        return L.Widgets.ClockTitle;
                    case "latest":
                        return L.Widgets.LatestTitle;
                    case "countdown":
                        return L.Widgets.CountdownTitle;
                    default:
                        return L.Widgets.PlaytimeTitle;
                }
            }
        }

        public bool Enabled
        {
            get { return _owner.GetComponentEnabled(Id); }
            set { _owner.SetComponentEnabled(Id, value); }
        }

        internal void Refresh()
        {
            RaisePropertyChanged("Label");
            RaisePropertyChanged("Enabled");
        }
    }
}
