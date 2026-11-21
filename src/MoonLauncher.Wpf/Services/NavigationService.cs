using System;
using System.Collections.Generic;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Wpf.Services
{
    // VM 侧导航栈；UI 层只消费 CurrentPageChanged 刷新呈现
    public sealed class NavigationService : INavigationService
    {
        private readonly List<string> _stack = new List<string>();
        private string _current;

        public event Action CurrentPageChanged;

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
            if (string.Equals(pageKey, _current, StringComparison.Ordinal))
            {
                return;
            }

            if (_current != null)
            {
                _stack.Add(_current);
            }

            _current = pageKey;
            RaiseChanged();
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
