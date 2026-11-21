using System;
using System.Globalization;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public sealed class ClockWidget : WidgetCore
    {
        private readonly Func<DateTime> _now;
        private DateTime _value;

        public ClockWidget()
            : this(null)
        {
        }

        public ClockWidget(Func<DateTime> now)
            : base(WidgetRegistry.ClockId, TimeSpan.FromSeconds(1))
        {
            _now = now ?? (() => DateTime.Now);
            _value = _now();
        }

        public override string Title
        {
            get { return L.Widgets.ClockTitle; }
        }

        public DateTime Value
        {
            get { return _value; }
        }

        public string TimeText
        {
            get { return _value.ToString("HH:mm:ss", CultureInfo.CurrentCulture); }
        }

        public string DateText
        {
            get { return _value.ToString("yyyy-MM-dd dddd", CultureInfo.CurrentCulture); }
        }

        public override Task TickAsync()
        {
            _value = _now();
            NotifyChanged();
            return Task.CompletedTask;
        }
    }
}
