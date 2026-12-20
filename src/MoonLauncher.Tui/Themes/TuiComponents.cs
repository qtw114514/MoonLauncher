using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Text;
using System.Windows.Input;
using Terminal.Gui;

namespace MoonLauncher.Tui.Themes
{
    internal static class TuiComponents
    {
        public const string BrandGlyph = "☽";
        public const string ActiveDot = "•";
        public const string InactiveDot = "·";
        public const string BulletArrow = "▸";
        public const string ExpandedArrow = "▾";
        public const string CheckGlyph = "✓";
        public const string CrossGlyph = "✗";
        public const string SeparatorDot = " · ";

        public static FrameView CreateCard(string title)
        {
            var frame = new FrameView
            {
                Title = title ?? string.Empty,
                BorderStyle = LineStyle.Rounded,
                ColorScheme = TuiTheme.Card,
            };
            frame.Padding.Thickness = new Thickness(1, 0, 1, 0);
            return frame;
        }

        public static FrameView CreateSubtleCard(string title)
        {
            var frame = new FrameView
            {
                Title = title ?? string.Empty,
                BorderStyle = LineStyle.Single,
                ColorScheme = TuiTheme.SubtleCard,
            };
            frame.Padding.Thickness = new Thickness(1, 0, 1, 0);
            return frame;
        }

        public static FrameView CreateRail(string title, int width)
        {
            var rail = new FrameView
            {
                Title = title ?? string.Empty,
                X = 0,
                Y = 0,
                Width = width,
                Height = Dim.Fill(),
                BorderStyle = LineStyle.Rounded,
                ColorScheme = TuiTheme.Sidebar,
            };
            rail.Padding.Thickness = new Thickness(1, 0, 1, 0);
            return rail;
        }

        public static LineView CreateHorizontalDivider()
        {
            return new LineView
            {
                Orientation = Orientation.Horizontal,
                LineRune = new Rune('─'),
                Width = Dim.Fill(),
                Height = 1,
                ColorScheme = TuiTheme.Muted,
            };
        }

        public static Button CreatePrimaryButton(string text, Action onClick)
        {
            var button = new Button
            {
                Text = text ?? string.Empty,
                ColorScheme = TuiTheme.PrimaryButton,
                ShadowStyle = ShadowStyle.None,
            };
            button.Accepting += (sender, args) =>
            {
                args.Cancel = true;
                onClick?.Invoke();
            };
            return button;
        }

        public static Button CreateSecondaryButton(string text, Action onClick)
        {
            var button = new Button
            {
                Text = text ?? string.Empty,
                ColorScheme = TuiTheme.SecondaryButton,
                ShadowStyle = ShadowStyle.None,
            };
            button.Accepting += (sender, args) =>
            {
                args.Cancel = true;
                onClick?.Invoke();
            };
            return button;
        }

        public static Button CreateDangerButton(string text, Action onClick)
        {
            var button = new Button
            {
                Text = text ?? string.Empty,
                ColorScheme = TuiTheme.DangerButton,
                ShadowStyle = ShadowStyle.None,
            };
            button.Accepting += (sender, args) =>
            {
                args.Cancel = true;
                onClick?.Invoke();
            };
            return button;
        }

        public static Button CreateNavButton(string text, bool active, Action onClick)
        {
            var button = new Button
            {
                Text = FormatNavLabel(text, active),
                NoDecorations = true,
                NoPadding = true,
                ShadowStyle = ShadowStyle.None,
                ColorScheme = active ? TuiTheme.ActiveTab : TuiTheme.InactiveTab,
            };
            button.Accepting += (sender, args) =>
            {
                args.Cancel = true;
                onClick?.Invoke();
            };
            return button;
        }

        public static string FormatNavLabel(string text, bool active)
        {
            string label = text ?? string.Empty;
            return active ? " " + BulletArrow + " " + label + " " : "   " + label + " ";
        }

        public static string FormatTabLabel(string text, bool active)
        {
            string label = text ?? string.Empty;
            return active ? " " + ActiveDot + " " + label + " " : " " + label + " ";
        }

        public static TextField CreateInput(string caption = null, bool secret = false)
        {
            var field = new TextField
            {
                ColorScheme = TuiTheme.Input,
                Secret = secret,
            };
            if (!string.IsNullOrEmpty(caption))
            {
                field.Caption = caption;
            }

            return field;
        }

        public static ListView CreateListView()
        {
            var list = new ListView
            {
                ColorScheme = TuiTheme.List,
                AllowsMarking = false,
                AllowsMultipleSelection = false,
            };
            return list;
        }

        public static View CreateScrollContainer(ColorScheme scheme)
        {
            var view = new View
            {
                ColorScheme = scheme,
                CanFocus = true,
                ContentSizeTracksViewport = false,
                ViewportSettings = ViewportSettings.ClearContentOnly,
            };
            view.VerticalScrollBar.Visible = true;
            view.VerticalScrollBar.AutoShow = true;
            view.MouseWheel += (sender, args) =>
            {
                if (args.Flags.HasFlag(MouseFlags.WheeledUp))
                {
                    view.ScrollVertical(-2);
                    args.Handled = true;
                }
                else if (args.Flags.HasFlag(MouseFlags.WheeledDown))
                {
                    view.ScrollVertical(2);
                    args.Handled = true;
                }
            };
            return view;
        }

        public static void UpdateScrollContentHeight(View container, int contentHeight)
        {
            int width = Math.Max(40, container.Viewport.Width);
            int height = Math.Max(contentHeight, container.Viewport.Height);
            container.SetContentSize(new Size(width, height));
        }

        public static void SetListItems(ListView listView, IList<string> items, int selectedIndex)
        {
            var source = new ObservableCollection<string>();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    source.Add(items[i] ?? string.Empty);
                }
            }

            listView.SetSource(source);
            int selected = NormalizeListSelection(selectedIndex, source.Count);
            if (listView.SelectedItem != selected)
            {
                listView.SelectedItem = selected;
            }
        }

        internal static int NormalizeListSelection(int selectedIndex, int itemCount)
        {
            if (selectedIndex < 0 || itemCount == 0)
            {
                return -1;
            }

            return selectedIndex >= itemCount ? itemCount - 1 : selectedIndex;
        }

        public static void SetComboItems(ComboBox comboBox, IList<string> items, int selectedIndex)
        {
            var source = new ObservableCollection<string>();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    source.Add(items[i] ?? string.Empty);
                }
            }

            comboBox.SetSource(source);
            if (source.Count == 0)
            {
                return;
            }

            int clamped = selectedIndex < 0 ? 0 : (selectedIndex >= source.Count ? source.Count - 1 : selectedIndex);
            comboBox.SelectedItem = clamped;
        }

        public static void ExecuteCommand(ICommand command, object parameter = null)
        {
            if (command != null && command.CanExecute(parameter))
            {
                command.Execute(parameter);
            }
        }

        public static string RenderProgressBar(double percent, int width)
        {
            if (width < 4)
            {
                width = 4;
            }

            double clamped = percent < 0 ? 0 : (percent > 100 ? 100 : percent);
            int filled = (int)Math.Round(clamped / 100.0 * width);
            if (filled < 0)
            {
                filled = 0;
            }

            if (filled > width)
            {
                filled = width;
            }

            return new string('█', filled) + new string('░', width - filled);
        }

        public static string Truncate(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            string singleLine = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (singleLine.Length <= maxLength || maxLength <= 1)
            {
                return singleLine;
            }

            return singleLine.Substring(0, maxLength - 1) + "…";
        }

        public static void SetFieldText(TextField field, string value)
        {
            string normalized = value ?? string.Empty;
            if (!string.Equals(field.Text, normalized, StringComparison.Ordinal))
            {
                field.Text = normalized;
            }
        }

        public static void SetCheckState(CheckBox checkBox, bool isChecked)
        {
            CheckState target = isChecked ? CheckState.Checked : CheckState.UnChecked;
            if (checkBox.CheckedState != target)
            {
                checkBox.CheckedState = target;
            }
        }
    }

    internal sealed class OptionPicker : Button
    {
        private readonly List<string> _items = new List<string>();
        private int _selectedIndex = -1;
        private string _dialogTitle = string.Empty;

        public event Action<int> SelectionChanged;

        public OptionPicker()
        {
            Height = 1;
            NoDecorations = true;
            NoPadding = true;
            ShadowStyle = ShadowStyle.None;
            ColorScheme = TuiTheme.Input;
            TextAlignment = Alignment.Start;
            Accepting += OnPickerAccepting;
        }

        public string DialogTitle
        {
            get { return _dialogTitle; }
            set { _dialogTitle = value ?? string.Empty; }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
        }

        public void SetItems(IList<string> items, int selectedIndex)
        {
            _items.Clear();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    _items.Add(items[i] ?? string.Empty);
                }
            }

            if (_items.Count == 0)
            {
                _selectedIndex = -1;
                Text = " - ▾ ";
                return;
            }

            _selectedIndex = selectedIndex < 0 ? 0 : (selectedIndex >= _items.Count ? _items.Count - 1 : selectedIndex);
            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            if (_selectedIndex >= 0 && _selectedIndex < _items.Count)
            {
                Text = " " + _items[_selectedIndex] + " ▾ ";
            }
            else
            {
                Text = " - ▾ ";
            }
        }

        private void OnPickerAccepting(object sender, CommandEventArgs args)
        {
            args.Cancel = true;
            if (_items.Count == 0 || !Application.Initialized)
            {
                return;
            }

            int chosen = _selectedIndex;
            bool confirmed = false;

            int listHeight = Math.Min(Math.Max(_items.Count + 4, 7), 16);
            var dialog = new Dialog
            {
                Title = _dialogTitle,
                Width = Dim.Percent(54),
                Height = listHeight,
                BorderStyle = LineStyle.Rounded,
                ColorScheme = TuiTheme.Dialog,
            };

            ListView list = TuiComponents.CreateListView();
            list.X = 1;
            list.Y = 1;
            list.Width = Dim.Fill(1);
            list.Height = Dim.Fill(2);
            TuiComponents.SetListItems(list, _items, _selectedIndex);
            list.OpenSelectedItem += (s, e) =>
            {
                chosen = e.Item;
                confirmed = true;
                Application.RequestStop(dialog);
            };
            dialog.Add(list);

            Button cancelBtn = TuiComponents.CreateSecondaryButton(MoonLauncher.Core.Localization.L.Ui.CommonCancel, () =>
            {
                confirmed = false;
                Application.RequestStop(dialog);
            });
            Button okBtn = TuiComponents.CreatePrimaryButton(MoonLauncher.Core.Localization.L.Ui.CommonOk, () =>
            {
                chosen = list.SelectedItem;
                confirmed = true;
                Application.RequestStop(dialog);
            });
            dialog.AddButton(cancelBtn);
            dialog.AddButton(okBtn);

            Application.Run(dialog);
            dialog.Dispose();

            if (confirmed && chosen >= 0 && chosen < _items.Count && chosen != _selectedIndex)
            {
                _selectedIndex = chosen;
                UpdateDisplay();
                SelectionChanged?.Invoke(_selectedIndex);
            }
        }
    }
}
