using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using MoonLauncher.Core.Content;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views
{
    internal sealed class DownloadView : PageView
    {
        private readonly VersionsViewModel _viewModel;
        private readonly FrameView _leftRail;
        private readonly ListView _sectionList;
        private readonly Button _importButton;
        private readonly Button _exportButton;

        private readonly View _rightPane;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;

        private readonly View _gamePane;
        private readonly OptionPicker _typeFilterCombo;
        private readonly TextField _gameSearchInput;
        private readonly Button _refreshManifestButton;
        private readonly Label _gameCountLabel;
        private readonly FrameView _gameListFrame;
        private readonly ListView _gameListView;
        private readonly Label _gameEmptyLabel;
        private readonly Button _gameInstallButton;
        private readonly Button _prevPageButton;
        private readonly Label _pageLabel;
        private readonly Button _nextPageButton;

        private readonly View _resourcePane;
        private readonly FrameView _filterCard;
        private readonly Label _targetLabel;
        private readonly OptionPicker _targetCombo;
        private readonly Label _sourceLabel;
        private readonly OptionPicker _sourceCombo;
        private readonly Button _localContentButton;
        private readonly TextField _resourceSearchInput;
        private readonly Button _resourceSearchButton;
        private readonly OptionPicker _gameVersionCombo;
        private readonly OptionPicker _loaderCombo;
        private readonly OptionPicker _worldCombo;
        private readonly OptionPicker _sortCombo;
        private readonly Label _resourceHintLabel;
        private readonly FrameView _resultsFrame;
        private readonly ListView _resultsList;
        private readonly Label _resultsStatusLabel;
        private readonly Button _retrySearchButton;
        private readonly Button _openDetailsButton;

        private readonly View _detailsPane;
        private readonly Button _detailsBackButton;
        private readonly Label _detailsTitleLabel;
        private readonly Button _mcmodButton;
        private readonly Button _websiteButton;
        private readonly Label _detailsFactsLabel;
        private readonly FrameView _detailsBodyFrame;
        private readonly TextView _detailsBodyText;
        private readonly FrameView _detailsFilesFrame;
        private readonly ListView _detailsFilesList;
        private readonly Button _installFileButton;
        private readonly Button _retryDetailsButton;

        private readonly List<string> _sectionValues = new List<string>();
        private readonly List<VersionsViewModel.AvailableVersionRow> _displayedGameRows = new List<VersionsViewModel.AvailableVersionRow>();
        private readonly List<SearchResultRow> _displayedResults = new List<SearchResultRow>();
        private readonly List<DetailFileEntryItem> _displayedDetailEntries = new List<DetailFileEntryItem>();

        public DownloadView(VersionsViewModel viewModel)
        {
            _viewModel = viewModel;

            _leftRail = TuiComponents.CreateRail(string.Empty, 26);

            _sectionList = TuiComponents.CreateListView();
            _sectionList.X = 0;
            _sectionList.Y = 0;
            _sectionList.Width = Dim.Fill();
            _sectionList.Height = Dim.Fill(4);
            _sectionList.ColorScheme = TuiTheme.Sidebar;
            _sectionList.SelectedItemChanged += (sender, args) =>
            {
                if (!IsUpdating && args.Item >= 0 && args.Item < _sectionValues.Count)
                {
                    string value = _sectionValues[args.Item];
                    if (!string.IsNullOrEmpty(value))
                    {
                        TuiComponents.ExecuteCommand(_viewModel.SelectDownloadSectionCommand, value);
                    }
                }
            };

            LineView railDivider = TuiComponents.CreateHorizontalDivider();
            railDivider.X = 0;
            railDivider.Y = Pos.AnchorEnd(3);

            _importButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Content?.OpenImportDialogCommand));
            _importButton.X = 0;
            _importButton.Y = Pos.AnchorEnd(2);
            _importButton.Width = Dim.Fill();

            _exportButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Content?.ExportModpackCommand));
            _exportButton.X = 0;
            _exportButton.Y = Pos.AnchorEnd(1);
            _exportButton.Width = Dim.Fill();

            _leftRail.Add(_sectionList, railDivider, _importButton, _exportButton);

            _rightPane = new View
            {
                X = Pos.Right(_leftRail) + 1,
                Y = 0,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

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

            _gamePane = new View
            {
                X = 0,
                Y = 2,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

            _typeFilterCombo = new OptionPicker
            {
                X = 0,
                Y = 0,
                Width = 18,
            };
            _typeFilterCombo.SelectionChanged += idx =>
            {
                if (!IsUpdating && idx >= 0 && idx < _viewModel.TypeFilters.Count)
                {
                    _viewModel.SelectedFilter = _viewModel.TypeFilters[idx];
                }
            };

            _gameSearchInput = TuiComponents.CreateInput();
            _gameSearchInput.X = 19;
            _gameSearchInput.Y = 0;
            _gameSearchInput.Width = Dim.Fill(16);
            _gameSearchInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.SearchText = _gameSearchInput.Text ?? string.Empty;
                }
            };

            _refreshManifestButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.RefreshManifestCommand));
            _refreshManifestButton.X = Pos.AnchorEnd(15);
            _refreshManifestButton.Y = 0;
            _refreshManifestButton.Width = 15;

            _gameCountLabel = new Label
            {
                X = 0,
                Y = 1,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.MutedCanvas,
            };

            _gameListFrame = TuiComponents.CreateCard(string.Empty);
            _gameListFrame.X = 0;
            _gameListFrame.Y = 2;
            _gameListFrame.Width = Dim.Fill();
            _gameListFrame.Height = Dim.Fill(2);

            _gameListView = TuiComponents.CreateListView();
            _gameListView.X = 0;
            _gameListView.Y = 0;
            _gameListView.Width = Dim.Fill();
            _gameListView.Height = Dim.Fill();
            _gameListView.SelectedItemChanged += (sender, args) =>
            {
                if (!IsUpdating && args.Item >= 0 && args.Item < _displayedGameRows.Count)
                {
                    _viewModel.SelectedAvailableVersion = _displayedGameRows[args.Item];
                }
            };
            _gameListView.OpenSelectedItem += (sender, args) =>
            {
                if (args.Item >= 0 && args.Item < _displayedGameRows.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.OpenInstallDialogCommand, _displayedGameRows[args.Item]);
                }
            };

            _gameEmptyLabel = new Label
            {
                X = Pos.Center(),
                Y = Pos.Center(),
                ColorScheme = TuiTheme.Muted,
            };

            _gameListFrame.Add(_gameListView, _gameEmptyLabel);

            _prevPageButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.PrevPageCommand));
            _prevPageButton.X = 0;
            _prevPageButton.Y = Pos.AnchorEnd(1);

            _pageLabel = new Label
            {
                X = Pos.Right(_prevPageButton) + 2,
                Y = Pos.AnchorEnd(1),
                ColorScheme = TuiTheme.MutedCanvas,
            };

            _nextPageButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.NextPageCommand));
            _nextPageButton.X = Pos.Right(_pageLabel) + 2;
            _nextPageButton.Y = Pos.AnchorEnd(1);

            _gameInstallButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
            {
                if (_viewModel.SelectedAvailableVersion != null)
                {
                    TuiComponents.ExecuteCommand(_viewModel.OpenInstallDialogCommand, _viewModel.SelectedAvailableVersion);
                }
            });
            _gameInstallButton.X = Pos.AnchorEnd(16);
            _gameInstallButton.Y = Pos.AnchorEnd(1);
            _gameInstallButton.Width = 16;

            _gamePane.Add(
                _gameCountLabel,
                _gameListFrame,
                _prevPageButton,
                _pageLabel,
                _nextPageButton,
                _gameInstallButton,
                _gameSearchInput,
                _refreshManifestButton,
                _typeFilterCombo);

            _resourcePane = new View
            {
                X = 0,
                Y = 2,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

            _filterCard = TuiComponents.CreateCard(string.Empty);
            _filterCard.X = 0;
            _filterCard.Y = 0;
            _filterCard.Width = Dim.Fill();
            _filterCard.Height = 6;

            _targetLabel = new Label
            {
                X = 0,
                Y = 0,
                ColorScheme = TuiTheme.Muted,
            };
            _targetCombo = new OptionPicker
            {
                X = 11,
                Y = 0,
                Width = 22,
            };
            _targetCombo.SelectionChanged += idx =>
            {
                ContentViewModel content = _viewModel.Content;
                if (!IsUpdating && content != null && idx >= 0 && idx < content.Targets.Count)
                {
                    content.SelectedTarget = content.Targets[idx];
                }
            };

            _sourceLabel = new Label
            {
                X = 35,
                Y = 0,
                ColorScheme = TuiTheme.Muted,
            };
            _sourceCombo = new OptionPicker
            {
                X = 43,
                Y = 0,
                Width = 16,
            };
            _sourceCombo.SelectionChanged += idx =>
            {
                ContentViewModel content = _viewModel.Content;
                if (!IsUpdating && content != null && idx >= 0 && idx < content.Sources.Count)
                {
                    content.SelectedSource = content.Sources[idx];
                }
            };

            _localContentButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Content?.OpenLocalDialogCommand));
            _localContentButton.X = Pos.AnchorEnd(14);
            _localContentButton.Y = 0;
            _localContentButton.Width = 14;

            _resourceSearchInput = TuiComponents.CreateInput();
            _resourceSearchInput.X = 0;
            _resourceSearchInput.Y = 1;
            _resourceSearchInput.Width = Dim.Fill(14);
            _resourceSearchInput.TextChanged += (sender, args) =>
            {
                ContentViewModel content = _viewModel.Content;
                if (!IsUpdating && content != null)
                {
                    content.SearchText = _resourceSearchInput.Text ?? string.Empty;
                }
            };
            _resourceSearchInput.Accepting += (sender, args) =>
            {
                args.Cancel = true;
                TuiComponents.ExecuteCommand(_viewModel.Content?.SearchCommand);
            };

            _resourceSearchButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Content?.SearchCommand));
            _resourceSearchButton.X = Pos.AnchorEnd(12);
            _resourceSearchButton.Y = 1;
            _resourceSearchButton.Width = 12;

            _gameVersionCombo = new OptionPicker
            {
                X = 0,
                Y = 2,
                Width = 16,
            };
            _gameVersionCombo.SelectionChanged += idx =>
            {
                ContentViewModel content = _viewModel.Content;
                if (!IsUpdating && content != null && idx >= 0 && idx < content.GameVersions.Count)
                {
                    content.SelectedGameVersion = content.GameVersions[idx];
                }
            };

            _loaderCombo = new OptionPicker
            {
                X = 18,
                Y = 2,
                Width = 15,
            };
            _loaderCombo.SelectionChanged += idx =>
            {
                ContentViewModel content = _viewModel.Content;
                if (!IsUpdating && content != null && idx >= 0 && idx < content.Loaders.Count)
                {
                    content.SelectedLoader = content.Loaders[idx];
                }
            };

            _worldCombo = new OptionPicker
            {
                X = 18,
                Y = 2,
                Width = 20,
            };
            _worldCombo.SelectionChanged += idx =>
            {
                ContentViewModel content = _viewModel.Content;
                if (!IsUpdating && content != null && idx >= 0 && idx < content.Worlds.Count)
                {
                    content.SelectedWorld = content.Worlds[idx];
                }
            };

            _sortCombo = new OptionPicker
            {
                X = 35,
                Y = 2,
                Width = 18,
            };
            _sortCombo.SelectionChanged += idx =>
            {
                ContentViewModel content = _viewModel.Content;
                if (!IsUpdating && content != null && idx >= 0 && idx < content.Sorts.Count)
                {
                    content.SelectedSort = content.Sorts[idx];
                }
            };

            _resourceHintLabel = new Label
            {
                X = 0,
                Y = 3,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };

            _filterCard.Add(
                _resourceHintLabel,
                _targetLabel,
                _sourceLabel,
                _localContentButton,
                _resourceSearchInput,
                _resourceSearchButton,
                _gameVersionCombo,
                _loaderCombo,
                _worldCombo,
                _sortCombo,
                _targetCombo,
                _sourceCombo);

            _resultsFrame = TuiComponents.CreateCard(string.Empty);
            _resultsFrame.X = 0;
            _resultsFrame.Y = Pos.Bottom(_filterCard);
            _resultsFrame.Width = Dim.Fill();
            _resultsFrame.Height = Dim.Fill(2);

            _resultsList = TuiComponents.CreateListView();
            _resultsList.X = 0;
            _resultsList.Y = 0;
            _resultsList.Width = Dim.Fill();
            _resultsList.Height = Dim.Fill();
            _resultsList.SelectedItemChanged += (sender, args) =>
            {
                ContentViewModel content = _viewModel.Content;
                if (!IsUpdating && content != null && args.Item >= 0 && args.Item < _displayedResults.Count)
                {
                    content.SelectedResult = _displayedResults[args.Item];
                }
            };
            _resultsList.OpenSelectedItem += (sender, args) =>
            {
                ContentViewModel content = _viewModel.Content;
                if (content != null && args.Item >= 0 && args.Item < _displayedResults.Count)
                {
                    TuiComponents.ExecuteCommand(content.OpenDetailsCommand, _displayedResults[args.Item]);
                }
            };

            _resultsStatusLabel = new Label
            {
                X = Pos.Center(),
                Y = Pos.Center(),
                ColorScheme = TuiTheme.Muted,
            };
            _retrySearchButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Content?.SearchCommand));
            _retrySearchButton.X = Pos.Center();
            _retrySearchButton.Y = Pos.Bottom(_resultsStatusLabel) + 1;

            _resultsFrame.Add(_resultsList, _resultsStatusLabel, _retrySearchButton);

            _openDetailsButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
            {
                ContentViewModel content = _viewModel.Content;
                if (content != null && content.SelectedResult != null)
                {
                    TuiComponents.ExecuteCommand(content.OpenDetailsCommand, content.SelectedResult);
                }
            });
            _openDetailsButton.X = Pos.AnchorEnd(16);
            _openDetailsButton.Y = Pos.AnchorEnd(1);
            _openDetailsButton.Width = 16;

            _resourcePane.Add(_resultsFrame, _openDetailsButton, _filterCard);

            _detailsPane = new View
            {
                X = 0,
                Y = 2,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

            _detailsBackButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Content?.CloseDetailsCommand));
            _detailsBackButton.X = 0;
            _detailsBackButton.Y = 0;

            _detailsTitleLabel = new Label
            {
                X = Pos.Right(_detailsBackButton) + 2,
                Y = 0,
                Width = Dim.Fill(30),
                ColorScheme = TuiTheme.AccentCanvas,
            };

            _mcmodButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Content?.LoadMcmodIntroCommand));
            _mcmodButton.X = Pos.AnchorEnd(28);
            _mcmodButton.Y = 0;

            _websiteButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Content?.OpenProjectWebsiteCommand));
            _websiteButton.X = Pos.AnchorEnd(13);
            _websiteButton.Y = 0;

            _detailsFactsLabel = new Label
            {
                X = 0,
                Y = 1,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.MutedCanvas,
            };

            _detailsBodyFrame = TuiComponents.CreateCard(string.Empty);
            _detailsBodyFrame.X = 0;
            _detailsBodyFrame.Y = 2;
            _detailsBodyFrame.Width = Dim.Fill();
            _detailsBodyFrame.Height = Dim.Percent(42);

            _detailsBodyText = new TextView
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ReadOnly = true,
                WordWrap = true,
                ColorScheme = TuiTheme.Card,
            };
            _detailsBodyFrame.Add(_detailsBodyText);

            _detailsFilesFrame = TuiComponents.CreateCard(string.Empty);
            _detailsFilesFrame.X = 0;
            _detailsFilesFrame.Y = Pos.Bottom(_detailsBodyFrame);
            _detailsFilesFrame.Width = Dim.Fill();
            _detailsFilesFrame.Height = Dim.Fill(2);

            _detailsFilesList = TuiComponents.CreateListView();
            _detailsFilesList.X = 0;
            _detailsFilesList.Y = 0;
            _detailsFilesList.Width = Dim.Fill();
            _detailsFilesList.Height = Dim.Fill();
            _detailsFilesList.OpenSelectedItem += (sender, args) => ActivateDetailFileEntry(args.Item);
            _detailsFilesFrame.Add(_detailsFilesList);

            _retryDetailsButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Content?.RetryDetailsCommand));
            _retryDetailsButton.X = 0;
            _retryDetailsButton.Y = Pos.AnchorEnd(1);

            _installFileButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                ActivateDetailFileEntry(_detailsFilesList.SelectedItem));
            _installFileButton.X = Pos.AnchorEnd(16);
            _installFileButton.Y = Pos.AnchorEnd(1);
            _installFileButton.Width = 16;

            _detailsPane.Add(
                _detailsBackButton,
                _detailsTitleLabel,
                _mcmodButton,
                _websiteButton,
                _detailsFactsLabel,
                _detailsBodyFrame,
                _detailsFilesFrame,
                _retryDetailsButton,
                _installFileButton);

            _rightPane.Add(_titleLabel, _subtitleLabel, _gamePane, _resourcePane, _detailsPane);
            Add(_leftRail, _rightPane);

            Subscribe(_viewModel, OnViewModelChanged);
            if (_viewModel.Content != null)
            {
                Subscribe(_viewModel.Content, OnViewModelChanged);
            }

            RefreshAll();
        }

        private void ActivateDetailFileEntry(int index)
        {
            ContentViewModel content = _viewModel.Content;
            if (content == null || index < 0 || index >= _displayedDetailEntries.Count)
            {
                return;
            }

            DetailFileEntryItem entry = _displayedDetailEntries[index];
            if (entry.Group != null)
            {
                TuiComponents.ExecuteCommand(entry.Group.ToggleCommand);
                RefreshDetailsPane();
            }
            else if (entry.File != null)
            {
                TuiComponents.ExecuteCommand(content.InstallVersionItemCommand, entry.File);
            }
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            RefreshAll();
        }

        public override void ApplyTheme()
        {
            base.ApplyTheme();
            _leftRail.ColorScheme = TuiTheme.Sidebar;
            _sectionList.ColorScheme = TuiTheme.Sidebar;
            _importButton.ColorScheme = TuiTheme.SecondaryButton;
            _exportButton.ColorScheme = TuiTheme.SecondaryButton;
            _rightPane.ColorScheme = TuiTheme.Canvas;
            _titleLabel.ColorScheme = TuiTheme.AccentCanvas;
            _subtitleLabel.ColorScheme = TuiTheme.MutedCanvas;
            _gamePane.ColorScheme = TuiTheme.Canvas;
            _typeFilterCombo.ColorScheme = TuiTheme.Input;
            _gameSearchInput.ColorScheme = TuiTheme.Input;
            _refreshManifestButton.ColorScheme = TuiTheme.SecondaryButton;
            _gameCountLabel.ColorScheme = TuiTheme.MutedCanvas;
            _gameListFrame.ColorScheme = TuiTheme.Card;
            _gameListView.ColorScheme = TuiTheme.List;
            _gameEmptyLabel.ColorScheme = TuiTheme.Muted;
            _gameInstallButton.ColorScheme = TuiTheme.PrimaryButton;
            _prevPageButton.ColorScheme = TuiTheme.SecondaryButton;
            _pageLabel.ColorScheme = TuiTheme.MutedCanvas;
            _nextPageButton.ColorScheme = TuiTheme.SecondaryButton;
            _resourcePane.ColorScheme = TuiTheme.Canvas;
            _filterCard.ColorScheme = TuiTheme.Card;
            _targetLabel.ColorScheme = TuiTheme.Muted;
            _targetCombo.ColorScheme = TuiTheme.Input;
            _sourceLabel.ColorScheme = TuiTheme.Muted;
            _sourceCombo.ColorScheme = TuiTheme.Input;
            _localContentButton.ColorScheme = TuiTheme.SecondaryButton;
            _resourceSearchInput.ColorScheme = TuiTheme.Input;
            _resourceSearchButton.ColorScheme = TuiTheme.PrimaryButton;
            _gameVersionCombo.ColorScheme = TuiTheme.Input;
            _loaderCombo.ColorScheme = TuiTheme.Input;
            _worldCombo.ColorScheme = TuiTheme.Input;
            _sortCombo.ColorScheme = TuiTheme.Input;
            _resourceHintLabel.ColorScheme = TuiTheme.Muted;
            _resultsFrame.ColorScheme = TuiTheme.Card;
            _resultsList.ColorScheme = TuiTheme.List;
            _resultsStatusLabel.ColorScheme = TuiTheme.Muted;
            _retrySearchButton.ColorScheme = TuiTheme.SecondaryButton;
            _openDetailsButton.ColorScheme = TuiTheme.PrimaryButton;
            _detailsPane.ColorScheme = TuiTheme.Canvas;
            _detailsBackButton.ColorScheme = TuiTheme.SecondaryButton;
            _detailsTitleLabel.ColorScheme = TuiTheme.AccentCanvas;
            _mcmodButton.ColorScheme = TuiTheme.SecondaryButton;
            _websiteButton.ColorScheme = TuiTheme.SecondaryButton;
            _detailsFactsLabel.ColorScheme = TuiTheme.MutedCanvas;
            _detailsBodyFrame.ColorScheme = TuiTheme.Card;
            _detailsBodyText.ColorScheme = TuiTheme.Card;
            _detailsFilesFrame.ColorScheme = TuiTheme.Card;
            _detailsFilesList.ColorScheme = TuiTheme.List;
            _installFileButton.ColorScheme = TuiTheme.PrimaryButton;
            _retryDetailsButton.ColorScheme = TuiTheme.SecondaryButton;
            SetNeedsDraw();
        }

        public override void RefreshAll()
        {
            RunUpdating(() =>
            {
                ContentViewModel content = _viewModel.Content;

                _leftRail.Title = _viewModel.DownloadPageTitle;
                _importButton.Text = content == null ? string.Empty : content.ImportModpackFileLabel;
                _exportButton.Text = content == null ? string.Empty : content.ExportModpackLabel;
                _titleLabel.Text = TuiComponents.BulletArrow + " " + _viewModel.DownloadTitle;
                _subtitleLabel.Text = _viewModel.DownloadSubtitle;

                RefreshSections();

                bool isGame = _viewModel.IsGameDownload;
                bool isDetails = !isGame && content != null && content.IsDetailsOpen;

                _gamePane.Visible = isGame;
                _resourcePane.Visible = !isGame && !isDetails;
                _detailsPane.Visible = isDetails;

                if (isGame)
                {
                    RefreshGamePane();
                }
                else if (isDetails)
                {
                    RefreshDetailsPane();
                }
                else
                {
                    RefreshResourcePane();
                }
            });
        }

        private void RefreshSections()
        {
            ContentViewModel content = _viewModel.Content;
            _sectionValues.Clear();
            var labels = new List<string>();
            int selectedIndex = 0;

            if (content != null)
            {
                _sectionValues.Add(content.GameSection.Value);
                labels.Add(TuiComponents.FormatNavLabel(_viewModel.DownloadMinecraftLabel, content.GameSection.IsSelected));
                if (content.GameSection.IsSelected)
                {
                    selectedIndex = 0;
                }

                for (int i = 0; i < content.ResourceSections.Count; i++)
                {
                    ContentFilterOption option = content.ResourceSections[i];
                    _sectionValues.Add(option.Value);
                    labels.Add(TuiComponents.FormatNavLabel(option.Label, option.IsSelected));
                    if (option.IsSelected)
                    {
                        selectedIndex = _sectionValues.Count - 1;
                    }
                }
            }

            TuiComponents.SetListItems(_sectionList, labels, selectedIndex);
        }

        private void RefreshGamePane()
        {
            var filterLabels = new List<string>();
            int filterIdx = 0;
            for (int i = 0; i < _viewModel.TypeFilters.Count; i++)
            {
                filterLabels.Add(_viewModel.TypeFilters[i].Label);
                if (ReferenceEquals(_viewModel.TypeFilters[i], _viewModel.SelectedFilter))
                {
                    filterIdx = i;
                }
            }

            _typeFilterCombo.DialogTitle = _viewModel.DownloadMinecraftLabel;
            _typeFilterCombo.SetItems(filterLabels, filterIdx);
            _gameSearchInput.Caption = _viewModel.DownloadSearchHint;
            TuiComponents.SetFieldText(_gameSearchInput, _viewModel.SearchText);
            _refreshManifestButton.Text = _viewModel.RefreshManifestLabel;
            _gameCountLabel.Text = _viewModel.GameCountText;
            _gameListFrame.Title = _viewModel.DownloadMinecraftLabel;

            _displayedGameRows.Clear();
            var rows = new List<string>();
            int selectedIdx = -1;
            if (_viewModel.AvailableVersions != null)
            {
                for (int i = 0; i < _viewModel.AvailableVersions.Count; i++)
                {
                    VersionsViewModel.AvailableVersionRow item = _viewModel.AvailableVersions[i];
                    _displayedGameRows.Add(item);
                    rows.Add(string.Format(CultureInfo.CurrentCulture, "{0,-18}  [{1,-8}]  {2}", item.Id, item.Type, item.ReleaseTime));
                    if (ReferenceEquals(item, _viewModel.SelectedAvailableVersion))
                    {
                        selectedIdx = i;
                    }
                }
            }

            bool hasRows = rows.Count > 0;
            _gameListView.Visible = hasRows;
            _gameEmptyLabel.Visible = !hasRows;
            if (_viewModel.ShowManifestFailure)
            {
                _gameEmptyLabel.Text = _viewModel.StatusText;
            }
            else if (_viewModel.IsGameEmpty)
            {
                _gameEmptyLabel.Text = _viewModel.NoSearchResultsText;
            }
            else
            {
                _gameEmptyLabel.Text = _viewModel.StatusText;
            }

            TuiComponents.SetListItems(_gameListView, rows, selectedIdx);

            _prevPageButton.Text = _viewModel.PagerPrevLabel;
            _prevPageButton.Enabled = _viewModel.HasPrevPage;
            _pageLabel.Text = _viewModel.PageText;
            _nextPageButton.Text = _viewModel.PagerNextLabel;
            _nextPageButton.Enabled = _viewModel.HasNextPage;
            _gameInstallButton.Text = _viewModel.InstallActionLabel;
            _gameInstallButton.Enabled = _viewModel.SelectedAvailableVersion != null;
        }

        private void RefreshResourcePane()
        {
            ContentViewModel content = _viewModel.Content;
            if (content == null)
            {
                return;
            }

            _filterCard.Title = _viewModel.ResourceCountText;
            _targetLabel.Visible = content.ShowTargetPicker;
            _targetCombo.Visible = content.ShowTargetPicker;
            _targetLabel.Text = content.InstallToLabel;

            var targetNames = new List<string>();
            int targetIdx = 0;
            for (int i = 0; i < content.Targets.Count; i++)
            {
                targetNames.Add(content.Targets[i].DisplayName);
                if (ReferenceEquals(content.Targets[i], content.SelectedTarget))
                {
                    targetIdx = i;
                }
            }

            _targetCombo.DialogTitle = content.InstallToLabel;
            _targetCombo.SetItems(targetNames, targetIdx);

            _sourceLabel.Text = content.SourceLabel;
            var sourceLabels = new List<string>();
            int sourceIdx = 0;
            for (int i = 0; i < content.Sources.Count; i++)
            {
                sourceLabels.Add(content.Sources[i].Label);
                if (ReferenceEquals(content.Sources[i], content.SelectedSource))
                {
                    sourceIdx = i;
                }
            }

            _sourceCombo.DialogTitle = content.SourceLabel;
            _sourceCombo.SetItems(sourceLabels, sourceIdx);
            _localContentButton.Text = content.LocalContentLabel;

            _resourceSearchInput.Caption = content.SearchPlaceholder;
            TuiComponents.SetFieldText(_resourceSearchInput, content.SearchText);
            _resourceSearchButton.Text = content.SearchLabel;

            var gvLabels = new List<string>();
            int gvIdx = 0;
            for (int i = 0; i < content.GameVersions.Count; i++)
            {
                gvLabels.Add(content.GameVersions[i].Label);
                if (ReferenceEquals(content.GameVersions[i], content.SelectedGameVersion))
                {
                    gvIdx = i;
                }
            }

            _gameVersionCombo.DialogTitle = content.GameVersionLabel;
            _gameVersionCombo.SetItems(gvLabels, gvIdx);

            _loaderCombo.Visible = content.ShowLoaderFilter;
            if (content.ShowLoaderFilter)
            {
                var loaderLabels = new List<string>();
                int loaderIdx = 0;
                for (int i = 0; i < content.Loaders.Count; i++)
                {
                    loaderLabels.Add(content.Loaders[i].Label);
                    if (ReferenceEquals(content.Loaders[i], content.SelectedLoader))
                    {
                        loaderIdx = i;
                    }
                }

                _loaderCombo.DialogTitle = content.LoaderLabel;
                _loaderCombo.SetItems(loaderLabels, loaderIdx);
            }

            _worldCombo.Visible = content.IsDataPackSection && content.Worlds.Count > 0;
            if (_worldCombo.Visible)
            {
                var worldLabels = new List<string>();
                int worldIdx = 0;
                for (int i = 0; i < content.Worlds.Count; i++)
                {
                    worldLabels.Add(content.Worlds[i].Name);
                    if (ReferenceEquals(content.Worlds[i], content.SelectedWorld))
                    {
                        worldIdx = i;
                    }
                }

                _worldCombo.DialogTitle = content.SelectWorldLabel;
                _worldCombo.SetItems(worldLabels, worldIdx);
            }

            var sortLabels = new List<string>();
            int sortIdx = 0;
            for (int i = 0; i < content.Sorts.Count; i++)
            {
                sortLabels.Add(content.Sorts[i].Label);
                if (ReferenceEquals(content.Sorts[i], content.SelectedSort))
                {
                    sortIdx = i;
                }
            }

            _sortCombo.DialogTitle = content.SortLabel;
            _sortCombo.SetItems(sortLabels, sortIdx);

            _resourceHintLabel.Text = content.ShowNoWorldsHint ? content.NoWorldsHint : content.TargetHint;

            _displayedResults.Clear();
            var resultRows = new List<string>();
            int selectedIdx = -1;
            if (content.Results != null)
            {
                for (int i = 0; i < content.Results.Count; i++)
                {
                    SearchResultRow row = content.Results[i];
                    _displayedResults.Add(row);
                    string desc = TuiComponents.Truncate(row.Description, 46);
                    resultRows.Add(string.Format(
                        CultureInfo.CurrentCulture,
                        "{0} [{1}]  ↓{2}  {3}",
                        row.Name,
                        row.Source,
                        row.Downloads,
                        desc));
                    if (ReferenceEquals(row, content.SelectedResult))
                    {
                        selectedIdx = i;
                    }
                }
            }

            bool hasResults = resultRows.Count > 0;
            _resultsList.Visible = hasResults;
            _resultsStatusLabel.Visible = !hasResults;
            _retrySearchButton.Visible = content.ShowSearchFailure;
            _retrySearchButton.Text = content.RetryLabel;

            if (content.ShowInitialLoading)
            {
                _resultsStatusLabel.Text = content.LoadingLabel;
            }
            else if (content.ShowSearchFailure)
            {
                _resultsStatusLabel.Text = content.SourceErrorText;
            }
            else
            {
                _resultsStatusLabel.Text = content.EmptySearchLabel + TuiComponents.SeparatorDot + content.EmptySearchHint;
            }

            TuiComponents.SetListItems(_resultsList, resultRows, selectedIdx);
            _openDetailsButton.Text = content.DetailsLabel;
            _openDetailsButton.Enabled = content.SelectedResult != null;
        }

        private void RefreshDetailsPane()
        {
            ContentViewModel content = _viewModel.Content;
            if (content == null)
            {
                return;
            }

            _detailsBackButton.Text = "← " + content.DetailBackLabel;
            _mcmodButton.Text = content.McmodIntroLabel;
            _websiteButton.Text = content.OpenWebsiteLabel;

            SearchResultRow selected = content.SelectedResult;
            string name = selected == null ? (content.Details?.Name ?? string.Empty) : selected.Name;
            string author = selected == null ? (content.Details?.Author ?? string.Empty) : selected.Author;
            string source = selected == null ? string.Empty : selected.Source.ToString();
            _detailsTitleLabel.Text = name + (string.IsNullOrEmpty(author) ? string.Empty : TuiComponents.SeparatorDot + author)
                + (string.IsNullOrEmpty(source) ? string.Empty : " [" + source + "]");

            string downloads = selected == null ? "-" : selected.Downloads.ToString(CultureInfo.CurrentCulture);
            string loader = selected != null && !string.IsNullOrEmpty(selected.LoaderLabel)
                ? selected.LoaderLabel
                : (content.SelectedLoader?.Label ?? "-");
            string updated = selected == null || string.IsNullOrEmpty(selected.UpdatedText) ? "-" : selected.UpdatedText;
            _detailsFactsLabel.Text = content.DetailDownloadsLabel + ": " + downloads
                + TuiComponents.SeparatorDot + content.DetailLoaderLabel + ": " + loader
                + TuiComponents.SeparatorDot + content.DetailUpdatedLabel + ": " + updated;

            _detailsBodyFrame.Title = content.DetailsLabel;
            var bodyBuilder = new StringBuilder();
            if (selected != null && !string.IsNullOrEmpty(selected.Description))
            {
                bodyBuilder.AppendLine(selected.Description);
            }

            if (content.HasMcmodIntro && content.McmodIntro != null && !string.IsNullOrEmpty(content.McmodIntro.Text))
            {
                bodyBuilder.AppendLine();
                bodyBuilder.AppendLine("[" + content.McmodIntroLabel + "]");
                bodyBuilder.AppendLine(content.McmodIntro.Text);
            }

            if (content.HasDetailsBody && content.Details != null && !string.IsNullOrEmpty(content.Details.Body))
            {
                bodyBuilder.AppendLine();
                bodyBuilder.AppendLine(content.Details.Body);
            }

            _detailsBodyText.Text = bodyBuilder.ToString().Trim();

            _detailsFilesFrame.Title = content.DetailVersionsTitleLabel;
            _displayedDetailEntries.Clear();
            var rows = new List<string>();
            if (content.IsLoadingDetails)
            {
                rows.Add(content.LoadingLabel);
            }
            else if (content.DetailsLoadFailed)
            {
                rows.Add(content.DetailErrorText);
            }
            else if (content.HasDetailGroups && content.DetailFileGroups != null)
            {
                for (int g = 0; g < content.DetailFileGroups.Count; g++)
                {
                    DetailFileGroup group = content.DetailFileGroups[g];
                    _displayedDetailEntries.Add(new DetailFileEntryItem(group, null));
                    string arrow = group.IsExpanded ? TuiComponents.ExpandedArrow : TuiComponents.BulletArrow;
                    rows.Add(arrow + " " + group.Title);
                    if (group.IsExpanded && group.Items != null)
                    {
                        for (int f = 0; f < group.Items.Count; f++)
                        {
                            DetailFileRow file = group.Items[f];
                            _displayedDetailEntries.Add(new DetailFileEntryItem(null, file));
                            rows.Add("   [" + file.TypeLabel + "] " + file.Name + TuiComponents.SeparatorDot + file.MetaText);
                        }
                    }
                }
            }
            else if (content.ShowNoCompatibleFiles)
            {
                rows.Add(content.NoCompatibleFileTitleLabel + TuiComponents.SeparatorDot + content.NoCompatibleFileLabel);
            }

            TuiComponents.SetListItems(_detailsFilesList, rows, _detailsFilesList.SelectedItem);
            _retryDetailsButton.Visible = content.DetailsLoadFailed;
            _retryDetailsButton.Text = content.RetryLabel;
            _installFileButton.Text = content.InstallActionLabel;
            _installFileButton.Enabled = !content.IsLoadingDetails && content.HasDetailGroups;
        }

        private sealed class DetailFileEntryItem
        {
            public DetailFileEntryItem(DetailFileGroup group, DetailFileRow file)
            {
                Group = group;
                File = file;
            }

            public DetailFileGroup Group { get; private set; }
            public DetailFileRow File { get; private set; }
        }
    }
}
