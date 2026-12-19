using System;
using System.Collections.Generic;
using System.ComponentModel;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Game;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views
{
    internal sealed class LoaderSelectionPanel : View
    {
        private readonly LoaderSelectionViewModel _viewModel;
        private readonly Label _loadingLabel;
        private readonly FrameView _cardsFrame;
        private readonly ListView _cardsList;
        private readonly FrameView _detailFrame;
        private readonly Label _detailHeaderLabel;
        private readonly TextField _versionSearchInput;
        private readonly ListView _versionsList;
        private readonly Button _showAllButton;
        private readonly CheckBox _fabricApiCheck;
        private readonly CheckBox _qslCheck;
        private readonly CheckBox _liteLoaderCheck;
        private readonly Label _optiFineHintLabel;
        private readonly TextField _optiFineSearchInput;
        private readonly ListView _optiFineList;
        private readonly Button _showAllOptiFineButton;
        private readonly Label _warningLabel;

        private readonly List<LoaderVersionItemViewModel> _displayedMainVersions = new List<LoaderVersionItemViewModel>();
        private readonly List<LoaderVersionItemViewModel> _displayedOptiFineVersions = new List<LoaderVersionItemViewModel>();
        private bool _updating;

        public LoaderSelectionPanel(LoaderSelectionViewModel viewModel)
        {
            _viewModel = viewModel;
            Width = Dim.Fill();
            Height = Dim.Fill();
            ColorScheme = TuiTheme.Canvas;
            CanFocus = true;

            _loadingLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.AccentLabel,
            };

            _cardsFrame = TuiComponents.CreateCard(string.Empty);
            _cardsFrame.X = 0;
            _cardsFrame.Y = 0;
            _cardsFrame.Width = 26;
            _cardsFrame.Height = Dim.Fill(2);

            _cardsList = TuiComponents.CreateListView();
            _cardsList.X = 0;
            _cardsList.Y = 0;
            _cardsList.Width = Dim.Fill();
            _cardsList.Height = Dim.Fill();
            _cardsList.SelectedItemChanged += (sender, args) =>
            {
                if (!_updating && args.Item >= 0 && args.Item < _viewModel.Cards.Count)
                {
                    LoaderCardViewModel card = _viewModel.Cards[args.Item];
                    if (card.IsAvailable && !card.IsExpanded)
                    {
                        TuiComponents.ExecuteCommand(_viewModel.ToggleCardCommand, card);
                    }
                }
            };
            _cardsList.OpenSelectedItem += (sender, args) =>
            {
                if (args.Item >= 0 && args.Item < _viewModel.Cards.Count)
                {
                    LoaderCardViewModel card = _viewModel.Cards[args.Item];
                    if (card.IsAvailable)
                    {
                        TuiComponents.ExecuteCommand(_viewModel.ToggleCardCommand, card);
                    }
                }
            };
            _cardsFrame.Add(_cardsList);

            _detailFrame = TuiComponents.CreateCard(string.Empty);
            _detailFrame.X = Pos.Right(_cardsFrame) + 1;
            _detailFrame.Y = 0;
            _detailFrame.Width = Dim.Fill();
            _detailFrame.Height = Dim.Fill(2);

            _detailHeaderLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };

            _versionSearchInput = TuiComponents.CreateInput();
            _versionSearchInput.X = 0;
            _versionSearchInput.Y = 1;
            _versionSearchInput.Width = Dim.Fill(16);
            _versionSearchInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.VersionSearchText = _versionSearchInput.Text ?? string.Empty;
                }
            };

            _showAllButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ToggleShowAllCommand));
            _showAllButton.X = Pos.AnchorEnd(15);
            _showAllButton.Y = 1;
            _showAllButton.Width = 15;

            _versionsList = TuiComponents.CreateListView();
            _versionsList.X = 0;
            _versionsList.Y = 2;
            _versionsList.Width = Dim.Fill();
            _versionsList.Height = Dim.Fill(3);
            _versionsList.SelectedItemChanged += (sender, args) =>
            {
                if (!_updating && args.Item >= 0 && args.Item < _displayedMainVersions.Count)
                {
                    _viewModel.SelectedVersion = _displayedMainVersions[args.Item];
                }
            };

            _fabricApiCheck = new CheckBox
            {
                X = 0,
                Y = Pos.AnchorEnd(2),
                ColorScheme = TuiTheme.Card,
            };
            _fabricApiCheck.CheckedStateChanged += (sender, args) =>
            {
                if (!_updating && _viewModel.ExpandedCard != null)
                {
                    _viewModel.ExpandedCard.WithFabricApi = _fabricApiCheck.CheckedState == CheckState.Checked;
                }
            };

            _qslCheck = new CheckBox
            {
                X = 0,
                Y = Pos.AnchorEnd(2),
                ColorScheme = TuiTheme.Card,
            };
            _qslCheck.CheckedStateChanged += (sender, args) =>
            {
                if (!_updating && _viewModel.ExpandedCard != null)
                {
                    _viewModel.ExpandedCard.WithQsl = _qslCheck.CheckedState == CheckState.Checked;
                }
            };

            _liteLoaderCheck = new CheckBox
            {
                X = 0,
                Y = Pos.AnchorEnd(1),
                ColorScheme = TuiTheme.Card,
            };
            _liteLoaderCheck.CheckedStateChanged += (sender, args) =>
            {
                if (!_updating && _viewModel.ExpandedCard != null)
                {
                    _viewModel.ExpandedCard.WithLiteLoader = _liteLoaderCheck.CheckedState == CheckState.Checked;
                }
            };

            _optiFineHintLabel = new Label
            {
                X = 0,
                Y = 1,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };

            _optiFineSearchInput = TuiComponents.CreateInput();
            _optiFineSearchInput.X = 0;
            _optiFineSearchInput.Y = 2;
            _optiFineSearchInput.Width = Dim.Fill(16);
            _optiFineSearchInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.OptiFineSearchText = _optiFineSearchInput.Text ?? string.Empty;
                }
            };

            _showAllOptiFineButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ToggleShowAllOptiFineCommand));
            _showAllOptiFineButton.X = Pos.AnchorEnd(15);
            _showAllOptiFineButton.Y = 2;
            _showAllOptiFineButton.Width = 15;

            _optiFineList = TuiComponents.CreateListView();
            _optiFineList.X = 0;
            _optiFineList.Y = 3;
            _optiFineList.Width = Dim.Fill();
            _optiFineList.Height = Dim.Fill();
            _optiFineList.SelectedItemChanged += (sender, args) =>
            {
                if (!_updating && args.Item >= 0 && args.Item < _displayedOptiFineVersions.Count)
                {
                    _viewModel.SelectedOptiFineVersion = _displayedOptiFineVersions[args.Item];
                }
            };

            _detailFrame.Add(
                _detailHeaderLabel,
                _versionSearchInput,
                _showAllButton,
                _versionsList,
                _fabricApiCheck,
                _qslCheck,
                _liteLoaderCheck,
                _optiFineHintLabel,
                _optiFineSearchInput,
                _showAllOptiFineButton,
                _optiFineList);

            _warningLabel = new Label
            {
                X = 0,
                Y = Pos.AnchorEnd(1),
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.WarningLabel,
            };

            Add(_loadingLabel, _cardsFrame, _detailFrame, _warningLabel);

            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            for (int i = 0; i < _viewModel.Cards.Count; i++)
            {
                _viewModel.Cards[i].PropertyChanged += OnCardPropertyChanged;
            }

            Refresh();
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            Refresh();
        }

        private void OnCardPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            Refresh();
        }

        public void ApplyTheme()
        {
            ColorScheme = TuiTheme.Canvas;
            _loadingLabel.ColorScheme = TuiTheme.AccentLabel;
            _cardsFrame.ColorScheme = TuiTheme.Card;
            _cardsList.ColorScheme = TuiTheme.List;
            _detailFrame.ColorScheme = TuiTheme.Card;
            _detailHeaderLabel.ColorScheme = TuiTheme.Muted;
            _versionSearchInput.ColorScheme = TuiTheme.Input;
            _showAllButton.ColorScheme = TuiTheme.SecondaryButton;
            _versionsList.ColorScheme = TuiTheme.List;
            _fabricApiCheck.ColorScheme = TuiTheme.Card;
            _qslCheck.ColorScheme = TuiTheme.Card;
            _liteLoaderCheck.ColorScheme = TuiTheme.Card;
            _optiFineHintLabel.ColorScheme = TuiTheme.Muted;
            _optiFineSearchInput.ColorScheme = TuiTheme.Input;
            _showAllOptiFineButton.ColorScheme = TuiTheme.SecondaryButton;
            _optiFineList.ColorScheme = TuiTheme.List;
            _warningLabel.ColorScheme = TuiTheme.WarningLabel;
            SetNeedsDraw();
        }

        public void Refresh()
        {
            if (_updating)
            {
                return;
            }

            _updating = true;
            try
            {
                _loadingLabel.Visible = _viewModel.IsLoading;
                _loadingLabel.Text = _viewModel.LoadingText;

                int topY = _viewModel.IsLoading ? 1 : 0;
                _cardsFrame.Y = topY;
                _detailFrame.Y = topY;

                var cardRows = new List<string>();
                int selectedCardIdx = -1;
                for (int i = 0; i < _viewModel.Cards.Count; i++)
                {
                    LoaderCardViewModel card = _viewModel.Cards[i];
                    string mark = card.IsSelected ? TuiComponents.ActiveDot : (card.IsAvailable ? TuiComponents.InactiveDot : TuiComponents.CrossGlyph);
                    string suffix = card.HasRowValue ? " (" + card.RowValueText + ")" : string.Empty;
                    if (card.IsFailed)
                    {
                        suffix = " [" + _viewModel.LoadFailedText + "]";
                    }

                    cardRows.Add(mark + " " + card.Label + suffix);
                    if (card.IsExpanded || (selectedCardIdx < 0 && card.IsSelected))
                    {
                        selectedCardIdx = i;
                    }
                }

                TuiComponents.SetListItems(_cardsList, cardRows, selectedCardIdx);

                LoaderCardViewModel active = _viewModel.ExpandedCard ?? _viewModel.SelectedCard;
                _detailFrame.Title = active == null ? string.Empty : active.Label;
                _detailHeaderLabel.Text = active == null ? string.Empty : active.Description;

                bool isOptiFineCard = active != null && active.IsAddOnRow;
                bool showMain = !isOptiFineCard && _viewModel.HasMainVersions;

                _versionSearchInput.Visible = showMain;
                _versionSearchInput.Caption = _viewModel.SearchHintText;
                TuiComponents.SetFieldText(_versionSearchInput, _viewModel.VersionSearchText);
                _showAllButton.Visible = showMain;
                _showAllButton.Text = _viewModel.ToggleShowAllText ?? string.Empty;
                _versionsList.Visible = showMain;

                _displayedMainVersions.Clear();
                var mainRows = new List<string>();
                int selectedVerIdx = -1;
                if (showMain && _viewModel.VisibleVersions != null)
                {
                    for (int i = 0; i < _viewModel.VisibleVersions.Count; i++)
                    {
                        LoaderVersionItemViewModel item = _viewModel.VisibleVersions[i];
                        _displayedMainVersions.Add(item);
                        string badge = string.IsNullOrEmpty(item.BadgeText) ? string.Empty : " [" + item.BadgeText + "]";
                        mainRows.Add(item.Label + badge);
                        if (ReferenceEquals(item, _viewModel.SelectedVersion))
                        {
                            selectedVerIdx = i;
                        }
                    }
                }

                TuiComponents.SetListItems(_versionsList, mainRows, selectedVerIdx);

                _fabricApiCheck.Visible = active != null && active.ShowFabricApi;
                _fabricApiCheck.Text = _viewModel.FabricApiLabel;
                if (active != null)
                {
                    TuiComponents.SetCheckState(_fabricApiCheck, active.WithFabricApi);
                }

                _qslCheck.Visible = active != null && active.ShowQsl;
                _qslCheck.Text = _viewModel.QslLabel;
                if (active != null)
                {
                    TuiComponents.SetCheckState(_qslCheck, active.WithQsl);
                }

                _liteLoaderCheck.Visible = active != null && active.ShowLiteLoader;
                _liteLoaderCheck.Text = _viewModel.LiteLoaderLabel;
                if (active != null)
                {
                    TuiComponents.SetCheckState(_liteLoaderCheck, active.WithLiteLoader);
                }

                _optiFineHintLabel.Visible = isOptiFineCard;
                _optiFineHintLabel.Text = active == null ? string.Empty : (active.OptiFineHint ?? string.Empty);

                bool showOptiFinePicker = isOptiFineCard && _viewModel.ShowOptiFineVersionPicker;
                _optiFineSearchInput.Visible = showOptiFinePicker && _viewModel.HasMultipleOptiFineVersions;
                _optiFineSearchInput.Caption = _viewModel.SearchHintText;
                TuiComponents.SetFieldText(_optiFineSearchInput, _viewModel.OptiFineSearchText);
                _showAllOptiFineButton.Visible = showOptiFinePicker && _viewModel.HasMultipleOptiFineVersions;
                _showAllOptiFineButton.Text = _viewModel.ToggleAllOptiFineText ?? string.Empty;
                _optiFineList.Visible = showOptiFinePicker;

                _displayedOptiFineVersions.Clear();
                var optiRows = new List<string>();
                int selectedOptiIdx = -1;
                if (showOptiFinePicker && _viewModel.VisibleOptiFineVersions != null)
                {
                    for (int i = 0; i < _viewModel.VisibleOptiFineVersions.Count; i++)
                    {
                        LoaderVersionItemViewModel item = _viewModel.VisibleOptiFineVersions[i];
                        _displayedOptiFineVersions.Add(item);
                        string badge = string.IsNullOrEmpty(item.BadgeText) ? string.Empty : " [" + item.BadgeText + "]";
                        optiRows.Add(item.Label + badge);
                        if (ReferenceEquals(item, _viewModel.SelectedOptiFineVersion))
                        {
                            selectedOptiIdx = i;
                        }
                    }
                }

                TuiComponents.SetListItems(_optiFineList, optiRows, selectedOptiIdx);

                _warningLabel.Visible = _viewModel.HasWarning;
                _warningLabel.Text = _viewModel.WarningText ?? string.Empty;
            }
            finally
            {
                _updating = false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
                for (int i = 0; i < _viewModel.Cards.Count; i++)
                {
                    _viewModel.Cards[i].PropertyChanged -= OnCardPropertyChanged;
                }
            }

            base.Dispose(disposing);
        }
    }
}
