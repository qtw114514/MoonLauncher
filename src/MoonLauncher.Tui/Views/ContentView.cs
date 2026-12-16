using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Content;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views
{
    internal sealed class ContentView : PageView
    {
        private readonly ContentViewModel _viewModel;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private readonly TextField _searchInput;
        private readonly Button _searchButton;
        private readonly Button _localButton;
        private readonly Button _importButton;
        private readonly Button _exportButton;
        private readonly FrameView _resultsFrame;
        private readonly ListView _resultsList;
        private readonly Label _statusLabel;
        private readonly Button _detailsButton;
        private readonly List<SearchResultRow> _displayed = new List<SearchResultRow>();

        public ContentView(ContentViewModel viewModel)
        {
            _viewModel = viewModel;

            _titleLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.AccentCanvas,
            };
            _subtitleLabel = new Label
            {
                X = 0,
                Y = 1,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.MutedCanvas,
            };

            _searchInput = TuiComponents.CreateInput();
            _searchInput.X = 0;
            _searchInput.Y = 3;
            _searchInput.Width = Dim.Fill(14);
            _searchInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.SearchText = _searchInput.Text ?? string.Empty;
                }
            };
            _searchInput.Accepting += (sender, args) =>
            {
                args.Cancel = true;
                TuiComponents.ExecuteCommand(_viewModel.SearchCommand);
            };

            _searchButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.SearchCommand));
            _searchButton.X = Pos.AnchorEnd(12);
            _searchButton.Y = 3;
            _searchButton.Width = 12;

            _resultsFrame = TuiComponents.CreateCard(string.Empty);
            _resultsFrame.X = 0;
            _resultsFrame.Y = 4;
            _resultsFrame.Width = Dim.Fill();
            _resultsFrame.Height = Dim.Fill(3);

            _resultsList = TuiComponents.CreateListView();
            _resultsList.X = 0;
            _resultsList.Y = 0;
            _resultsList.Width = Dim.Fill();
            _resultsList.Height = Dim.Fill();
            _resultsList.SelectedItemChanged += (sender, args) =>
            {
                if (!IsUpdating && args.Item >= 0 && args.Item < _displayed.Count)
                {
                    _viewModel.SelectedResult = _displayed[args.Item];
                }
            };
            _resultsList.OpenSelectedItem += (sender, args) =>
            {
                if (args.Item >= 0 && args.Item < _displayed.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.OpenDetailsCommand, _displayed[args.Item]);
                }
            };
            _resultsFrame.Add(_resultsList);

            _statusLabel = new Label
            {
                X = 0,
                Y = Pos.AnchorEnd(2),
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.MutedCanvas,
            };

            _localButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenLocalDialogCommand));
            _localButton.X = 0;
            _localButton.Y = Pos.AnchorEnd(1);

            _importButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenImportDialogCommand));
            _importButton.X = Pos.Right(_localButton) + 1;
            _importButton.Y = Pos.AnchorEnd(1);

            _exportButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ExportModpackCommand));
            _exportButton.X = Pos.Right(_importButton) + 1;
            _exportButton.Y = Pos.AnchorEnd(1);

            _detailsButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
            {
                if (_viewModel.SelectedResult != null)
                {
                    TuiComponents.ExecuteCommand(_viewModel.OpenDetailsCommand, _viewModel.SelectedResult);
                }
            });
            _detailsButton.X = Pos.AnchorEnd(14);
            _detailsButton.Y = Pos.AnchorEnd(1);
            _detailsButton.Width = 14;

            Add(
                _titleLabel,
                _subtitleLabel,
                _searchInput,
                _searchButton,
                _resultsFrame,
                _statusLabel,
                _localButton,
                _importButton,
                _exportButton,
                _detailsButton);

            Subscribe(_viewModel, OnViewModelChanged);
            RefreshAll();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            RefreshAll();
        }

        public override void ApplyTheme()
        {
            base.ApplyTheme();
            _titleLabel.ColorScheme = TuiTheme.AccentCanvas;
            _subtitleLabel.ColorScheme = TuiTheme.MutedCanvas;
            _searchInput.ColorScheme = TuiTheme.Input;
            _searchButton.ColorScheme = TuiTheme.PrimaryButton;
            _resultsFrame.ColorScheme = TuiTheme.Card;
            _resultsList.ColorScheme = TuiTheme.List;
            _statusLabel.ColorScheme = TuiTheme.MutedCanvas;
            _localButton.ColorScheme = TuiTheme.SecondaryButton;
            _importButton.ColorScheme = TuiTheme.SecondaryButton;
            _exportButton.ColorScheme = TuiTheme.SecondaryButton;
            _detailsButton.ColorScheme = TuiTheme.PrimaryButton;
            SetNeedsDraw();
        }

        public override void RefreshAll()
        {
            RunUpdating(() =>
            {
                _titleLabel.Text = TuiComponents.BulletArrow + " " + _viewModel.SectionTitle;
                _subtitleLabel.Text = _viewModel.Subtitle;
                _searchInput.Caption = _viewModel.SearchPlaceholder;
                TuiComponents.SetFieldText(_searchInput, _viewModel.SearchText);
                _searchButton.Text = _viewModel.SearchLabel;
                _localButton.Text = _viewModel.LocalContentLabel;
                _importButton.Text = _viewModel.ImportModpackLabel;
                _exportButton.Text = _viewModel.ExportModpackLabel;
                _detailsButton.Text = _viewModel.DetailsLabel;
                _detailsButton.Enabled = _viewModel.SelectedResult != null;
                _statusLabel.Text = _viewModel.HasSourceError ? _viewModel.SourceErrorText : _viewModel.StatusText;

                _displayed.Clear();
                var rows = new List<string>();
                int selectedIdx = -1;
                if (_viewModel.Results != null)
                {
                    for (int i = 0; i < _viewModel.Results.Count; i++)
                    {
                        SearchResultRow item = _viewModel.Results[i];
                        _displayed.Add(item);
                        rows.Add(string.Format(
                            CultureInfo.CurrentCulture,
                            "{0} [{1}]  ↓{2}  {3}",
                            item.Name,
                            item.Source,
                            item.Downloads,
                            TuiComponents.Truncate(item.Description, 46)));
                        if (ReferenceEquals(item, _viewModel.SelectedResult))
                        {
                            selectedIdx = i;
                        }
                    }
                }

                TuiComponents.SetListItems(_resultsList, rows, selectedIdx);
            });
        }
    }
}
