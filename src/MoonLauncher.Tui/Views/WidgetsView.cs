using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Ui.Widgets;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views
{
    internal sealed class WidgetsView : PageView
    {
        private readonly WidgetsViewModel _viewModel;
        private readonly Button _backButton;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private readonly Button _installButton;
        private readonly FrameView _listCard;
        private readonly ListView _widgetsList;
        private readonly Label _emptyLabel;
        private readonly Button _toggleButton;
        private readonly Button _runButton;
        private readonly Button _uninstallButton;

        public WidgetsView(WidgetsViewModel viewModel)
        {
            _viewModel = viewModel;

            _backButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.BackCommand));
            _backButton.X = 0;
            _backButton.Y = 0;

            _titleLabel = new Label
            {
                X = Pos.Right(_backButton) + 2,
                Y = 0,
                Width = Dim.Fill(18),
                ColorScheme = TuiTheme.AccentCanvas,
            };

            _installButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.InstallCommand));
            _installButton.X = Pos.AnchorEnd(16);
            _installButton.Y = 0;
            _installButton.Width = 16;

            _subtitleLabel = new Label
            {
                X = 0,
                Y = 2,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.MutedCanvas,
            };

            _listCard = TuiComponents.CreateCard(string.Empty);
            _listCard.X = 0;
            _listCard.Y = 3;
            _listCard.Width = Dim.Fill();
            _listCard.Height = Dim.Fill(2);

            _widgetsList = TuiComponents.CreateListView();
            _widgetsList.X = 0;
            _widgetsList.Y = 0;
            _widgetsList.Width = Dim.Fill();
            _widgetsList.Height = Dim.Fill();
            _widgetsList.OpenSelectedItem += (sender, args) => ToggleSelected();

            _emptyLabel = new Label
            {
                X = Pos.Center(),
                Y = Pos.Center(),
                ColorScheme = TuiTheme.Muted,
            };
            _listCard.Add(_widgetsList, _emptyLabel);

            _toggleButton = TuiComponents.CreateSecondaryButton(string.Empty, ToggleSelected);
            _toggleButton.X = 0;
            _toggleButton.Y = Pos.AnchorEnd(1);

            _runButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
            {
                int idx = _widgetsList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.Widgets.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.RunCommand, _viewModel.Widgets[idx]);
                }
            });
            _runButton.X = Pos.Right(_toggleButton) + 1;
            _runButton.Y = Pos.AnchorEnd(1);

            _uninstallButton = TuiComponents.CreateDangerButton(string.Empty, () =>
            {
                int idx = _widgetsList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.Widgets.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.UninstallCommand, _viewModel.Widgets[idx]);
                }
            });
            _uninstallButton.X = Pos.Right(_runButton) + 1;
            _uninstallButton.Y = Pos.AnchorEnd(1);

            Add(_backButton, _titleLabel, _installButton, _subtitleLabel, _listCard, _toggleButton, _runButton, _uninstallButton);

            Subscribe(_viewModel, OnViewModelChanged);
            _viewModel.Widgets.CollectionChanged += OnWidgetsChanged;
            RefreshAll();
        }

        private void ToggleSelected()
        {
            int idx = _widgetsList.SelectedItem;
            if (idx >= 0 && idx < _viewModel.Widgets.Count)
            {
                TuiComponents.ExecuteCommand(_viewModel.ToggleCommand, _viewModel.Widgets[idx]);
            }
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            RefreshAll();
        }

        private void OnWidgetsChanged(object sender, NotifyCollectionChangedEventArgs args)
        {
            RefreshAll();
        }

        public override void ApplyTheme()
        {
            base.ApplyTheme();
            _backButton.ColorScheme = TuiTheme.SecondaryButton;
            _titleLabel.ColorScheme = TuiTheme.AccentCanvas;
            _installButton.ColorScheme = TuiTheme.PrimaryButton;
            _subtitleLabel.ColorScheme = TuiTheme.MutedCanvas;
            _listCard.ColorScheme = TuiTheme.Card;
            _widgetsList.ColorScheme = TuiTheme.List;
            _emptyLabel.ColorScheme = TuiTheme.Muted;
            _toggleButton.ColorScheme = TuiTheme.SecondaryButton;
            _runButton.ColorScheme = TuiTheme.SecondaryButton;
            _uninstallButton.ColorScheme = TuiTheme.DangerButton;
            SetNeedsDraw();
        }

        public override void RefreshAll()
        {
            RunUpdating(() =>
            {
                _backButton.Text = "← " + _viewModel.BackButtonText;
                _titleLabel.Text = _viewModel.Title;
                _subtitleLabel.Text = _viewModel.Subtitle;
                _installButton.Text = "+ " + _viewModel.InstallButtonText;
                _listCard.Title = _viewModel.Title;
                _emptyLabel.Text = _viewModel.EmptyText;
                _uninstallButton.Text = _viewModel.UninstallButtonText;
                _toggleButton.Text = MoonLauncher.Core.Localization.L.ContentUi.Enable + "/" + MoonLauncher.Core.Localization.L.ContentUi.Disable;
                _runButton.Text = _viewModel.RunButtonText;

                var rows = new List<string>();
                for (int i = 0; i < _viewModel.Widgets.Count; i++)
                {
                    WidgetRowViewModel row = _viewModel.Widgets[i];
                    string mark = row.IsEnabled ? TuiComponents.CheckGlyph : TuiComponents.CrossGlyph;
                    string state = string.IsNullOrEmpty(row.StateText) ? string.Empty : " | " + row.StateText;
                    rows.Add("[" + mark + "] [" + row.Kind.ToUpperInvariant() + "] " + row.Title + " (" + row.Version + ")"
                        + TuiComponents.SeparatorDot + row.Description + " | " + row.PermissionText + state);
                }

                bool hasRows = rows.Count > 0;
                _widgetsList.Visible = hasRows;
                _emptyLabel.Visible = !hasRows;
                _toggleButton.Enabled = hasRows;
                _runButton.Enabled = hasRows;
                _uninstallButton.Enabled = hasRows;
                TuiComponents.SetListItems(_widgetsList, rows, _widgetsList.SelectedItem);
            });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _viewModel.Widgets.CollectionChanged -= OnWidgetsChanged;
            }

            base.Dispose(disposing);
        }
    }
}
