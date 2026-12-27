using System;
using System.Collections.Generic;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class NavigationService : INavigationService
    {
        private readonly List<string> _stack = new List<string>();
        private string _current;

        public event Action CurrentPageChanged;

        public Action WidgetsSectionRedirect { get; set; }

        public string CurrentPageKey
        {
            get { return _current; }
        }

        public bool CanGoBack
        {
            get { return _stack.Count > 0; }
        }

        public void NavigateTo(string pageKey)
        {
            bool fromWidgets = string.Equals(pageKey, PageKeys.Widgets, StringComparison.Ordinal);
            if (fromWidgets)
            {
                pageKey = PageKeys.Settings;
            }

            if (string.Equals(pageKey, _current, StringComparison.Ordinal))
            {
                if (fromWidgets && WidgetsSectionRedirect != null)
                {
                    WidgetsSectionRedirect();
                }
                return;
            }

            if (_current != null)
            {
                _stack.Add(_current);
            }

            _current = pageKey;
            RaiseChanged();
            if (fromWidgets && WidgetsSectionRedirect != null)
            {
                WidgetsSectionRedirect();
            }
        }

        public void Back()
        {
            if (_stack.Count == 0)
            {
                return;
            }

            _current = _stack[_stack.Count - 1];
            _stack.RemoveAt(_stack.Count - 1);
            RaiseChanged();
        }

        private void RaiseChanged()
        {
            var handler = CurrentPageChanged;
            if (handler != null)
            {
                handler();
            }
        }
    }
}
