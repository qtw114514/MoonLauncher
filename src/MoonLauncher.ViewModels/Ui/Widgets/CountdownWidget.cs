using System;
using System.Globalization;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public sealed class CountdownWidget : WidgetCore
    {
        public const string DateKey = "widgets.countdown.date";
        public const string TextKey = "widgets.countdown.text";

        private readonly IWidgetSettings _settings;
        private readonly Func<DateTime> _now;
        private string _targetDateText;
        private string _customText;
        private DateTime? _targetDate;
        private int _daysRemaining;
        private string _text = string.Empty;

        public CountdownWidget(IWidgetSettings settings)
            : this(settings, null)
        {
        }

        public CountdownWidget(IWidgetSettings settings, Func<DateTime> now)
            : base(WidgetRegistry.CountdownId, TimeSpan.FromMinutes(1))
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            _settings = settings;
            _now = now ?? (() => DateTime.Now);
            _targetDateText = settings.GetString(DateKey, string.Empty) ?? string.Empty;
            _customText = settings.GetString(TextKey, string.Empty) ?? string.Empty;
            _targetDate = ParseDate(_targetDateText);
            RefreshValue();
        }

        public override string Title
        {
            get { return L.Widgets.CountdownTitle; }
        }

        public string TargetDateText
        {
            get { return _targetDateText; }
            set
            {
                string text = value ?? string.Empty;
                if (_targetDateText == text)
                {
                    return;
                }

                DateTime? date = ParseDate(text);
                _targetDateText = date.HasValue ? date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : text;
                _targetDate = date;
                if (date.HasValue)
                {
                    _settings.Set(DateKey, _targetDateText);
                }

                RefreshValue();
                NotifyChanged();
            }
        }

        public string CustomText
        {
            get { return _customText; }
            set
            {
                string text = value ?? string.Empty;
                if (_customText == text)
                {
                    return;
                }

                _customText = text;
                _settings.Set(TextKey, text);
                NotifyChanged();
            }
        }

        public bool HasValidDate
        {
            get { return _targetDate.HasValue; }
        }

        public string ValidationMessage
        {
            get { return HasValidDate ? string.Empty : L.Widgets.CountdownInvalidDate; }
        }

        public int DaysRemaining
        {
            get { return _daysRemaining; }
        }

        public string Text
        {
            get { return _text; }
        }

        public override Task TickAsync()
        {
            RefreshValue();
            NotifyChanged();
            return Task.CompletedTask;
        }

        private void RefreshValue()
        {
            if (!_targetDate.HasValue)
            {
                _daysRemaining = 0;
                _text = ValidationMessage;
                return;
            }

            _daysRemaining = (_targetDate.Value.Date - _now().Date).Days;
            if (_daysRemaining == 0)
            {
                _text = L.Widgets.CountdownToday;
            }
            else if (_daysRemaining > 0)
            {
                _text = string.Format(L.Widgets.CountdownRemainingFormat, _daysRemaining);
            }
            else
            {
                _text = string.Format(L.Widgets.CountdownElapsedFormat, -_daysRemaining);
            }
        }

        private static DateTime? ParseDate(string text)
        {
            DateTime value;
            if (DateTime.TryParseExact(
                text,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out value))
            {
                return value;
            }

            return null;
        }
    }
}
