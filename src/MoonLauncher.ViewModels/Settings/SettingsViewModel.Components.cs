using System;
using System.Collections.Generic;
using MoonLauncher.ViewModels.Ui.Widgets;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private IList<ComponentOption> _componentOptions;
        private bool _clockEnabled;
        private bool _latestEnabled;
        private bool _countdownEnabled;
        private bool _playtimeEnabled;

        public IList<ComponentOption> ComponentOptions
        {
            get { return _componentOptions; }
        }

        public bool ClockEnabled
        {
            get { return _clockEnabled; }
            set { SetComponentEnabled(WidgetRegistry.ClockId, value); }
        }

        public bool LatestEnabled
        {
            get { return _latestEnabled; }
            set { SetComponentEnabled(WidgetRegistry.LatestId, value); }
        }

        public bool CountdownEnabled
        {
            get { return _countdownEnabled; }
            set { SetComponentEnabled(WidgetRegistry.CountdownId, value); }
        }

        public bool PlaytimeEnabled
        {
            get { return _playtimeEnabled; }
            set { SetComponentEnabled(WidgetRegistry.PlaytimeId, value); }
        }

        private void InitializeComponents()
        {
            _clockEnabled = _settings.GetBool(WidgetRegistry.SettingKey(WidgetRegistry.ClockId), true);
            _latestEnabled = _settings.GetBool(WidgetRegistry.SettingKey(WidgetRegistry.LatestId), true);
            _countdownEnabled = _settings.GetBool(WidgetRegistry.SettingKey(WidgetRegistry.CountdownId), true);
            _playtimeEnabled = _settings.GetBool(WidgetRegistry.SettingKey(WidgetRegistry.PlaytimeId), false);
            _componentOptions = new List<ComponentOption>
            {
                new ComponentOption(this, WidgetRegistry.ClockId),
                new ComponentOption(this, WidgetRegistry.LatestId),
                new ComponentOption(this, WidgetRegistry.CountdownId),
                new ComponentOption(this, WidgetRegistry.PlaytimeId),
            };
        }

        internal bool GetComponentEnabled(string id)
        {
            switch (id)
            {
                case WidgetRegistry.ClockId:
                    return ClockEnabled;
                case WidgetRegistry.LatestId:
                    return LatestEnabled;
                case WidgetRegistry.CountdownId:
                    return CountdownEnabled;
                case WidgetRegistry.PlaytimeId:
                    return PlaytimeEnabled;
                default:
                    throw new ArgumentException("Unknown component id", "id");
            }
        }

        internal void SetComponentEnabled(string id, bool enabled)
        {
            bool changed;
            switch (id)
            {
                case WidgetRegistry.ClockId:
                    changed = SetComponentField(ref _clockEnabled, enabled, "ClockEnabled");
                    break;
                case WidgetRegistry.LatestId:
                    changed = SetComponentField(ref _latestEnabled, enabled, "LatestEnabled");
                    break;
                case WidgetRegistry.CountdownId:
                    changed = SetComponentField(ref _countdownEnabled, enabled, "CountdownEnabled");
                    break;
                case WidgetRegistry.PlaytimeId:
                    changed = SetComponentField(ref _playtimeEnabled, enabled, "PlaytimeEnabled");
                    break;
                default:
                    throw new ArgumentException("Unknown component id", "id");
            }

            if (!changed)
            {
                return;
            }

            _settings.Set(WidgetRegistry.SettingKey(id), enabled);
            RefreshComponentOptions();
        }

        private bool SetComponentField(ref bool field, bool value, string propertyName)
        {
            if (field == value)
            {
                return false;
            }

            field = value;
            RaisePropertyChanged(propertyName);
            return true;
        }

        private void RefreshComponentOptions()
        {
            if (_componentOptions == null)
            {
                return;
            }

            foreach (ComponentOption option in _componentOptions)
            {
                option.Refresh();
            }
        }
    }
}
