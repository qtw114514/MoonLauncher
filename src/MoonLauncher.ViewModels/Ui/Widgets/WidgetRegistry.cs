using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public sealed class WidgetRegistry
    {
        public const string ClockId = "clock";
        public const string LatestId = "latest";
        public const string CountdownId = "countdown";
        public const string PlaytimeId = "playtime";

        private const string SettingPrefix = "widgets.";

        private readonly IWidgetSettings _settings;
        private readonly Func<CancellationToken, Task<List<VersionEntry>>> _fetchVersions;
        private readonly IInstallService _installService;
        private readonly IPlaytimeSource _playtimeSource;
        private readonly Func<string> _selectedVersionId;

        public WidgetRegistry(
            IWidgetSettings settings,
            VersionList versionList,
            IInstallService installService,
            IPlaytimeSource playtimeSource,
            Func<string> selectedVersionId)
            : this(settings, FetchVersions(versionList), installService, playtimeSource, selectedVersionId)
        {
        }

        public WidgetRegistry(
            IWidgetSettings settings,
            Func<CancellationToken, Task<List<VersionEntry>>> fetchVersions,
            IInstallService installService,
            IPlaytimeSource playtimeSource,
            Func<string> selectedVersionId)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            if (fetchVersions == null)
            {
                throw new ArgumentNullException("fetchVersions");
            }

            if (installService == null)
            {
                throw new ArgumentNullException("installService");
            }

            _settings = settings;
            _fetchVersions = fetchVersions;
            _installService = installService;
            _playtimeSource = playtimeSource;
            _selectedVersionId = selectedVersionId;
        }

        public static string SettingKey(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentNullException("id");
            }

            return SettingPrefix + id;
        }

        public bool IsEnabled(string id)
        {
            return _settings.GetBool(SettingKey(id), DefaultEnabled(id));
        }

        public void SetEnabled(string id, bool enabled)
        {
            DefaultEnabled(id);
            _settings.Set(SettingKey(id), enabled);
        }

        public IList<WidgetOption> GetOptions()
        {
            return new List<WidgetOption>
            {
                new WidgetOption(this, ClockId),
                new WidgetOption(this, LatestId),
                new WidgetOption(this, CountdownId),
                new WidgetOption(this, PlaytimeId),
            };
        }

        public IList<WidgetCore> CreateEnabled()
        {
            var widgets = new List<WidgetCore>();
            if (IsEnabled(ClockId))
            {
                widgets.Add(new ClockWidget());
            }

            if (IsEnabled(LatestId))
            {
                widgets.Add(new LatestWidget(_fetchVersions, _installService));
            }

            if (IsEnabled(CountdownId))
            {
                widgets.Add(new CountdownWidget(_settings));
            }

            if (IsEnabled(PlaytimeId) && _playtimeSource != null)
            {
                widgets.Add(new PlaytimeWidget(_playtimeSource, _selectedVersionId));
            }

            return widgets;
        }

        private static bool DefaultEnabled(string id)
        {
            switch (id)
            {
                case ClockId:
                case LatestId:
                case CountdownId:
                    return true;
                case PlaytimeId:
                    return false;
                default:
                    throw new ArgumentException("Unknown widget id", "id");
            }
        }

        private static string TitleOf(string id)
        {
            switch (id)
            {
                case ClockId:
                    return L.Widgets.ClockTitle;
                case LatestId:
                    return L.Widgets.LatestTitle;
                case CountdownId:
                    return L.Widgets.CountdownTitle;
                case PlaytimeId:
                    return L.Widgets.PlaytimeTitle;
                default:
                    return string.Empty;
            }
        }

        private static Func<CancellationToken, Task<List<VersionEntry>>> FetchVersions(VersionList versionList)
        {
            if (versionList == null)
            {
                throw new ArgumentNullException("versionList");
            }

            return versionList.FetchAsync;
        }

        public sealed class WidgetOption
        {
            private readonly WidgetRegistry _registry;

            internal WidgetOption(WidgetRegistry registry, string id)
            {
                _registry = registry;
                Id = id;
            }

            public string Id { get; private set; }

            public string Title
            {
                get { return TitleOf(Id); }
            }

            public bool IsEnabled
            {
                get { return _registry.IsEnabled(Id); }
                set { _registry.SetEnabled(Id, value); }
            }
        }
    }
}
