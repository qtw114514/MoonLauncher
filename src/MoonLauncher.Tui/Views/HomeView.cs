using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Ui.Plugins;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views
{
    internal sealed class HomeView : PageView
    {
        private readonly HomeViewModel _viewModel;
        private readonly FrameView _leftRail;
        private readonly FrameView _accountCard;
        private readonly Label _accountNameLabel;
        private readonly Label _accountTypeLabel;
        private readonly Button _switchAccountButton;
        private readonly Button _newAccountButton;
        private readonly FrameView _versionCard;
        private readonly Label _versionNameLabel;
        private readonly Label _versionLoaderLabel;
        private readonly Button _versionSettingsButton;
        private readonly Button _versionDetailButton;
        private readonly Button _launchButton;
        private readonly Button _exportScriptButton;
        private readonly FrameView _versionListCard;
        private readonly TextField _versionSearchInput;
        private readonly ListView _versionList;
        private readonly Label _noVersionLabel;
        private readonly Button _installVersionButton;

        private readonly View _rightPane;
        private readonly View _pluginCardsContainer;
        private readonly List<View> _pluginCardViews = new List<View>();
        private readonly FrameView _widgetsCard;
        private readonly TextView _widgetsText;
        private readonly FrameView _preparingCard;
        private readonly Label _preparingTitleLabel;
        private readonly ProgressBar _preparingBar;
        private readonly Label _preparingStatusLabel;
        private readonly Button _cancelLaunchButton;
        private readonly FrameView _runningCard;
        private readonly Label _runningTitleLabel;
        private readonly Button _openFolderButton;
        private readonly Button _killGameButton;
        private readonly TextView _gameLogView;
        private readonly FrameView _welcomeCard;
        private readonly Label _welcomeBanner;
        private readonly Label _welcomeSummaryLabel;
        private readonly Label _statusLabel;

        private readonly List<HomeVersionItem> _displayedVersions = new List<HomeVersionItem>();
        private object _pulseToken;

        public HomeView(HomeViewModel viewModel)
        {
            _viewModel = viewModel;

            _leftRail = TuiComponents.CreateRail(string.Empty, 44);

            _accountCard = TuiComponents.CreateCard(string.Empty);
            _accountCard.X = 0;
            _accountCard.Y = 0;
            _accountCard.Width = Dim.Fill();
            _accountCard.Height = 5;

            _accountNameLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Card,
            };
            _accountTypeLabel = new Label
            {
                X = 0,
                Y = 1,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };
            _switchAccountButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenAccountManagerCommand));
            _switchAccountButton.X = 0;
            _switchAccountButton.Y = 2;

            _newAccountButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenNewAccountDialogCommand));
            _newAccountButton.X = Pos.Right(_switchAccountButton) + 1;
            _newAccountButton.Y = 2;

            _accountCard.Add(_accountNameLabel, _accountTypeLabel, _switchAccountButton, _newAccountButton);

            _versionCard = TuiComponents.CreateCard(string.Empty);
            _versionCard.X = 0;
            _versionCard.Y = Pos.Bottom(_accountCard);
            _versionCard.Width = Dim.Fill();
            _versionCard.Height = 5;

            _versionNameLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.AccentLabel,
            };
            _versionLoaderLabel = new Label
            {
                X = 0,
                Y = 1,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };
            _versionDetailButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenSelectedInstanceOrDownloadCommand));
            _versionDetailButton.X = 0;
            _versionDetailButton.Y = 2;

            _versionSettingsButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
            {
                if (_viewModel.SelectedVersionItem != null)
                {
                    TuiComponents.ExecuteCommand(_viewModel.OpenVersionSettingsPageCommand, _viewModel.SelectedVersionItem);
                }
            });
            _versionSettingsButton.X = Pos.Right(_versionDetailButton) + 1;
            _versionSettingsButton.Y = 2;

            _versionCard.Add(_versionNameLabel, _versionLoaderLabel, _versionDetailButton, _versionSettingsButton);

            _launchButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.LaunchCommand));
            _launchButton.X = 0;
            _launchButton.Y = Pos.Bottom(_versionCard) + 1;
            _launchButton.Width = Dim.Fill(19);

            _exportScriptButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ExportScriptCommand));
            _exportScriptButton.X = Pos.AnchorEnd(18);
            _exportScriptButton.Y = Pos.Bottom(_versionCard) + 1;
            _exportScriptButton.Width = 18;

            _versionListCard = TuiComponents.CreateCard(string.Empty);
            _versionListCard.X = 0;
            _versionListCard.Y = Pos.Bottom(_launchButton) + 1;
            _versionListCard.Width = Dim.Fill();
            _versionListCard.Height = Dim.Fill(2);

            _versionSearchInput = TuiComponents.CreateInput();
            _versionSearchInput.X = 0;
            _versionSearchInput.Y = 0;
            _versionSearchInput.Width = Dim.Fill();
            _versionSearchInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.VersionSearchText = _versionSearchInput.Text ?? string.Empty;
                }
            };

            _versionList = TuiComponents.CreateListView();
            _versionList.X = 0;
            _versionList.Y = 2;
            _versionList.Width = Dim.Fill();
            _versionList.Height = Dim.Fill();
            _versionList.SelectedItemChanged += (sender, args) =>
            {
                if (!IsUpdating && args.Item >= 0 && args.Item < _displayedVersions.Count)
                {
                    _viewModel.SelectedVersionItem = _displayedVersions[args.Item];
                }
            };
            _versionList.OpenSelectedItem += (sender, args) =>
            {
                if (args.Item >= 0 && args.Item < _displayedVersions.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.OpenVersionSettingsPageCommand, _displayedVersions[args.Item]);
                }
            };

            _noVersionLabel = new Label
            {
                X = 0,
                Y = 3,
                Width = Dim.Fill(),
                Height = 4,
                ColorScheme = TuiTheme.Muted,
            };

            _versionListCard.Add(_versionSearchInput, _versionList, _noVersionLabel);

            _installVersionButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenVersionSettingsCommand));
            _installVersionButton.X = 0;
            _installVersionButton.Y = Pos.AnchorEnd(1);
            _installVersionButton.Width = Dim.Fill();

            _leftRail.Add(
                _accountCard,
                _versionCard,
                _launchButton,
                _exportScriptButton,
                _versionListCard,
                _installVersionButton);

            _rightPane = new View
            {
                X = Pos.Right(_leftRail) + 1,
                Y = 0,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

            _pluginCardsContainer = new View
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                Height = 0,
                Visible = false,
                ColorScheme = TuiTheme.Canvas,
            };

            _widgetsCard = TuiComponents.CreateCard(L.Widgets.Title);
            _widgetsCard.X = 0;
            _widgetsCard.Y = 0;
            _widgetsCard.Width = Dim.Fill();
            _widgetsCard.Height = 6;

            _widgetsText = new TextView
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ReadOnly = true,
                WordWrap = true,
                ColorScheme = TuiTheme.Card,
            };
            _widgetsCard.Add(_widgetsText);

            _preparingCard = TuiComponents.CreateCard(string.Empty);
            _preparingCard.X = 0;
            _preparingCard.Y = 0;
            _preparingCard.Width = Dim.Fill();
            _preparingCard.Height = 7;

            _preparingTitleLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(14),
                ColorScheme = TuiTheme.AccentLabel,
            };
            _cancelLaunchButton = TuiComponents.CreateDangerButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.CancelLaunchCommand));
            _cancelLaunchButton.X = Pos.AnchorEnd(12);
            _cancelLaunchButton.Y = 0;

            _preparingBar = new ProgressBar
            {
                X = 0,
                Y = 2,
                Width = Dim.Fill(),
                Height = 1,
                ProgressBarStyle = ProgressBarStyle.MarqueeContinuous,
                ColorScheme = TuiTheme.AccentLabel,
            };
            _preparingStatusLabel = new Label
            {
                X = 0,
                Y = 3,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };
            _preparingCard.Add(_preparingTitleLabel, _cancelLaunchButton, _preparingBar, _preparingStatusLabel);

            _runningCard = TuiComponents.CreateCard(string.Empty);
            _runningCard.X = 0;
            _runningCard.Y = 0;
            _runningCard.Width = Dim.Fill();
            _runningCard.Height = Dim.Fill();

            _runningTitleLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(30),
                ColorScheme = TuiTheme.SuccessLabel,
            };
            _openFolderButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenGameFolderCommand));
            _openFolderButton.X = Pos.AnchorEnd(28);
            _openFolderButton.Y = 0;

            _killGameButton = TuiComponents.CreateDangerButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.KillGameCommand));
            _killGameButton.X = Pos.AnchorEnd(13);
            _killGameButton.Y = 0;

            _gameLogView = new TextView
            {
                X = 0,
                Y = 2,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ReadOnly = true,
                WordWrap = false,
                ColorScheme = TuiTheme.Log,
            };
            _runningCard.Add(_runningTitleLabel, _openFolderButton, _killGameButton, _gameLogView);

            _welcomeCard = TuiComponents.CreateCard(string.Empty);
            _welcomeCard.X = 0;
            _welcomeCard.Y = 0;
            _welcomeCard.Width = Dim.Fill();
            _welcomeCard.Height = Dim.Fill();

            _welcomeBanner = new Label
            {
                X = Pos.Center(),
                Y = 2,
                ColorScheme = TuiTheme.AccentLabel,
                Text = BuildMoonBanner(),
            };
            _welcomeSummaryLabel = new Label
            {
                X = 2,
                Y = Pos.Bottom(_welcomeBanner) + 2,
                Width = Dim.Fill(2),
                Height = 6,
                ColorScheme = TuiTheme.Card,
            };
            _statusLabel = new Label
            {
                X = 2,
                Y = Pos.AnchorEnd(2),
                Width = Dim.Fill(2),
                ColorScheme = TuiTheme.Muted,
            };
            _welcomeCard.Add(_welcomeBanner, _welcomeSummaryLabel, _statusLabel);

            _rightPane.Add(_pluginCardsContainer, _widgetsCard, _preparingCard, _runningCard, _welcomeCard);
            Add(_leftRail, _rightPane);

            Subscribe(_viewModel, OnViewModelChanged);
            _viewModel.PluginWidgets.CollectionChanged += OnWidgetsChanged;
            if (_viewModel.PluginUi != null)
            {
                _viewModel.PluginUi.Changed += OnPluginUiChanged;
                _viewModel.PluginUi.HomeCards.CollectionChanged += OnPluginCardsChanged;
            }

            RefreshAll();
        }

        private static string BuildMoonBanner()
        {
            var sb = new StringBuilder();
            sb.AppendLine("╭───────────────────────────────────────╮");
            sb.AppendLine("│      ☽   M O O N L A U N C H E R      │");
            sb.Append("╰───────────────────────────────────────╯");
            return sb.ToString();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            RefreshAll();
        }

        private void OnWidgetsChanged(object sender, NotifyCollectionChangedEventArgs args)
        {
            RefreshWidgets();
            RefreshRightPane();
        }

        private void OnPluginUiChanged(object sender, EventArgs args)
        {
            RefreshWidgets();
            RefreshRightPane();
        }

        private void OnPluginCardsChanged(object sender, NotifyCollectionChangedEventArgs args)
        {
            RefreshWidgets();
            RefreshRightPane();
        }

        public override void ApplyTheme()
        {
            base.ApplyTheme();
            _leftRail.ColorScheme = TuiTheme.Sidebar;
            _accountCard.ColorScheme = TuiTheme.Card;
            _accountNameLabel.ColorScheme = TuiTheme.Card;
            _accountTypeLabel.ColorScheme = TuiTheme.Muted;
            _switchAccountButton.ColorScheme = TuiTheme.SecondaryButton;
            _newAccountButton.ColorScheme = TuiTheme.SecondaryButton;
            _versionCard.ColorScheme = TuiTheme.Card;
            _versionNameLabel.ColorScheme = TuiTheme.AccentLabel;
            _versionLoaderLabel.ColorScheme = TuiTheme.Muted;
            _versionDetailButton.ColorScheme = TuiTheme.SecondaryButton;
            _versionSettingsButton.ColorScheme = TuiTheme.SecondaryButton;
            _launchButton.ColorScheme = TuiTheme.PrimaryButton;
            _exportScriptButton.ColorScheme = TuiTheme.SecondaryButton;
            _versionListCard.ColorScheme = TuiTheme.Card;
            _versionSearchInput.ColorScheme = TuiTheme.Input;
            _versionList.ColorScheme = TuiTheme.List;
            _noVersionLabel.ColorScheme = TuiTheme.Muted;
            _installVersionButton.ColorScheme = TuiTheme.SecondaryButton;
            _rightPane.ColorScheme = TuiTheme.Canvas;
            _pluginCardsContainer.ColorScheme = TuiTheme.Canvas;
            _widgetsCard.ColorScheme = TuiTheme.Card;
            _widgetsText.ColorScheme = TuiTheme.Card;
            _preparingCard.ColorScheme = TuiTheme.Card;
            _preparingTitleLabel.ColorScheme = TuiTheme.AccentLabel;
            _cancelLaunchButton.ColorScheme = TuiTheme.DangerButton;
            _preparingBar.ColorScheme = TuiTheme.AccentLabel;
            _preparingStatusLabel.ColorScheme = TuiTheme.Muted;
            _runningCard.ColorScheme = TuiTheme.Card;
            _runningTitleLabel.ColorScheme = TuiTheme.SuccessLabel;
            _openFolderButton.ColorScheme = TuiTheme.SecondaryButton;
            _killGameButton.ColorScheme = TuiTheme.DangerButton;
            _gameLogView.ColorScheme = TuiTheme.Log;
            _welcomeCard.ColorScheme = TuiTheme.Card;
            _welcomeBanner.ColorScheme = TuiTheme.AccentLabel;
            _welcomeSummaryLabel.ColorScheme = TuiTheme.Card;
            _statusLabel.ColorScheme = TuiTheme.Muted;
            SetNeedsDraw();
        }

        public override void RefreshAll()
        {
            RunUpdating(() =>
            {
                _leftRail.Title = L.Ui.HomeTitle;
                _accountCard.Title = L.Ui.HomeAccount;
                _accountNameLabel.Text = (_viewModel.HasAccount ? TuiComponents.ActiveDot : TuiComponents.InactiveDot)
                    + " " + _viewModel.SelectedAccountName;
                _accountTypeLabel.Text = "  " + _viewModel.SelectedAccountTypeLabel;
                _switchAccountButton.Text = _viewModel.ManageAccountsLabel;
                _newAccountButton.Text = "+ " + _viewModel.NewAccountLabel;

                _versionCard.Title = _viewModel.CurrentVersionLabel;
                _versionNameLabel.Text = TuiComponents.BulletArrow + " " + _viewModel.SelectedVersionName;
                _versionLoaderLabel.Text = "  " + _viewModel.SelectedVersionLoaderLabel;
                _versionDetailButton.Text = _viewModel.InstanceDialogTitle;
                _versionDetailButton.Enabled = _viewModel.HasSelectedVersion;
                _versionSettingsButton.Text = L.Ui.HomeVersionSettings;
                _versionSettingsButton.Enabled = _viewModel.HasSelectedVersion;

                _launchButton.Text = TuiComponents.BulletArrow + " " + _viewModel.LaunchButtonText;
                _launchButton.Enabled = _viewModel.LaunchCommand.CanExecute(null);
                _exportScriptButton.Text = _viewModel.ExportScriptLabel;
                _exportScriptButton.Enabled = _viewModel.HasSelectedVersion;

                _versionListCard.Title = _viewModel.VersionLabel;
                _versionSearchInput.Caption = _viewModel.VersionSearchHint;
                TuiComponents.SetFieldText(_versionSearchInput, _viewModel.VersionSearchText);
                _noVersionLabel.Text = _viewModel.HomeNoVersion;
                _installVersionButton.Text = "+ " + _viewModel.InstallNewVersionLabel;

                RefreshVersionList();
                RefreshWidgets();
                RefreshRightPane();
            });
        }

        private void RefreshVersionList()
        {
            _displayedVersions.Clear();
            var rows = new List<string>();
            int selectedIndex = -1;
            IList<HomeVersionItem> items = _viewModel.FilteredVersions;
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    HomeVersionItem item = items[i];
                    _displayedVersions.Add(item);
                    string mark = item.IsCurrent ? TuiComponents.ActiveDot : " ";
                    string loaderTag = item.Loader == VersionLoader.Vanilla ? string.Empty : " [" + item.Loader + "]";
                    rows.Add(mark + " " + item.Id + loaderTag);
                    if (ReferenceEquals(item, _viewModel.SelectedVersionItem) || item.IsCurrent)
                    {
                        selectedIndex = i;
                    }
                }
            }

            bool hasItems = rows.Count > 0;
            _versionList.Visible = hasItems;
            _noVersionLabel.Visible = !hasItems;
            TuiComponents.SetListItems(_versionList, rows, selectedIndex);
        }

        private void RefreshWidgets()
        {
            RebuildPluginCards();
            _widgetsCard.Title = L.Widgets.Title;
            _widgetsCard.Y = _pluginCardsContainer.Visible ? Pos.Bottom(_pluginCardsContainer) : 0;
            bool hasWidgets = _viewModel.PluginWidgets.Count > 0;
            _widgetsCard.Visible = hasWidgets;
            if (hasWidgets)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < _viewModel.PluginWidgets.Count; i++)
                {
                    var w = _viewModel.PluginWidgets[i];
                    sb.Append(TuiComponents.ActiveDot).Append(' ').Append(w.Title);
                    if (!string.IsNullOrEmpty(w.Description))
                    {
                        sb.Append(" — ").Append(w.Description);
                    }

                    if (i + 1 < _viewModel.PluginWidgets.Count)
                    {
                        sb.AppendLine();
                    }
                }

                _widgetsText.Text = sb.ToString();
            }
        }

        private void RebuildPluginCards()
        {
            for (int i = 0; i < _pluginCardViews.Count; i++)
            {
                _pluginCardsContainer.Remove(_pluginCardViews[i]);
                _pluginCardViews[i].Dispose();
            }

            _pluginCardViews.Clear();
            if (_viewModel.PluginUi == null || _viewModel.PluginUi.HomeCards.Count == 0)
            {
                _pluginCardsContainer.Visible = false;
                _pluginCardsContainer.Height = 0;
                return;
            }

            int totalHeight = 0;
            for (int i = 0; i < _viewModel.PluginUi.HomeCards.Count; i++)
            {
                WidgetCardViewModel card = _viewModel.PluginUi.HomeCards[i];
                var frame = TuiComponents.CreateCard(card.Title ?? card.WidgetId);
                frame.X = 0;
                frame.Y = totalHeight;
                frame.Width = Dim.Fill();
                frame.ColorScheme = TuiTheme.Card;

                int innerHeight = 0;
                int rightOffset = 0;
                if (card.HasRefreshAction && card.RefreshCommand != null)
                {
                    WidgetCardViewModel capturedCard = card;
                    string refreshText = string.IsNullOrEmpty(card.RefreshLabel) ? L.Widgets.Refresh : card.RefreshLabel;
                    int width = Math.Max(8, refreshText.Length + 4);
                    rightOffset += width;
                    var refreshBtn = TuiComponents.CreateSecondaryButton(
                        refreshText,
                        () => TuiComponents.ExecuteCommand(capturedCard.RefreshCommand));
                    refreshBtn.X = Pos.AnchorEnd(rightOffset);
                    refreshBtn.Y = 0;
                    frame.Add(refreshBtn);
                    rightOffset += 1;
                    innerHeight = 1;
                }

                if (card.CanResize && card.CycleSizeCommand != null)
                {
                    WidgetCardViewModel capturedCard = card;
                    string sizeText = (card.Size ?? "md").ToUpperInvariant();
                    int width = Math.Max(6, sizeText.Length + 4);
                    rightOffset += width;
                    var sizeBtn = TuiComponents.CreateSecondaryButton(
                        sizeText,
                        () => TuiComponents.ExecuteCommand(capturedCard.CycleSizeCommand));
                    sizeBtn.X = Pos.AnchorEnd(rightOffset);
                    sizeBtn.Y = 0;
                    frame.Add(sizeBtn);
                    rightOffset += 1;
                    innerHeight = 1;
                }

                if (card.CanMoveLater && card.MoveLaterCommand != null)
                {
                    WidgetCardViewModel capturedCard = card;
                    string moveLaterText = string.IsNullOrEmpty(card.MoveLaterLabel) ? L.Widgets.MoveLater : card.MoveLaterLabel;
                    int width = Math.Max(8, moveLaterText.Length + 4);
                    rightOffset += width;
                    var downBtn = TuiComponents.CreateSecondaryButton(
                        moveLaterText,
                        () => TuiComponents.ExecuteCommand(capturedCard.MoveLaterCommand));
                    downBtn.X = Pos.AnchorEnd(rightOffset);
                    downBtn.Y = 0;
                    frame.Add(downBtn);
                    rightOffset += 1;
                    innerHeight = 1;
                }

                if (card.CanMoveEarlier && card.MoveEarlierCommand != null)
                {
                    WidgetCardViewModel capturedCard = card;
                    string moveEarlierText = string.IsNullOrEmpty(card.MoveEarlierLabel) ? L.Widgets.MoveEarlier : card.MoveEarlierLabel;
                    int width = Math.Max(8, moveEarlierText.Length + 4);
                    rightOffset += width;
                    var upBtn = TuiComponents.CreateSecondaryButton(
                        moveEarlierText,
                        () => TuiComponents.ExecuteCommand(capturedCard.MoveEarlierCommand));
                    upBtn.X = Pos.AnchorEnd(rightOffset);
                    upBtn.Y = 0;
                    frame.Add(upBtn);
                    innerHeight = 1;
                }

                int bodyHeight;
                View body = BuildTuiNode(card.Root, out bodyHeight);
                if (body != null)
                {
                    body.X = 0;
                    body.Y = innerHeight;
                    body.Width = Dim.Fill();
                    frame.Add(body);
                    innerHeight += bodyHeight;
                }

                int cardHeight = Math.Max(4, innerHeight + 2);
                frame.Height = cardHeight;
                _pluginCardsContainer.Add(frame);
                _pluginCardViews.Add(frame);
                totalHeight += cardHeight;
            }

            _pluginCardsContainer.Height = totalHeight;
            _pluginCardsContainer.Visible = true;
        }

        private static View BuildTuiNode(WidgetNodeViewModel node, out int height)
        {
            height = 0;
            if (node == null)
            {
                return null;
            }

            if (node is WidgetBoxNodeViewModel box)
            {
                return BuildTuiNode(box.Child, out height);
            }

            if (node is WidgetStackNodeViewModel stack)
            {
                var container = new View
                {
                    Width = Dim.Fill(),
                    ColorScheme = TuiTheme.Card,
                };
                int cursor = 0;
                for (int i = 0; i < stack.Children.Count; i++)
                {
                    int childHeight;
                    View child = BuildTuiNode(stack.Children[i], out childHeight);
                    if (child == null)
                    {
                        continue;
                    }

                    child.X = 0;
                    child.Y = cursor;
                    child.Width = Dim.Fill();
                    container.Add(child);
                    cursor += childHeight;
                }

                height = Math.Max(1, cursor);
                container.Height = height;
                return container;
            }

            if (node is WidgetListNodeViewModel list)
            {
                var container = new View
                {
                    Width = Dim.Fill(),
                    ColorScheme = TuiTheme.Card,
                };
                int cursor = 0;
                for (int i = 0; i < list.Items.Count; i++)
                {
                    int itemHeight;
                    View itemView = BuildTuiNode(list.Items[i], out itemHeight);
                    if (itemView == null)
                    {
                        continue;
                    }

                    itemView.X = 0;
                    itemView.Y = cursor;
                    itemView.Width = Dim.Fill();
                    container.Add(itemView);
                    cursor += itemHeight;
                }

                height = Math.Max(1, cursor);
                container.Height = height;
                return container;
            }

            if (node is WidgetTextNodeViewModel text)
            {
                height = Math.Max(1, Math.Min(text.MaxLines > 0 ? text.MaxLines : 1, 2));
                return new Label
                {
                    Text = text.Text ?? string.Empty,
                    Height = height,
                    Width = Dim.Fill(),
                    ColorScheme = text.IsBold ? TuiTheme.AccentLabel : TuiTheme.Card,
                };
            }

            if (node is WidgetBadgeNodeViewModel badge)
            {
                height = 1;
                return new Label
                {
                    Text = "[" + (badge.Content ?? string.Empty) + "]",
                    Height = 1,
                    Width = Dim.Fill(),
                    ColorScheme = badge.IsAccent ? TuiTheme.AccentLabel : TuiTheme.Muted,
                };
            }

            if (node is WidgetImageNodeViewModel image)
            {
                if (!image.HasAlt)
                {
                    return null;
                }

                height = 1;
                return new Label
                {
                    Text = "[" + image.Alt + "]",
                    Height = 1,
                    Width = Dim.Fill(),
                    ColorScheme = TuiTheme.Muted,
                };
            }

            if (node is WidgetButtonNodeViewModel button)
            {
                height = 1;
                WidgetButtonNodeViewModel captured = button;
                Button control = button.IsPrimary
                    ? TuiComponents.CreatePrimaryButton(button.Label ?? string.Empty, () => TuiComponents.ExecuteCommand(captured.ClickCommand))
                    : TuiComponents.CreateSecondaryButton(button.Label ?? string.Empty, () => TuiComponents.ExecuteCommand(captured.ClickCommand));
                control.Height = 1;
                return control;
            }

            return null;
        }

        private void RefreshRightPane()
        {
            Pos contentTop = _widgetsCard.Visible
                ? Pos.Bottom(_widgetsCard)
                : (_pluginCardsContainer.Visible ? Pos.Bottom(_pluginCardsContainer) : 0);

            bool isPreparing = _viewModel.IsPreparing;
            bool isRunning = _viewModel.IsGameRunning;

            _preparingCard.Visible = isPreparing;
            _preparingCard.Y = contentTop;
            _preparingCard.Title = _viewModel.LaunchButtonText;
            _preparingTitleLabel.Text = TuiComponents.ActiveDot + " " + _viewModel.LaunchButtonText;
            _preparingStatusLabel.Text = _viewModel.StatusText ?? string.Empty;
            _cancelLaunchButton.Text = _viewModel.CancelLaunchLabel;
            _cancelLaunchButton.Enabled = _viewModel.CancelLaunchCommand.CanExecute(null);
            UpdatePulseTimer(isPreparing);

            _runningCard.Visible = isRunning;
            _runningCard.Y = isPreparing ? Pos.Bottom(_preparingCard) : contentTop;
            _runningCard.Title = _viewModel.LaunchButtonText;
            _runningTitleLabel.Text = TuiComponents.ActiveDot + " " + _viewModel.LaunchButtonText;
            _openFolderButton.Text = _viewModel.OpenGameFolderLabel;
            _killGameButton.Text = _viewModel.KillGameLabel;
            _killGameButton.Enabled = _viewModel.KillGameCommand.CanExecute(null);
            string logText = _viewModel.GameLog ?? string.Empty;
            if (!string.Equals(_gameLogView.Text, logText, StringComparison.Ordinal))
            {
                _gameLogView.Text = logText;
                _gameLogView.MoveEnd();
            }

            _welcomeCard.Visible = !isRunning && !isPreparing;
            _welcomeCard.Y = contentTop;
            _welcomeCard.Title = L.App.Title;

            var summary = new StringBuilder();
            summary.AppendLine(_viewModel.AccountLabel + " : " + _viewModel.SelectedAccountName
                + (string.IsNullOrEmpty(_viewModel.SelectedAccountTypeLabel) ? string.Empty : " (" + _viewModel.SelectedAccountTypeLabel + ")"));
            summary.AppendLine(_viewModel.CurrentVersionLabel + " : " + _viewModel.SelectedVersionName
                + (string.IsNullOrEmpty(_viewModel.SelectedVersionLoaderLabel) ? string.Empty : " [" + _viewModel.SelectedVersionLoaderLabel + "]"));
            summary.AppendLine(_viewModel.VersionLabel + " : " + (_viewModel.Versions == null ? 0 : _viewModel.Versions.Count));
            _welcomeSummaryLabel.Text = summary.ToString();
            _statusLabel.Visible = _viewModel.HasStatusText;
            _statusLabel.Text = _viewModel.StatusText ?? string.Empty;
        }

        private void UpdatePulseTimer(bool active)
        {
            if (active && _pulseToken == null && Application.Initialized)
            {
                _pulseToken = Application.AddTimeout(TimeSpan.FromMilliseconds(160), () =>
                {
                    if (!_viewModel.IsPreparing)
                    {
                        _pulseToken = null;
                        return false;
                    }

                    _preparingBar.Pulse();
                    return true;
                });
            }
            else if (!active && _pulseToken != null)
            {
                Application.RemoveTimeout(_pulseToken);
                _pulseToken = null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UpdatePulseTimer(false);
                _viewModel.PluginWidgets.CollectionChanged -= OnWidgetsChanged;
                if (_viewModel.PluginUi != null)
                {
                    _viewModel.PluginUi.Changed -= OnPluginUiChanged;
                    _viewModel.PluginUi.HomeCards.CollectionChanged -= OnPluginCardsChanged;
                }
            }

            base.Dispose(disposing);
        }
    }
}
