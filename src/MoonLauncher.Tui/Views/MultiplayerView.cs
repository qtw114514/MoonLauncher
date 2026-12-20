using System;
using System.Collections.Generic;
using System.ComponentModel;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Multiplayer;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views
{
    internal sealed class MultiplayerView : PageView
    {
        private readonly MultiplayerViewModel _viewModel;
        private readonly FrameView _sectionBar;
        private readonly Button _taowareButton;
        private readonly Button _lanButton;
        private readonly Button _serverButton;

        private readonly View _taowarePane;
        private readonly FrameView _leftRail;
        private readonly FrameView _coreCard;
        private readonly Label _coreTitleLabel;
        private readonly Label _coreActionLabel;
        private readonly Button _installCoreButton;
        private readonly FrameView _friendsCard;
        private readonly ListView _friendsList;
        private readonly Label _friendsEmptyLabel;
        private readonly Button _inviteFriendButton;
        private readonly Button _refreshFriendsButton;
        private readonly TextField _handleInput;
        private readonly Button _pullHandleButton;
        private readonly Label _friendsHintLabel;

        private readonly FrameView _manifestsCard;
        private readonly ListView _manifestsList;
        private readonly Label _emptyManifestsLabel;

        private readonly View _rightPane;
        private readonly FrameView _createRoomCard;
        private readonly Label _p2pStatusLabel;
        private readonly Label _roomCodeLabel;
        private readonly Button _copyInviteButton;
        private readonly Label _disclaimerLabel;
        private readonly Label _createInstanceLabel;
        private readonly Button _createLaunchButton;
        private readonly Button _closeHostRoomButton;
        private readonly Button _createRoomButton;

        private readonly FrameView _joinRoomCard;
        private readonly Label _joinInviteLabel;
        private readonly TextField _inviteInput;
        private readonly Label _directAddressLabel;
        private readonly TextView _connectionLogView;
        private readonly Button _toggleLogButton;
        private readonly Button _joinLaunchButton;
        private readonly Button _closeGuestRoomButton;
        private readonly Button _joinRoomButton;

        private readonly FrameView _playersCard;
        private readonly ListView _playersList;

        private readonly FrameView _placeholderCard;
        private readonly Label _placeholderTitleLabel;
        private readonly Label _placeholderDescLabel;
        private readonly Label _placeholderTagLabel;

        private readonly View _serverListPane;
        private readonly FrameView _serverListCard;
        private readonly Label _serverListNoticeLabel;
        private readonly Label _serverListAttributionLabel;
        private readonly ListView _serverListList;
        private readonly Button _refreshServersButton;
        private readonly Button _removeServerButton;
        private readonly Button _joinServerButton;
        private readonly FrameView _addServerCard;
        private readonly TextField _newServerNameInput;
        private readonly TextField _newServerAddressInput;
        private readonly Button _addServerButton;

        public MultiplayerView(MultiplayerViewModel viewModel)
        {
            _viewModel = viewModel;

            _sectionBar = TuiComponents.CreateCard(string.Empty);
            _sectionBar.X = 0;
            _sectionBar.Y = 0;
            _sectionBar.Width = Dim.Fill();
            _sectionBar.Height = 3;

            _taowareButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.SelectSectionCommand, MultiplayerSection.Taoware));
            _taowareButton.X = 0;
            _taowareButton.Y = 0;
            _taowareButton.Width = 16;

            _lanButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.SelectSectionCommand, MultiplayerSection.Lan));
            _lanButton.X = 18;
            _lanButton.Y = 0;
            _lanButton.Width = 16;

            _serverButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.SelectSectionCommand, MultiplayerSection.Server));
            _serverButton.X = 36;
            _serverButton.Y = 0;
            _serverButton.Width = 18;

            _sectionBar.Add(_taowareButton, _lanButton, _serverButton);

            _taowarePane = new View
            {
                X = 0,
                Y = 3,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

            _leftRail = TuiComponents.CreateRail(string.Empty, 36);

            _coreCard = TuiComponents.CreateCard(string.Empty);
            _coreCard.X = 0;
            _coreCard.Y = 0;
            _coreCard.Width = Dim.Fill();
            _coreCard.Height = 6;

            _coreTitleLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(), ColorScheme = TuiTheme.Card };
            _coreActionLabel = new Label { X = 0, Y = 1, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _installCoreButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.InstallCoreCommand));
            _installCoreButton.X = 0;
            _installCoreButton.Y = 3;
            _coreCard.Add(_coreTitleLabel, _coreActionLabel, _installCoreButton);

            _friendsCard = TuiComponents.CreateCard(string.Empty);
            _friendsCard.X = 0;
            _friendsCard.Y = Pos.Bottom(_coreCard);
            _friendsCard.Width = Dim.Fill();
            _friendsCard.Height = 14;

            _friendsList = TuiComponents.CreateListView();
            _friendsList.X = 0;
            _friendsList.Y = 0;
            _friendsList.Width = Dim.Fill();
            _friendsList.Height = 7;

            _friendsEmptyLabel = new Label { X = 0, Y = 3, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _inviteFriendButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
            {
                if (_friendsList.SelectedItem >= 0 && _friendsList.SelectedItem < _viewModel.FilteredFriends.Count)
                {
                    Friend selected = _viewModel.FilteredFriends[_friendsList.SelectedItem];
                    if (selected != null && selected.CanInvite)
                    {
                        TuiComponents.ExecuteCommand(_viewModel.InviteFriendCommand, selected);
                    }
                }
            });
            _inviteFriendButton.X = 0;
            _inviteFriendButton.Y = 7;
            _inviteFriendButton.Width = 16;

            _refreshFriendsButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.LoadFriendsCommand));
            _refreshFriendsButton.X = 17;
            _refreshFriendsButton.Y = 7;
            _refreshFriendsButton.Width = Dim.Fill();

            _handleInput = TuiComponents.CreateInput();
            _handleInput.X = 0;
            _handleInput.Y = 8;
            _handleInput.Width = Dim.Fill(13);
            _handleInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.InviteHandleInput = _handleInput.Text ?? string.Empty;
                }
            };

            _pullHandleButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.PullInviteCommand));
            _pullHandleButton.X = Pos.AnchorEnd(12);
            _pullHandleButton.Y = 8;
            _pullHandleButton.Width = 12;

            _friendsHintLabel = new Label { X = 0, Y = 9, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _friendsCard.Add(_friendsList, _friendsEmptyLabel, _inviteFriendButton, _refreshFriendsButton, _handleInput, _pullHandleButton, _friendsHintLabel);

            _manifestsCard = TuiComponents.CreateCard(string.Empty);
            _manifestsCard.X = 0;
            _manifestsCard.Y = Pos.Bottom(_friendsCard);
            _manifestsCard.Width = Dim.Fill();
            _manifestsCard.Height = Dim.Fill();

            _manifestsList = TuiComponents.CreateListView();
            _manifestsList.X = 0;
            _manifestsList.Y = 0;
            _manifestsList.Width = Dim.Fill();
            _manifestsList.Height = Dim.Fill();
            _emptyManifestsLabel = new Label
            {
                X = Pos.Center(),
                Y = Pos.Center(),
                ColorScheme = TuiTheme.Muted,
            };
            _manifestsCard.Add(_manifestsList, _emptyManifestsLabel);

            _leftRail.Add(_coreCard, _friendsCard, _manifestsCard);

            _rightPane = new View
            {
                X = Pos.Right(_leftRail) + 1,
                Y = 0,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

            _createRoomCard = TuiComponents.CreateCard(string.Empty);
            _createRoomCard.X = 0;
            _createRoomCard.Y = 0;
            _createRoomCard.Width = Dim.Fill();
            _createRoomCard.Height = Dim.Percent(48);

            _p2pStatusLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(), ColorScheme = TuiTheme.AccentLabel };
            _roomCodeLabel = new Label { X = 0, Y = 1, Width = Dim.Fill(16), ColorScheme = TuiTheme.SuccessLabel };
            _copyInviteButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.CopyInviteCommand));
            _copyInviteButton.X = Pos.AnchorEnd(14);
            _copyInviteButton.Y = 1;
            _disclaimerLabel = new Label { X = 0, Y = 3, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _createInstanceLabel = new Label { X = 0, Y = Pos.AnchorEnd(2), Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };

            _createLaunchButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.LaunchGameCommand));
            _createLaunchButton.X = 0;
            _createLaunchButton.Y = Pos.AnchorEnd(1);

            _closeHostRoomButton = TuiComponents.CreateDangerButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.CloseRoomCommand));
            _closeHostRoomButton.X = Pos.AnchorEnd(28);
            _closeHostRoomButton.Y = Pos.AnchorEnd(1);

            _createRoomButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.CreateRoomCommand));
            _createRoomButton.X = Pos.AnchorEnd(13);
            _createRoomButton.Y = Pos.AnchorEnd(1);

            _createRoomCard.Add(
                _p2pStatusLabel,
                _roomCodeLabel,
                _copyInviteButton,
                _disclaimerLabel,
                _createInstanceLabel,
                _createLaunchButton,
                _closeHostRoomButton,
                _createRoomButton);

            _joinRoomCard = TuiComponents.CreateCard(string.Empty);
            _joinRoomCard.X = 0;
            _joinRoomCard.Y = Pos.Bottom(_createRoomCard);
            _joinRoomCard.Width = Dim.Fill();
            _joinRoomCard.Height = Dim.Fill();

            _joinInviteLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(), ColorScheme = TuiTheme.Card };
            _inviteInput = TuiComponents.CreateInput();
            _inviteInput.X = 0;
            _inviteInput.Y = 1;
            _inviteInput.Width = Dim.Fill();
            _inviteInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.ActivationUri = _inviteInput.Text ?? string.Empty;
                }
            };
            _directAddressLabel = new Label { X = 0, Y = 2, Width = Dim.Fill(), ColorScheme = TuiTheme.SuccessLabel };
            _connectionLogView = new TextView
            {
                X = 0,
                Y = 3,
                Width = Dim.Fill(),
                Height = Dim.Fill(2),
                ReadOnly = true,
                WordWrap = true,
                ColorScheme = TuiTheme.Log,
            };

            _toggleLogButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ToggleConnectionLogCommand));
            _toggleLogButton.X = 0;
            _toggleLogButton.Y = Pos.AnchorEnd(1);

            _joinLaunchButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.LaunchGameCommand));
            _joinLaunchButton.X = Pos.Right(_toggleLogButton) + 1;
            _joinLaunchButton.Y = Pos.AnchorEnd(1);

            _closeGuestRoomButton = TuiComponents.CreateDangerButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.CloseRoomCommand));
            _closeGuestRoomButton.X = Pos.AnchorEnd(28);
            _closeGuestRoomButton.Y = Pos.AnchorEnd(1);

            _joinRoomButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ActivateInviteCommand));
            _joinRoomButton.X = Pos.AnchorEnd(13);
            _joinRoomButton.Y = Pos.AnchorEnd(1);

            _joinRoomCard.Add(
                _joinInviteLabel,
                _inviteInput,
                _directAddressLabel,
                _connectionLogView,
                _toggleLogButton,
                _joinLaunchButton,
                _closeGuestRoomButton,
                _joinRoomButton);

            _playersCard = TuiComponents.CreateCard(string.Empty);
            _playersCard.X = 0;
            _playersCard.Y = Pos.Bottom(_createRoomCard);
            _playersCard.Width = Dim.Fill();
            _playersCard.Height = Dim.Fill();

            _playersList = TuiComponents.CreateListView();
            _playersList.X = 0;
            _playersList.Y = 0;
            _playersList.Width = Dim.Fill();
            _playersList.Height = Dim.Fill();
            _playersCard.Add(_playersList);

            _rightPane.Add(_createRoomCard, _joinRoomCard, _playersCard);
            _taowarePane.Add(_leftRail, _rightPane);

            _placeholderCard = TuiComponents.CreateCard(string.Empty);
            _placeholderCard.X = Pos.Center();
            _placeholderCard.Y = 6;
            _placeholderCard.Width = Dim.Percent(70);
            _placeholderCard.Height = 9;

            _placeholderTitleLabel = new Label { X = Pos.Center(), Y = 1, ColorScheme = TuiTheme.AccentLabel };
            _placeholderDescLabel = new Label { X = 2, Y = 3, Width = Dim.Fill(2), ColorScheme = TuiTheme.Card };
            _placeholderTagLabel = new Label { X = Pos.Center(), Y = 5, ColorScheme = TuiTheme.Muted };
            _placeholderCard.Add(_placeholderTitleLabel, _placeholderDescLabel, _placeholderTagLabel);

            _serverListPane = new View
            {
                X = 0,
                Y = 3,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

            _serverListCard = TuiComponents.CreateCard(string.Empty);
            _serverListCard.X = 0;
            _serverListCard.Y = 0;
            _serverListCard.Width = Dim.Fill();
            _serverListCard.Height = Dim.Fill(8);

            _serverListNoticeLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _serverListAttributionLabel = new Label { X = 0, Y = Pos.AnchorEnd(2), Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _serverListList = TuiComponents.CreateListView();
            _serverListList.X = 0;
            _serverListList.Y = 1;
            _serverListList.Width = Dim.Fill();
            _serverListList.Height = Dim.Fill(4);

            _refreshServersButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.RefreshServersCommand));
            _refreshServersButton.X = 0;
            _refreshServersButton.Y = Pos.AnchorEnd(1);

            _removeServerButton = TuiComponents.CreateDangerButton(string.Empty, () =>
            {
                NetworkServerRow row = SelectedServerRow();
                if (row != null)
                {
                    TuiComponents.ExecuteCommand(_viewModel.RemoveCustomServerCommand, row);
                }
            });
            _removeServerButton.X = Pos.AnchorEnd(30);
            _removeServerButton.Y = Pos.AnchorEnd(1);

            _joinServerButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
            {
                NetworkServerRow row = SelectedServerRow();
                if (row != null)
                {
                    TuiComponents.ExecuteCommand(_viewModel.JoinServerCommand, row);
                }
            });
            _joinServerButton.X = Pos.AnchorEnd(13);
            _joinServerButton.Y = Pos.AnchorEnd(1);

            _serverListCard.Add(
                _serverListNoticeLabel,
                _serverListAttributionLabel,
                _serverListList,
                _refreshServersButton,
                _removeServerButton,
                _joinServerButton);

            _addServerCard = TuiComponents.CreateCard(string.Empty);
            _addServerCard.X = 0;
            _addServerCard.Y = Pos.AnchorEnd(7);
            _addServerCard.Width = Dim.Fill();
            _addServerCard.Height = 7;

            _newServerNameInput = TuiComponents.CreateInput();
            _newServerNameInput.X = 0;
            _newServerNameInput.Y = 0;
            _newServerNameInput.Width = Dim.Fill();
            _newServerNameInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.NewServerName = _newServerNameInput.Text ?? string.Empty;
                }
            };

            _newServerAddressInput = TuiComponents.CreateInput();
            _newServerAddressInput.X = 0;
            _newServerAddressInput.Y = 1;
            _newServerAddressInput.Width = Dim.Fill();
            _newServerAddressInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.NewServerAddress = _newServerAddressInput.Text ?? string.Empty;
                }
            };

            _addServerButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.AddCustomServerCommand));
            _addServerButton.X = 0;
            _addServerButton.Y = Pos.AnchorEnd(1);

            _addServerCard.Add(_newServerNameInput, _newServerAddressInput, _addServerButton);
            _serverListPane.Add(_serverListCard, _addServerCard);

            Add(_sectionBar, _taowarePane, _placeholderCard, _serverListPane);
            Subscribe(_viewModel, OnViewModelChanged);
            RefreshAll();
        }

        private NetworkServerRow SelectedServerRow()
        {
            IList<NetworkServerRow> servers = _viewModel.NetworkServers;
            if (servers == null || _serverListList.SelectedItem < 0 || _serverListList.SelectedItem >= servers.Count)
            {
                return null;
            }

            return servers[_serverListList.SelectedItem];
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            RefreshAll();
        }

        public override void ApplyTheme()
        {
            base.ApplyTheme();
            ApplyCardTreeTheme(_sectionBar);
            _taowarePane.ColorScheme = TuiTheme.Canvas;
            _leftRail.ColorScheme = TuiTheme.Sidebar;
            ApplyCardTreeTheme(_coreCard);
            _coreActionLabel.ColorScheme = TuiTheme.Muted;
            _installCoreButton.ColorScheme = TuiTheme.PrimaryButton;
            ApplyCardTreeTheme(_friendsCard);
            _friendsEmptyLabel.ColorScheme = TuiTheme.Muted;
            _friendsHintLabel.ColorScheme = TuiTheme.Muted;
            ApplyCardTreeTheme(_manifestsCard);
            _emptyManifestsLabel.ColorScheme = TuiTheme.Muted;
            _rightPane.ColorScheme = TuiTheme.Canvas;
            ApplyCardTreeTheme(_createRoomCard);
            _roomCodeLabel.ColorScheme = TuiTheme.SuccessLabel;
            _disclaimerLabel.ColorScheme = TuiTheme.Muted;
            _createInstanceLabel.ColorScheme = TuiTheme.Muted;
            _closeHostRoomButton.ColorScheme = TuiTheme.DangerButton;
            _createRoomButton.ColorScheme = TuiTheme.PrimaryButton;
            ApplyCardTreeTheme(_joinRoomCard);
            _directAddressLabel.ColorScheme = TuiTheme.SuccessLabel;
            _connectionLogView.ColorScheme = TuiTheme.Log;
            _closeGuestRoomButton.ColorScheme = TuiTheme.DangerButton;
            _joinRoomButton.ColorScheme = TuiTheme.PrimaryButton;
            ApplyCardTreeTheme(_playersCard);
            ApplyCardTreeTheme(_placeholderCard);
            _placeholderTitleLabel.ColorScheme = TuiTheme.AccentLabel;
            _placeholderTagLabel.ColorScheme = TuiTheme.Muted;
            _serverListPane.ColorScheme = TuiTheme.Canvas;
            ApplyCardTreeTheme(_serverListCard);
            _serverListNoticeLabel.ColorScheme = TuiTheme.Muted;
            _serverListAttributionLabel.ColorScheme = TuiTheme.Muted;
            _removeServerButton.ColorScheme = TuiTheme.DangerButton;
            _joinServerButton.ColorScheme = TuiTheme.PrimaryButton;
            ApplyCardTreeTheme(_addServerCard);
            RefreshAll();
            SetNeedsDraw();
        }

        public override void RefreshAll()
        {
            RunUpdating(() =>
            {
                _taowareButton.Text = _viewModel.TaowareSectionLabel;
                _taowareButton.ColorScheme = _viewModel.IsTaowareSection ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;
                _lanButton.Text = _viewModel.LanSectionLabel;
                _lanButton.ColorScheme = _viewModel.IsLanSection ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;
                _serverButton.Text = _viewModel.ServerSectionLabel;
                _serverButton.ColorScheme = _viewModel.IsServerSection ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;

                _taowarePane.Visible = _viewModel.IsTaowareSection;
                _placeholderCard.Visible = _viewModel.IsServerSection;
                _serverListPane.Visible = _viewModel.IsLanSection;

                if (_viewModel.IsLanSection)
                {
                    _serverListCard.Title = _viewModel.ServerListHeaderLabel;
                    _serverListNoticeLabel.Text = _viewModel.HasServerListNotice
                        ? _viewModel.ServerListNotice
                        : _viewModel.IsRefreshingServers ? _viewModel.ServerListLoadingLabel : string.Empty;
                    _serverListAttributionLabel.Text = _viewModel.ServerListAttributionLabel;
                    var serverRows = new List<string>();
                    if (_viewModel.NetworkServers != null)
                    {
                        for (int i = 0; i < _viewModel.NetworkServers.Count; i++)
                        {
                            NetworkServerRow row = _viewModel.NetworkServers[i];
                            string marker = row.IsOnline ? TuiComponents.ActiveDot : TuiComponents.InactiveDot;
                            serverRows.Add(marker + " " + row.Name
                                + TuiComponents.SeparatorDot + row.PlayersText
                                + TuiComponents.SeparatorDot + row.VersionText
                                + TuiComponents.SeparatorDot + row.OnlineModeText
                                + " [" + row.SourceText + "]"
                                + (row.HasGameplayText ? TuiComponents.SeparatorDot + row.GameplayText : string.Empty));
                        }
                    }

                    if (!_viewModel.HasNetworkServers && !_viewModel.IsRefreshingServers)
                    {
                        serverRows.Add(TuiComponents.InactiveDot + " " + _viewModel.ServerListEmptyLabel);
                    }

                    TuiComponents.SetListItems(_serverListList, serverRows, _serverListList.SelectedItem);
                    _refreshServersButton.Text = _viewModel.RefreshServersLabel;
                    _joinServerButton.Text = _viewModel.JoinServerLabel;
                    NetworkServerRow selected = SelectedServerRow();
                    _removeServerButton.Text = _viewModel.RemoveServerLabel;
                    _removeServerButton.Visible = selected != null && selected.IsCustom;
                    _addServerCard.Title = _viewModel.AddServerLabel;
                    _newServerNameInput.Caption = _viewModel.AddServerNamePlaceholder;
                    TuiComponents.SetFieldText(_newServerNameInput, _viewModel.NewServerName);
                    _newServerAddressInput.Caption = _viewModel.AddServerAddressPlaceholder;
                    TuiComponents.SetFieldText(_newServerAddressInput, _viewModel.NewServerAddress);
                    _addServerButton.Text = _viewModel.AddServerLabel;
                    return;
                }

                if (_viewModel.IsServerSection)
                {
                    _placeholderCard.Title = _viewModel.SectionTitle;
                    _placeholderTitleLabel.Text = TuiComponents.ActiveDot + " " + _viewModel.SectionTitle;
                    _placeholderDescLabel.Text = _viewModel.SectionDescription;
                    _placeholderTagLabel.Text = "[ " + _viewModel.PlaceholderTagLabel + " ]";
                    return;
                }

                _leftRail.Title = _viewModel.TaowareSectionLabel;
                _coreCard.Title = _viewModel.CoreTitleText;
                _coreTitleLabel.Text = (_viewModel.IsCoreInstalled ? TuiComponents.CheckGlyph : TuiComponents.InactiveDot)
                    + " " + _viewModel.CoreTitleText;
                _coreActionLabel.Text = _viewModel.CoreActionText;
                _installCoreButton.Text = _viewModel.CoreDownloadLabel;
                _installCoreButton.Visible = !_viewModel.IsCoreInstalled;

                _friendsCard.Title = _viewModel.FriendsLabel;
                var friendRows = new List<string>();
                if (_viewModel.FilteredFriends != null)
                {
                    for (int i = 0; i < _viewModel.FilteredFriends.Count; i++)
                    {
                        Friend friend = _viewModel.FilteredFriends[i];
                        string presence = friend.IsOnline ? _viewModel.FriendOnlineLabel : _viewModel.FriendOfflineLabel;
                        friendRows.Add(TuiComponents.ActiveDot + " " + friend.Gamertag + TuiComponents.SeparatorDot + presence);
                    }
                }

                _friendsList.Visible = _viewModel.HasFilteredFriends;
                _friendsEmptyLabel.Visible = !_viewModel.HasFriends;
                _friendsEmptyLabel.Text = _viewModel.EmptyFriendsText;
                TuiComponents.SetListItems(_friendsList, friendRows, _friendsList.SelectedItem);
                _inviteFriendButton.Text = _viewModel.InviteFriendLabel;
                _refreshFriendsButton.Text = _viewModel.RefreshFriendsLabel;
                _pullHandleButton.Text = _viewModel.PullInviteLabel;
                TuiComponents.SetFieldText(_handleInput, _viewModel.InviteHandleInput);
                _friendsHintLabel.Text = _viewModel.IsXboxInviteConfigMissing
                    ? _viewModel.XboxInviteConfigHintText
                    : _viewModel.InviteHandlePlaceholder;

                _manifestsCard.Title = _viewModel.ReceivedManifestsLabel;
                var manifestRows = new List<string>();
                if (_viewModel.ReceivedManifests != null)
                {
                    for (int i = 0; i < _viewModel.ReceivedManifests.Count; i++)
                    {
                        ScaffoldingManifestItem item = _viewModel.ReceivedManifests[i];
                        manifestRows.Add(item.PlayerName + TuiComponents.SeparatorDot + item.FileName);
                    }
                }

                _manifestsList.Visible = _viewModel.HasReceivedManifests;
                _emptyManifestsLabel.Visible = !_viewModel.HasReceivedManifests;
                _emptyManifestsLabel.Text = _viewModel.EmptyManifestsLabel;
                TuiComponents.SetListItems(_manifestsList, manifestRows, _manifestsList.SelectedItem);

                _createRoomCard.Visible = !_viewModel.IsP2pGuest;
                _createRoomCard.Title = _viewModel.CreateRoomLabel;
                string statusLine = _viewModel.HasError ? _viewModel.StatusText : _viewModel.P2pStatusText;
                _p2pStatusLabel.Text = TuiComponents.ActiveDot + " " + statusLine;
                _p2pStatusLabel.ColorScheme = _viewModel.HasError ? TuiTheme.DangerLabel : TuiTheme.AccentLabel;
                _roomCodeLabel.Visible = _viewModel.HasP2pRoomCode;
                _roomCodeLabel.Text = _viewModel.P2pRoomCode ?? string.Empty;
                _copyInviteButton.Visible = _viewModel.HasP2pRoomCode;
                _copyInviteButton.Text = _viewModel.CopyInviteLabel;
                _disclaimerLabel.Text = _viewModel.RoomDisclaimerLabel;
                _createInstanceLabel.Text = _viewModel.LaunchInstanceLabel + ": " + _viewModel.SelectedInstanceName;
                _createLaunchButton.Text = _viewModel.LaunchGameLabel;
                _closeHostRoomButton.Visible = _viewModel.IsP2pSessionActive;
                _closeHostRoomButton.Text = _viewModel.CloseRoomLabel;
                _createRoomButton.Text = _viewModel.CreateRoomLabel;

                bool showPlayers = !_viewModel.IsP2pWaiting && _viewModel.IsP2pHost;
                _joinRoomCard.Visible = !_viewModel.IsP2pHost;
                _joinRoomCard.Y = _createRoomCard.Visible ? Pos.Bottom(_createRoomCard) : 0;
                _joinRoomCard.Title = _viewModel.JoinRoomLabel;
                _joinInviteLabel.Text = _viewModel.JoinInviteLabel;
                _inviteInput.Caption = _viewModel.JoinInvitePlaceholder;
                TuiComponents.SetFieldText(_inviteInput, _viewModel.ActivationUri);
                _directAddressLabel.Visible = _viewModel.HasDirectConnectAddress;
                _directAddressLabel.Text = _viewModel.DirectConnectAddressLabel + ": " + _viewModel.DirectConnectAddress;

                _connectionLogView.Visible = _viewModel.IsConnectionLogExpanded;
                _connectionLogView.Text = _viewModel.HasConnectionLog ? _viewModel.ConnectionLogText : _viewModel.LogNotConnectedLabel;
                _toggleLogButton.Text = _viewModel.ConnectionLogLabel;
                _joinLaunchButton.Text = _viewModel.LaunchGameLabel;
                _closeGuestRoomButton.Visible = _viewModel.IsP2pGuest;
                _closeGuestRoomButton.Text = _viewModel.CloseRoomLabel;
                _joinRoomButton.Text = _viewModel.JoinRoomLabel;

                _playersCard.Visible = showPlayers;
                _playersCard.Title = _viewModel.PlayersLabel;
                var playerRows = new List<string>();
                if (_viewModel.RoomProfiles != null)
                {
                    for (int i = 0; i < _viewModel.RoomProfiles.Count; i++)
                    {
                        var profile = _viewModel.RoomProfiles[i];
                        playerRows.Add(TuiComponents.ActiveDot + " " + profile.Name + " (" + profile.Kind + ")");
                    }
                }

                TuiComponents.SetListItems(_playersList, playerRows, _playersList.SelectedItem);
            });
        }
    }
}
