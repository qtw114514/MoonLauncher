using System;
using System.Collections.Generic;
using System.ComponentModel;
using MoonLauncher.Tui.Themes;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views
{
    internal abstract class PageView : View
    {
        private readonly List<(INotifyPropertyChanged Source, PropertyChangedEventHandler Handler)> _subscriptions =
            new List<(INotifyPropertyChanged, PropertyChangedEventHandler)>();
        private bool _isUpdating;

        protected PageView()
        {
            X = 0;
            Y = 0;
            Width = Dim.Fill();
            Height = Dim.Fill();
            CanFocus = true;
            ColorScheme = TuiTheme.Canvas;
        }

        protected bool IsUpdating
        {
            get { return _isUpdating; }
        }

        protected void RunUpdating(Action action)
        {
            if (_isUpdating)
            {
                return;
            }

            _isUpdating = true;
            try
            {
                action();
            }
            finally
            {
                _isUpdating = false;
            }
        }

        protected void Subscribe(INotifyPropertyChanged source, PropertyChangedEventHandler handler)
        {
            if (source == null || handler == null)
            {
                return;
            }

            source.PropertyChanged += handler;
            _subscriptions.Add((source, handler));
        }

        public virtual void ApplyTheme()
        {
            ColorScheme = TuiTheme.Canvas;
            SetNeedsDraw();
        }

        protected static void ApplyCardTreeTheme(View card)
        {
            card.ColorScheme = TuiTheme.Card;
            foreach (View child in card.Subviews)
            {
                if (child is OptionPicker || child is TextField)
                {
                    child.ColorScheme = TuiTheme.Input;
                }
                else if (child is ListView)
                {
                    child.ColorScheme = TuiTheme.List;
                }
                else if (child is Button)
                {
                    child.ColorScheme = TuiTheme.SecondaryButton;
                }
                else if (child is LineView)
                {
                    child.ColorScheme = TuiTheme.Muted;
                }
                else if (child is FrameView nested)
                {
                    ApplyCardTreeTheme(nested);
                }
                else
                {
                    child.ColorScheme = TuiTheme.Card;
                }
            }
        }

        public virtual void RefreshAll()
        {
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                for (int i = 0; i < _subscriptions.Count; i++)
                {
                    _subscriptions[i].Source.PropertyChanged -= _subscriptions[i].Handler;
                }

                _subscriptions.Clear();
            }

            base.Dispose(disposing);
        }
    }
}
