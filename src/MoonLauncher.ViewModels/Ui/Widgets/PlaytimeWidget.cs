using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public sealed class PlaytimeWidget : WidgetCore
    {
        private readonly IPlaytimeSource _source;
        private readonly Func<string> _selectedVersionId;
        private string _versionId;
        private TimeSpan _duration;
        private bool _unavailable;

        public PlaytimeWidget(IPlaytimeSource source, Func<string> selectedVersionId)
            : base(WidgetRegistry.PlaytimeId, TimeSpan.FromSeconds(1))
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            _source = source;
            _selectedVersionId = selectedVersionId ?? (() => null);
        }

        public override string Title
        {
            get { return L.Widgets.PlaytimeTitle; }
        }

        public string VersionId
        {
            get { return _versionId; }
        }

        public TimeSpan Duration
        {
            get { return _duration; }
        }

        public string Text
        {
            get
            {
                if (string.IsNullOrEmpty(_versionId))
                {
                    return L.Widgets.PlaytimeNoVersion;
                }

                if (_unavailable)
                {
                    return L.Widgets.PlaytimeUnavailable;
                }

                return string.Format(
                    "{0:00}:{1:00}:{2:00}",
                    (long)_duration.TotalHours,
                    _duration.Minutes,
                    _duration.Seconds);
            }
        }

        public override async Task TickAsync()
        {
            _versionId = _selectedVersionId();
            if (string.IsNullOrEmpty(_versionId))
            {
                _duration = TimeSpan.Zero;
                _unavailable = false;
                NotifyChanged();
                return;
            }

            try
            {
                TimeSpan value = await _source.GetPlaytimeAsync(_versionId, CancellationToken.None).ConfigureAwait(false);
                _duration = value < TimeSpan.Zero ? TimeSpan.Zero : value;
                _unavailable = false;
            }
            catch
            {
                _duration = TimeSpan.Zero;
                _unavailable = true;
            }

            NotifyChanged();
        }
    }
}
