using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Settings;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views
{
    internal sealed class VersionSettingsView : PageView
    {
        private readonly VersionSettingsViewModel _viewModel;
        private readonly FrameView _leftRail;
        private readonly ListView _sectionList;
        private readonly Label _saveHintLabel;

        private readonly View _rightPane;
        private readonly FrameView _headerCard;
        private readonly Label _versionNameLabel;
        private readonly Label _versionMetaLabel;
        private readonly Label _versionPathLabel;
        private readonly Button _backButton;

        private readonly FrameView _noVersionCard;
        private readonly Label _noVersionLabel;
        private readonly Button _goDownloadButton;

        private readonly FrameView _overviewCard;
        private readonly TextView _overviewInfoText;
        private readonly Button _openFolderButton;
        private readonly Button _exportScriptButton;
        private readonly Button _repairButton;
        private readonly Button _deleteVersionButton;
        private readonly Label _overviewStatusLabel;

        private readonly FrameView _loadersCard;
        private readonly LoaderSelectionPanel _loaderPanel;
        private readonly Label _loadersStatusLabel;
        private readonly Button _applyLoadersButton;

        private readonly FrameView _launchCard;
        private readonly Label _isoLabel;
        private readonly OptionPicker _isoCombo;
        private readonly Label _javaModeLabel;
        private readonly OptionPicker _javaModeCombo;
        private readonly Label _javaPathLabel;
        private readonly Button _browseJavaButton;
        private readonly Button _clearJavaButton;
        private readonly Label _memModeLabel;
        private readonly OptionPicker _memModeCombo;
        private readonly TextField _memMbInput;
        private readonly Label _winModeLabel;
        private readonly OptionPicker _winModeCombo;
        private readonly TextField _winWInput;
        private readonly TextField _winHInput;
        private readonly Label _winTitleLabel;
        private readonly TextField _winTitleInput;
        private readonly Label _jvmArgsLabel;
        private readonly TextField _jvmArgsInput;
        private readonly Label _gameArgsLabel;
        private readonly TextField _gameArgsInput;
        private readonly Label _launchErrorLabel;

        private readonly FrameView _modsCard;
        private readonly TextField _modsSearchInput;
        private readonly Button _modsRefreshButton;
        private readonly Button _modsOpenFolderButton;
        private readonly ListView _modsList;
        private readonly Button _modsToggleButton;
        private readonly Button _modsDeleteButton;
        private readonly Label _modsStatusLabel;

        private readonly FrameView _packsCard;
        private readonly TextField _packsSearchInput;
        private readonly OptionPicker _packsFilterCombo;
        private readonly Button _packsRefreshButton;
        private readonly Button _packsOpenRpButton;
        private readonly Button _packsOpenSpButton;
        private readonly ListView _packsList;
        private readonly Button _packsToggleButton;
        private readonly Button _packsDeleteButton;
        private readonly Label _packsStatusLabel;

        private readonly FrameView _worldsCard;
        private readonly TextField _worldsSearchInput;
        private readonly Button _worldsRefreshButton;
        private readonly Button _worldsOpenSavesButton;
        private readonly ListView _worldsList;
        private readonly Button _worldsOpenButton;
        private readonly Button _worldsBackupButton;
        private readonly Button _worldsDeleteButton;
        private readonly Label _worldsStatusLabel;

        private readonly FrameView _serversCard;
        private readonly Button _serversAddButton;
        private readonly Button _serversRefreshButton;
        private readonly Button _serversSaveButton;
        private readonly ListView _serversList;
        private readonly TextField _serverNameInput;
        private readonly TextField _serverAddrInput;
        private readonly Button _serverUpButton;
        private readonly Button _serverDownButton;
        private readonly Button _serverDeleteButton;
        private readonly Label _serversStatusLabel;

        private readonly FrameView _advancedCard;
        private readonly Label _gcLabel;
        private readonly OptionPicker _gcCombo;
        private readonly Label _qpModeLabel;
        private readonly OptionPicker _qpModeCombo;
        private readonly Label _qpTargetLabel;
        private readonly TextField _qpTargetInput;
        private readonly Label _renderersLabel;
        private readonly ListView _renderersList;
        private readonly Button _toggleRendererButton;
        private readonly Button _refreshRenderersButton;

        private static readonly string[] SectionKeys =
        {
            "overview",
            "loaders",
            "launch",
            "mods",
            "resourcepacks",
            "worlds",
            "servers",
            "advanced",
        };

        public VersionSettingsView(VersionSettingsViewModel viewModel)
        {
            _viewModel = viewModel;

            _leftRail = TuiComponents.CreateRail(string.Empty, 24);
            _sectionList = TuiComponents.CreateListView();
            _sectionList.X = 0;
            _sectionList.Y = 0;
            _sectionList.Width = Dim.Fill();
            _sectionList.Height = Dim.Fill(2);
            _sectionList.ColorScheme = TuiTheme.Sidebar;
            _sectionList.SelectedItemChanged += (sender, args) =>
            {
                if (!IsUpdating && args.Item >= 0 && args.Item < SectionKeys.Length)
                {
                    TuiComponents.ExecuteCommand(_viewModel.SelectSectionCommand, SectionKeys[args.Item]);
                }
            };
            _saveHintLabel = new Label
            {
                X = 0,
                Y = Pos.AnchorEnd(1),
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.MutedSidebar,
            };
            _leftRail.Add(_sectionList, _saveHintLabel);

            _rightPane = new View
            {
                X = Pos.Right(_leftRail) + 1,
                Y = 0,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

            _headerCard = TuiComponents.CreateCard(string.Empty);
            _headerCard.X = 0;
            _headerCard.Y = 0;
            _headerCard.Width = Dim.Fill();
            _headerCard.Height = 5;

            _versionNameLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(14), ColorScheme = TuiTheme.AccentLabel };
            _versionMetaLabel = new Label { X = 0, Y = 1, Width = Dim.Fill(14), ColorScheme = TuiTheme.Card };
            _versionPathLabel = new Label { X = 0, Y = 2, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _backButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.BackCommand));
            _backButton.X = Pos.AnchorEnd(12);
            _backButton.Y = 0;
            _headerCard.Add(_versionNameLabel, _versionMetaLabel, _versionPathLabel, _backButton);

            _noVersionCard = BuildBodyCard();
            _noVersionLabel = new Label { X = Pos.Center(), Y = 3, ColorScheme = TuiTheme.Muted };
            _goDownloadButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.GoDownloadCommand));
            _goDownloadButton.X = Pos.Center();
            _goDownloadButton.Y = 5;
            _noVersionCard.Add(_noVersionLabel, _goDownloadButton);

            _overviewCard = BuildBodyCard();
            _overviewInfoText = new TextView
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                Height = 7,
                ReadOnly = true,
                WordWrap = true,
                ColorScheme = TuiTheme.SubtleCard,
            };
            _openFolderButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenFolderCommand));
            _openFolderButton.X = 0;
            _openFolderButton.Y = 8;
            _exportScriptButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ExportScriptCommand));
            _exportScriptButton.X = Pos.Right(_openFolderButton) + 1;
            _exportScriptButton.Y = 8;
            _repairButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.RepairCommand));
            _repairButton.X = Pos.Right(_exportScriptButton) + 1;
            _repairButton.Y = 8;
            _deleteVersionButton = TuiComponents.CreateDangerButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.DeleteCommand));
            _deleteVersionButton.X = Pos.Right(_repairButton) + 1;
            _deleteVersionButton.Y = 8;
            _overviewStatusLabel = new Label { X = 0, Y = 10, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _overviewCard.Add(_overviewInfoText, _openFolderButton, _exportScriptButton, _repairButton, _deleteVersionButton, _overviewStatusLabel);

            _loadersCard = BuildBodyCard();
            _loaderPanel = new LoaderSelectionPanel(_viewModel.LoaderManager);
            _loaderPanel.X = 0;
            _loaderPanel.Y = 0;
            _loaderPanel.Width = Dim.Fill();
            _loaderPanel.Height = Dim.Fill(2);
            _loadersStatusLabel = new Label { X = 0, Y = Pos.AnchorEnd(1), Width = Dim.Fill(22), ColorScheme = TuiTheme.Muted };
            _applyLoadersButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ApplyLoaderChangesCommand));
            _applyLoadersButton.X = Pos.AnchorEnd(20);
            _applyLoadersButton.Y = Pos.AnchorEnd(1);
            _loadersCard.Add(_loaderPanel, _loadersStatusLabel, _applyLoadersButton);

            _launchCard = BuildBodyCard();
            _isoLabel = MakeRowLabel(0);
            _isoCombo = MakeCombo(20, 0, 26, idx =>
            {
                if (idx >= 0 && idx < _viewModel.IsolationOptions.Count)
                {
                    _viewModel.Isolation = _viewModel.IsolationOptions[idx].Value;
                }
            });
            _javaModeLabel = MakeRowLabel(2);
            _javaModeCombo = MakeCombo(20, 2, 20, idx =>
            {
                if (idx >= 0 && idx < _viewModel.JavaModeOptions.Count)
                {
                    _viewModel.JavaMode = _viewModel.JavaModeOptions[idx].Value;
                }
            });
            _browseJavaButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.BrowseJavaCommand));
            _browseJavaButton.X = 42;
            _browseJavaButton.Y = 2;
            _clearJavaButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ClearJavaCommand));
            _clearJavaButton.X = Pos.Right(_browseJavaButton) + 1;
            _clearJavaButton.Y = 2;
            _javaPathLabel = new Label { X = 20, Y = 3, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };

            _memModeLabel = MakeRowLabel(5);
            _memModeCombo = MakeCombo(20, 5, 20, idx =>
            {
                if (idx >= 0 && idx < _viewModel.MemoryModeOptions.Count)
                {
                    _viewModel.MemoryMode = _viewModel.MemoryModeOptions[idx].Value;
                }
            });
            _memMbInput = TuiComponents.CreateInput("MB");
            _memMbInput.X = 42;
            _memMbInput.Y = 5;
            _memMbInput.Width = 12;
            _memMbInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.MemoryMbText = _memMbInput.Text ?? string.Empty;
                }
            };

            _winModeLabel = MakeRowLabel(7);
            _winModeCombo = MakeCombo(20, 7, 20, idx =>
            {
                if (idx >= 0 && idx < _viewModel.WindowModeOptions.Count)
                {
                    _viewModel.WindowMode = _viewModel.WindowModeOptions[idx].Value;
                }
            });
            _winWInput = TuiComponents.CreateInput("W");
            _winWInput.X = 42;
            _winWInput.Y = 7;
            _winWInput.Width = 9;
            _winWInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.WindowWidthText = _winWInput.Text ?? string.Empty;
                }
            };
            _winHInput = TuiComponents.CreateInput("H");
            _winHInput.X = 53;
            _winHInput.Y = 7;
            _winHInput.Width = 9;
            _winHInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.WindowHeightText = _winHInput.Text ?? string.Empty;
                }
            };

            _winTitleLabel = MakeRowLabel(9);
            _winTitleInput = TuiComponents.CreateInput();
            _winTitleInput.X = 20;
            _winTitleInput.Y = 9;
            _winTitleInput.Width = Dim.Fill(2);
            _winTitleInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.WindowTitle = _winTitleInput.Text ?? string.Empty;
                }
            };

            _jvmArgsLabel = MakeRowLabel(11);
            _jvmArgsInput = TuiComponents.CreateInput();
            _jvmArgsInput.X = 20;
            _jvmArgsInput.Y = 11;
            _jvmArgsInput.Width = Dim.Fill(2);
            _jvmArgsInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.JvmArgs = _jvmArgsInput.Text ?? string.Empty;
                }
            };

            _gameArgsLabel = MakeRowLabel(13);
            _gameArgsInput = TuiComponents.CreateInput();
            _gameArgsInput.X = 20;
            _gameArgsInput.Y = 13;
            _gameArgsInput.Width = Dim.Fill(2);
            _gameArgsInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.GameArgs = _gameArgsInput.Text ?? string.Empty;
                }
            };
            _launchErrorLabel = new Label { X = 0, Y = 15, Width = Dim.Fill(), ColorScheme = TuiTheme.DangerLabel };
            _launchCard.Add(
                _isoLabel,
                _javaModeLabel,
                _browseJavaButton,
                _clearJavaButton,
                _javaPathLabel,
                _memModeLabel,
                _memMbInput,
                _winModeLabel,
                _winWInput,
                _winHInput,
                _winTitleLabel,
                _winTitleInput,
                _jvmArgsLabel,
                _jvmArgsInput,
                _gameArgsLabel,
                _gameArgsInput,
                _launchErrorLabel,
                _winModeCombo,
                _memModeCombo,
                _javaModeCombo,
                _isoCombo);

            _modsCard = BuildBodyCard();
            _modsSearchInput = TuiComponents.CreateInput();
            _modsSearchInput.X = 0;
            _modsSearchInput.Y = 0;
            _modsSearchInput.Width = Dim.Fill(30);
            _modsSearchInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.LocalContent.ModSearchText = _modsSearchInput.Text ?? string.Empty;
                }
            };
            _modsRefreshButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.LocalContent.RefreshCommand));
            _modsRefreshButton.X = Pos.AnchorEnd(28);
            _modsRefreshButton.Y = 0;
            _modsOpenFolderButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.LocalContent.OpenModsFolderCommand));
            _modsOpenFolderButton.X = Pos.AnchorEnd(15);
            _modsOpenFolderButton.Y = 0;

            _modsList = TuiComponents.CreateListView();
            _modsList.X = 0;
            _modsList.Y = 2;
            _modsList.Width = Dim.Fill();
            _modsList.Height = Dim.Fill(2);
            _modsList.OpenSelectedItem += (sender, args) => ToggleSelectedMod();

            _modsToggleButton = TuiComponents.CreatePrimaryButton(string.Empty, ToggleSelectedMod);
            _modsToggleButton.X = 0;
            _modsToggleButton.Y = Pos.AnchorEnd(1);
            _modsDeleteButton = TuiComponents.CreateDangerButton(string.Empty, () =>
            {
                int idx = _modsList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.LocalContent.Mods.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.LocalContent.DeleteModCommand, _viewModel.LocalContent.Mods[idx]);
                }
            });
            _modsDeleteButton.X = Pos.Right(_modsToggleButton) + 1;
            _modsDeleteButton.Y = Pos.AnchorEnd(1);
            _modsStatusLabel = new Label
            {
                X = Pos.Right(_modsDeleteButton) + 2,
                Y = Pos.AnchorEnd(1),
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };
            _modsCard.Add(_modsSearchInput, _modsRefreshButton, _modsOpenFolderButton, _modsList, _modsToggleButton, _modsDeleteButton, _modsStatusLabel);

            _packsCard = BuildBodyCard();
            _packsSearchInput = TuiComponents.CreateInput();
            _packsSearchInput.X = 0;
            _packsSearchInput.Y = 0;
            _packsSearchInput.Width = Dim.Fill(46);
            _packsSearchInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.LocalContent.PackSearchText = _packsSearchInput.Text ?? string.Empty;
                }
            };
            _packsFilterCombo = MakeCombo(0, 0, 16, idx =>
            {
                if (idx >= 0 && idx < _viewModel.LocalContent.PackFilterOptions.Count)
                {
                    _viewModel.LocalContent.PackFilter = _viewModel.LocalContent.PackFilterOptions[idx].Value;
                }
            });
            _packsFilterCombo.X = Pos.AnchorEnd(44);
            _packsRefreshButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.LocalContent.RefreshCommand));
            _packsRefreshButton.X = Pos.AnchorEnd(27);
            _packsRefreshButton.Y = 0;
            _packsOpenRpButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.LocalContent.OpenResourcePacksFolderCommand));
            _packsOpenRpButton.X = Pos.AnchorEnd(14);
            _packsOpenRpButton.Y = 0;
            _packsOpenSpButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.LocalContent.OpenShaderPacksFolderCommand));
            _packsOpenSpButton.X = Pos.AnchorEnd(14);
            _packsOpenSpButton.Y = Pos.AnchorEnd(1);

            _packsList = TuiComponents.CreateListView();
            _packsList.X = 0;
            _packsList.Y = 2;
            _packsList.Width = Dim.Fill();
            _packsList.Height = Dim.Fill(2);
            _packsList.OpenSelectedItem += (sender, args) => ToggleSelectedPack();

            _packsToggleButton = TuiComponents.CreatePrimaryButton(string.Empty, ToggleSelectedPack);
            _packsToggleButton.X = 0;
            _packsToggleButton.Y = Pos.AnchorEnd(1);
            _packsDeleteButton = TuiComponents.CreateDangerButton(string.Empty, () =>
            {
                int idx = _packsList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.LocalContent.Packs.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.LocalContent.DeletePackCommand, _viewModel.LocalContent.Packs[idx]);
                }
            });
            _packsDeleteButton.X = Pos.Right(_packsToggleButton) + 1;
            _packsDeleteButton.Y = Pos.AnchorEnd(1);
            _packsStatusLabel = new Label
            {
                X = Pos.Right(_packsDeleteButton) + 2,
                Y = Pos.AnchorEnd(1),
                Width = Dim.Fill(16),
                ColorScheme = TuiTheme.Muted,
            };
            _packsCard.Add(
                _packsSearchInput,
                _packsRefreshButton,
                _packsOpenRpButton,
                _packsList,
                _packsToggleButton,
                _packsDeleteButton,
                _packsStatusLabel,
                _packsOpenSpButton,
                _packsFilterCombo);

            _worldsCard = BuildBodyCard();
            _worldsSearchInput = TuiComponents.CreateInput();
            _worldsSearchInput.X = 0;
            _worldsSearchInput.Y = 0;
            _worldsSearchInput.Width = Dim.Fill(30);
            _worldsSearchInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.Worlds.SearchText = _worldsSearchInput.Text ?? string.Empty;
                }
            };
            _worldsRefreshButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Worlds.RefreshCommand));
            _worldsRefreshButton.X = Pos.AnchorEnd(28);
            _worldsRefreshButton.Y = 0;
            _worldsOpenSavesButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Worlds.OpenSavesFolderCommand));
            _worldsOpenSavesButton.X = Pos.AnchorEnd(15);
            _worldsOpenSavesButton.Y = 0;

            _worldsList = TuiComponents.CreateListView();
            _worldsList.X = 0;
            _worldsList.Y = 2;
            _worldsList.Width = Dim.Fill();
            _worldsList.Height = Dim.Fill(2);

            _worldsOpenButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
            {
                int idx = _worldsList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.Worlds.Worlds.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.Worlds.OpenWorldCommand, _viewModel.Worlds.Worlds[idx]);
                }
            });
            _worldsOpenButton.X = 0;
            _worldsOpenButton.Y = Pos.AnchorEnd(1);
            _worldsBackupButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
            {
                int idx = _worldsList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.Worlds.Worlds.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.Worlds.BackupWorldCommand, _viewModel.Worlds.Worlds[idx]);
                }
            });
            _worldsBackupButton.X = Pos.Right(_worldsOpenButton) + 1;
            _worldsBackupButton.Y = Pos.AnchorEnd(1);
            _worldsDeleteButton = TuiComponents.CreateDangerButton(string.Empty, () =>
            {
                int idx = _worldsList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.Worlds.Worlds.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.Worlds.DeleteWorldCommand, _viewModel.Worlds.Worlds[idx]);
                }
            });
            _worldsDeleteButton.X = Pos.Right(_worldsBackupButton) + 1;
            _worldsDeleteButton.Y = Pos.AnchorEnd(1);
            _worldsStatusLabel = new Label
            {
                X = Pos.Right(_worldsDeleteButton) + 2,
                Y = Pos.AnchorEnd(1),
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };
            _worldsCard.Add(_worldsSearchInput, _worldsRefreshButton, _worldsOpenSavesButton, _worldsList, _worldsOpenButton, _worldsBackupButton, _worldsDeleteButton, _worldsStatusLabel);

            _serversCard = BuildBodyCard();
            _serversAddButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Servers.AddCommand));
            _serversAddButton.X = 0;
            _serversAddButton.Y = 0;
            _serversRefreshButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Servers.RefreshCommand));
            _serversRefreshButton.X = Pos.Right(_serversAddButton) + 1;
            _serversRefreshButton.Y = 0;
            _serversSaveButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.Servers.SaveCommand));
            _serversSaveButton.X = Pos.Right(_serversRefreshButton) + 1;
            _serversSaveButton.Y = 0;

            _serversList = TuiComponents.CreateListView();
            _serversList.X = 0;
            _serversList.Y = 2;
            _serversList.Width = Dim.Fill();
            _serversList.Height = Dim.Fill(4);
            _serversList.SelectedItemChanged += (sender, args) => SyncSelectedServerEditor();

            _serverNameInput = TuiComponents.CreateInput();
            _serverNameInput.X = 0;
            _serverNameInput.Y = Pos.AnchorEnd(3);
            _serverNameInput.Width = Dim.Percent(45);
            _serverNameInput.TextChanged += (sender, args) =>
            {
                int idx = _serversList.SelectedItem;
                if (!IsUpdating && idx >= 0 && idx < _viewModel.Servers.Servers.Count)
                {
                    _viewModel.Servers.Servers[idx].Name = _serverNameInput.Text ?? string.Empty;
                }
            };

            _serverAddrInput = TuiComponents.CreateInput();
            _serverAddrInput.X = Pos.Right(_serverNameInput) + 1;
            _serverAddrInput.Y = Pos.AnchorEnd(3);
            _serverAddrInput.Width = Dim.Fill();
            _serverAddrInput.TextChanged += (sender, args) =>
            {
                int idx = _serversList.SelectedItem;
                if (!IsUpdating && idx >= 0 && idx < _viewModel.Servers.Servers.Count)
                {
                    _viewModel.Servers.Servers[idx].Address = _serverAddrInput.Text ?? string.Empty;
                }
            };

            _serverUpButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
            {
                int idx = _serversList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.Servers.Servers.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.Servers.MoveUpCommand, _viewModel.Servers.Servers[idx]);
                }
            });
            _serverUpButton.X = 0;
            _serverUpButton.Y = Pos.AnchorEnd(1);
            _serverDownButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
            {
                int idx = _serversList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.Servers.Servers.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.Servers.MoveDownCommand, _viewModel.Servers.Servers[idx]);
                }
            });
            _serverDownButton.X = Pos.Right(_serverUpButton) + 1;
            _serverDownButton.Y = Pos.AnchorEnd(1);
            _serverDeleteButton = TuiComponents.CreateDangerButton(string.Empty, () =>
            {
                int idx = _serversList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.Servers.Servers.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.Servers.DeleteCommand, _viewModel.Servers.Servers[idx]);
                }
            });
            _serverDeleteButton.X = Pos.Right(_serverDownButton) + 1;
            _serverDeleteButton.Y = Pos.AnchorEnd(1);
            _serversStatusLabel = new Label
            {
                X = Pos.Right(_serverDeleteButton) + 2,
                Y = Pos.AnchorEnd(1),
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };
            _serversCard.Add(
                _serversAddButton,
                _serversRefreshButton,
                _serversSaveButton,
                _serversList,
                _serverNameInput,
                _serverAddrInput,
                _serverUpButton,
                _serverDownButton,
                _serverDeleteButton,
                _serversStatusLabel);

            _advancedCard = BuildBodyCard();
            _gcLabel = MakeRowLabel(0);
            _gcCombo = MakeCombo(20, 0, 26, idx =>
            {
                if (idx >= 0 && idx < _viewModel.GcOptions.Count)
                {
                    _viewModel.GcMode = _viewModel.GcOptions[idx].Value;
                }
            });
            _qpModeLabel = MakeRowLabel(2);
            _qpModeCombo = MakeCombo(20, 2, 26, idx =>
            {
                if (idx >= 0 && idx < _viewModel.QuickPlayModeOptions.Count)
                {
                    _viewModel.QuickPlayMode = _viewModel.QuickPlayModeOptions[idx].Value;
                }
            });
            _qpTargetLabel = MakeRowLabel(4);
            _qpTargetInput = TuiComponents.CreateInput();
            _qpTargetInput.X = 20;
            _qpTargetInput.Y = 4;
            _qpTargetInput.Width = Dim.Fill(2);
            _qpTargetInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.QuickPlayTarget = _qpTargetInput.Text ?? string.Empty;
                }
            };
            _renderersLabel = new Label { X = 0, Y = 6, Width = Dim.Fill(14), ColorScheme = TuiTheme.AccentLabel };
            _refreshRenderersButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.LocalContent.RefreshCommand));
            _refreshRenderersButton.X = Pos.AnchorEnd(12);
            _refreshRenderersButton.Y = 6;
            _renderersList = TuiComponents.CreateListView();
            _renderersList.X = 0;
            _renderersList.Y = 7;
            _renderersList.Width = Dim.Fill();
            _renderersList.Height = Dim.Fill(2);
            _toggleRendererButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
            {
                int idx = _renderersList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.LocalContent.Renderers.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.LocalContent.ToggleRendererCommand, _viewModel.LocalContent.Renderers[idx]);
                }
            });
            _toggleRendererButton.X = 0;
            _toggleRendererButton.Y = Pos.AnchorEnd(1);
            _advancedCard.Add(
                _gcLabel,
                _qpModeLabel,
                _qpTargetLabel,
                _qpTargetInput,
                _renderersLabel,
                _refreshRenderersButton,
                _renderersList,
                _toggleRendererButton,
                _qpModeCombo,
                _gcCombo);

            _rightPane.Add(
                _headerCard,
                _noVersionCard,
                _overviewCard,
                _loadersCard,
                _launchCard,
                _modsCard,
                _packsCard,
                _worldsCard,
                _serversCard,
                _advancedCard);

            Add(_leftRail, _rightPane);

            Subscribe(_viewModel, OnViewModelChanged);
            Subscribe(_viewModel.LocalContent, OnViewModelChanged);
            Subscribe(_viewModel.Worlds, OnViewModelChanged);
            Subscribe(_viewModel.Servers, OnViewModelChanged);
            _viewModel.LocalContent.Mods.CollectionChanged += OnCollectionChanged;
            _viewModel.LocalContent.Packs.CollectionChanged += OnCollectionChanged;
            _viewModel.LocalContent.Renderers.CollectionChanged += OnCollectionChanged;
            _viewModel.Worlds.Worlds.CollectionChanged += OnCollectionChanged;
            _viewModel.Servers.Servers.CollectionChanged += OnCollectionChanged;

            RefreshAll();
        }

        private static FrameView BuildBodyCard()
        {
            FrameView card = TuiComponents.CreateCard(string.Empty);
            card.X = 0;
            card.Y = 5;
            card.Width = Dim.Fill();
            card.Height = Dim.Fill();
            return card;
        }

        private static Label MakeRowLabel(int y)
        {
            return new Label
            {
                X = 0,
                Y = y,
                Width = 19,
                ColorScheme = TuiTheme.Card,
            };
        }

        private OptionPicker MakeCombo(int x, int y, int width, Action<int> onChanged)
        {
            var picker = new OptionPicker
            {
                X = x,
                Y = y,
                Width = width,
            };
            picker.SelectionChanged += idx =>
            {
                if (!IsUpdating)
                {
                    onChanged(idx);
                }
            };
            return picker;
        }

        private void ToggleSelectedMod()
        {
            int idx = _modsList.SelectedItem;
            if (idx >= 0 && idx < _viewModel.LocalContent.Mods.Count)
            {
                TuiComponents.ExecuteCommand(_viewModel.LocalContent.ToggleModCommand, _viewModel.LocalContent.Mods[idx]);
            }
        }

        private void ToggleSelectedPack()
        {
            int idx = _packsList.SelectedItem;
            if (idx >= 0 && idx < _viewModel.LocalContent.Packs.Count)
            {
                TuiComponents.ExecuteCommand(_viewModel.LocalContent.TogglePackCommand, _viewModel.LocalContent.Packs[idx]);
            }
        }

        private void SyncSelectedServerEditor()
        {
            RunUpdating(() =>
            {
                int idx = _serversList.SelectedItem;
                if (idx >= 0 && idx < _viewModel.Servers.Servers.Count)
                {
                    ServerItemViewModel item = _viewModel.Servers.Servers[idx];
                    TuiComponents.SetFieldText(_serverNameInput, item.Name);
                    TuiComponents.SetFieldText(_serverAddrInput, item.Address);
                    _serverUpButton.Enabled = item.CanMoveUp;
                    _serverDownButton.Enabled = item.CanMoveDown;
                    _serverDeleteButton.Enabled = true;
                }
                else
                {
                    TuiComponents.SetFieldText(_serverNameInput, string.Empty);
                    TuiComponents.SetFieldText(_serverAddrInput, string.Empty);
                    _serverUpButton.Enabled = false;
                    _serverDownButton.Enabled = false;
                    _serverDeleteButton.Enabled = false;
                }
            });
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            RefreshAll();
        }

        private void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
        {
            RefreshAll();
        }

        public override void ApplyTheme()
        {
            base.ApplyTheme();
            _leftRail.ColorScheme = TuiTheme.Sidebar;
            _sectionList.ColorScheme = TuiTheme.Sidebar;
            _saveHintLabel.ColorScheme = TuiTheme.MutedSidebar;
            _rightPane.ColorScheme = TuiTheme.Canvas;
            ApplyCardTreeTheme(_headerCard);
            _versionNameLabel.ColorScheme = TuiTheme.AccentLabel;
            _versionPathLabel.ColorScheme = TuiTheme.Muted;
            ApplyCardTreeTheme(_noVersionCard);
            _noVersionLabel.ColorScheme = TuiTheme.Muted;
            _goDownloadButton.ColorScheme = TuiTheme.PrimaryButton;
            ApplyCardTreeTheme(_overviewCard);
            _overviewInfoText.ColorScheme = TuiTheme.SubtleCard;
            _repairButton.ColorScheme = TuiTheme.PrimaryButton;
            _deleteVersionButton.ColorScheme = TuiTheme.DangerButton;
            _overviewStatusLabel.ColorScheme = TuiTheme.Muted;
            ApplyCardTreeTheme(_loadersCard);
            _loaderPanel.ApplyTheme();
            _loadersStatusLabel.ColorScheme = TuiTheme.Muted;
            _applyLoadersButton.ColorScheme = TuiTheme.PrimaryButton;
            ApplyCardTreeTheme(_launchCard);
            _javaPathLabel.ColorScheme = TuiTheme.Muted;
            _launchErrorLabel.ColorScheme = TuiTheme.DangerLabel;
            ApplyCardTreeTheme(_modsCard);
            _modsToggleButton.ColorScheme = TuiTheme.PrimaryButton;
            _modsDeleteButton.ColorScheme = TuiTheme.DangerButton;
            _modsStatusLabel.ColorScheme = TuiTheme.Muted;
            ApplyCardTreeTheme(_packsCard);
            _packsToggleButton.ColorScheme = TuiTheme.PrimaryButton;
            _packsDeleteButton.ColorScheme = TuiTheme.DangerButton;
            _packsStatusLabel.ColorScheme = TuiTheme.Muted;
            ApplyCardTreeTheme(_worldsCard);
            _worldsBackupButton.ColorScheme = TuiTheme.PrimaryButton;
            _worldsDeleteButton.ColorScheme = TuiTheme.DangerButton;
            _worldsStatusLabel.ColorScheme = TuiTheme.Muted;
            ApplyCardTreeTheme(_serversCard);
            _serversAddButton.ColorScheme = TuiTheme.PrimaryButton;
            _serversSaveButton.ColorScheme = TuiTheme.PrimaryButton;
            _serverDeleteButton.ColorScheme = TuiTheme.DangerButton;
            _serversStatusLabel.ColorScheme = TuiTheme.Muted;
            ApplyCardTreeTheme(_advancedCard);
            _renderersLabel.ColorScheme = TuiTheme.AccentLabel;
            _toggleRendererButton.ColorScheme = TuiTheme.PrimaryButton;
            SetNeedsDraw();
        }

        public override void RefreshAll()
        {
            RunUpdating(() =>
            {
                _leftRail.Title = _viewModel.Title;
                _saveHintLabel.Text = _viewModel.SaveHint;

                var sectionLabels = new List<string>();
                int selectedIdx = 0;
                for (int i = 0; i < _viewModel.SectionOptions.Count && i < SectionKeys.Length; i++)
                {
                    bool active = _viewModel.SectionOptions[i].IsSelected;
                    if (active)
                    {
                        selectedIdx = i;
                    }

                    sectionLabels.Add(TuiComponents.FormatNavLabel(_viewModel.SectionOptions[i].Label, active));
                }

                TuiComponents.SetListItems(_sectionList, sectionLabels, selectedIdx);

                _headerCard.Title = _viewModel.Subtitle;
                _versionNameLabel.Text = TuiComponents.ActiveDot + " " + _viewModel.VersionName;
                _versionMetaLabel.Text = _viewModel.VersionLoaderLabel + TuiComponents.SeparatorDot + _viewModel.VersionStateText;
                _versionPathLabel.Text = _viewModel.VersionPath;
                _backButton.Text = "← " + _viewModel.BackLabel;

                bool hasVer = _viewModel.HasVersion;
                _noVersionCard.Visible = !hasVer;
                _overviewCard.Visible = hasVer && _viewModel.IsOverviewSection;
                _loadersCard.Visible = hasVer && _viewModel.IsLoadersSection;
                _launchCard.Visible = hasVer && _viewModel.IsLaunchSection;
                _modsCard.Visible = hasVer && _viewModel.IsModsSection;
                _packsCard.Visible = hasVer && _viewModel.IsResourcePacksSection;
                _worldsCard.Visible = hasVer && _viewModel.IsWorldsSection;
                _serversCard.Visible = hasVer && _viewModel.IsServersSection;
                _advancedCard.Visible = hasVer && _viewModel.IsAdvancedSection;

                if (!hasVer)
                {
                    _noVersionLabel.Text = _viewModel.NoVersionText;
                    _goDownloadButton.Text = _viewModel.GoDownloadLabel;
                    return;
                }

                if (_overviewCard.Visible) RefreshOverview();
                if (_loadersCard.Visible) RefreshLoaders();
                if (_launchCard.Visible) RefreshLaunch();
                if (_modsCard.Visible) RefreshMods();
                if (_packsCard.Visible) RefreshPacks();
                if (_worldsCard.Visible) RefreshWorlds();
                if (_serversCard.Visible) RefreshServers();
                if (_advancedCard.Visible) RefreshAdvanced();
            });
        }

        private void RefreshOverview()
        {
            _overviewCard.Title = _viewModel.VersionInfoTitle;
            var sb = new StringBuilder();
            sb.AppendLine(_viewModel.VersionNameLabel + ": " + _viewModel.VersionName);
            sb.AppendLine(_viewModel.LoaderLabel + ": " + _viewModel.VersionLoaderLabel);
            sb.AppendLine(_viewModel.StatusLabel + ": " + _viewModel.VersionStateText);
            sb.Append(_viewModel.InstallFolderLabel + ": " + _viewModel.VersionPath);
            _overviewInfoText.Text = sb.ToString();
            _openFolderButton.Text = _viewModel.OpenFolderLabel;
            _exportScriptButton.Text = _viewModel.ExportScriptLabel;
            _repairButton.Text = _viewModel.CheckAndRepairLabel;
            _deleteVersionButton.Text = _viewModel.DeleteLabel;
            _overviewStatusLabel.Text = _viewModel.HasOperationText ? _viewModel.OperationText : _viewModel.DeleteHint;
        }

        private void RefreshLoaders()
        {
            _loadersCard.Title = _viewModel.LoaderLabel;
            _loaderPanel.Refresh();
            _loadersStatusLabel.Text = _viewModel.OperationText ?? string.Empty;
            _applyLoadersButton.Text = _viewModel.ApplyLoaderChangesLabel;
            _applyLoadersButton.Enabled = _viewModel.ApplyLoaderChangesCommand.CanExecute(null);
        }

        private void RefreshLaunch()
        {
            _launchCard.Title = _viewModel.LaunchLead;
            _launchCard.Enabled = _viewModel.CanEditLaunchSettings;
            _isoLabel.Text = _viewModel.IsolationLabel;
            SetOptions(_isoCombo, _viewModel.IsolationOptions, _viewModel.Isolation);
            _javaModeLabel.Text = _viewModel.JavaRuntimeLabel;
            SetOptions(_javaModeCombo, _viewModel.JavaModeOptions, _viewModel.JavaMode);
            _browseJavaButton.Text = _viewModel.JavaBrowseLabel;
            _clearJavaButton.Text = _viewModel.FollowGlobalLabel;
            _javaPathLabel.Text = string.IsNullOrEmpty(_viewModel.JavaPath) ? _viewModel.GlobalJavaText : _viewModel.JavaPath;

            _memModeLabel.Text = _viewModel.MemoryLabel;
            SetOptions(_memModeCombo, _viewModel.MemoryModeOptions, _viewModel.MemoryMode);
            _memMbInput.Enabled = _viewModel.IsMemoryManual;
            TuiComponents.SetFieldText(_memMbInput, _viewModel.MemoryMbText);

            _winModeLabel.Text = _viewModel.WindowModeLabel;
            SetOptions(_winModeCombo, _viewModel.WindowModeOptions, _viewModel.WindowMode);
            _winWInput.Enabled = _viewModel.IsWindowSizeEditable;
            _winHInput.Enabled = _viewModel.IsWindowSizeEditable;
            TuiComponents.SetFieldText(_winWInput, _viewModel.WindowWidthText);
            TuiComponents.SetFieldText(_winHInput, _viewModel.WindowHeightText);

            _winTitleLabel.Text = _viewModel.WindowTitleLabel;
            TuiComponents.SetFieldText(_winTitleInput, _viewModel.WindowTitle);
            _jvmArgsLabel.Text = _viewModel.JvmArgsLabel;
            TuiComponents.SetFieldText(_jvmArgsInput, _viewModel.JvmArgs);
            _gameArgsLabel.Text = _viewModel.GameArgsLabel;
            TuiComponents.SetFieldText(_gameArgsInput, _viewModel.GameArgs);

            string err = _viewModel.HasMemoryError ? _viewModel.MemoryError : (_viewModel.HasWindowSizeError ? _viewModel.WindowSizeError : string.Empty);
            _launchErrorLabel.Visible = !string.IsNullOrEmpty(err);
            _launchErrorLabel.Text = err;
        }

        private void RefreshMods()
        {
            VersionContentViewModel lc = _viewModel.LocalContent;
            _modsCard.Title = lc.ModsLead;
            _modsSearchInput.Caption = lc.SearchModsPlaceholder;
            TuiComponents.SetFieldText(_modsSearchInput, lc.ModSearchText);
            _modsRefreshButton.Text = lc.RefreshLabel;
            _modsOpenFolderButton.Text = lc.OpenModsFolderLabel;
            _modsToggleButton.Text = MoonLauncher.Core.Localization.L.ContentUi.Enable + "/" + MoonLauncher.Core.Localization.L.ContentUi.Disable;
            _modsDeleteButton.Text = lc.DeleteLabel;

            var rows = new List<string>();
            for (int i = 0; i < lc.Mods.Count; i++)
            {
                LocalContentItemViewModel item = lc.Mods[i];
                string mark = item.Enabled ? TuiComponents.CheckGlyph : TuiComponents.CrossGlyph;
                rows.Add("[" + mark + "] " + item.FileName + TuiComponents.SeparatorDot + item.SizeText + TuiComponents.SeparatorDot + item.StatusText);
            }

            TuiComponents.SetListItems(_modsList, rows, _modsList.SelectedItem);
            _modsToggleButton.Enabled = rows.Count > 0;
            _modsDeleteButton.Enabled = rows.Count > 0;
            _modsStatusLabel.Text = lc.HasModsError ? lc.ModsError : (lc.IsModsEmpty ? lc.ModsEmptyText : string.Empty);
        }

        private void RefreshPacks()
        {
            VersionContentViewModel lc = _viewModel.LocalContent;
            _packsCard.Title = lc.PacksLead;
            _packsSearchInput.Caption = lc.SearchPacksPlaceholder;
            TuiComponents.SetFieldText(_packsSearchInput, lc.PackSearchText);
            SetOptions(_packsFilterCombo, lc.PackFilterOptions, lc.PackFilter);
            _packsRefreshButton.Text = lc.RefreshLabel;
            _packsOpenRpButton.Text = lc.OpenResourcePacksFolderLabel;
            _packsOpenSpButton.Text = lc.OpenShaderPacksFolderLabel;
            _packsToggleButton.Text = MoonLauncher.Core.Localization.L.ContentUi.Enable + "/" + MoonLauncher.Core.Localization.L.ContentUi.Disable;
            _packsDeleteButton.Text = lc.DeleteLabel;

            var rows = new List<string>();
            for (int i = 0; i < lc.Packs.Count; i++)
            {
                LocalContentItemViewModel item = lc.Packs[i];
                string mark = item.Enabled ? TuiComponents.CheckGlyph : TuiComponents.CrossGlyph;
                rows.Add("[" + mark + "] [" + item.KindLabel + "] " + item.FileName + TuiComponents.SeparatorDot + item.SizeText);
            }

            TuiComponents.SetListItems(_packsList, rows, _packsList.SelectedItem);
            _packsToggleButton.Enabled = rows.Count > 0;
            _packsDeleteButton.Enabled = rows.Count > 0;
            _packsStatusLabel.Text = lc.HasPacksError ? lc.PacksError : (lc.IsPacksEmpty ? lc.PacksEmptyText : string.Empty);
        }

        private void RefreshWorlds()
        {
            VersionWorldsViewModel worlds = _viewModel.Worlds;
            _worldsCard.Title = worlds.Lead;
            _worldsSearchInput.Caption = worlds.SearchPlaceholder;
            TuiComponents.SetFieldText(_worldsSearchInput, worlds.SearchText);
            _worldsRefreshButton.Text = worlds.RefreshLabel;
            _worldsOpenSavesButton.Text = worlds.OpenSavesFolderLabel;
            _worldsOpenButton.Text = worlds.OpenWorldFolderLabel;
            _worldsBackupButton.Text = worlds.BackupLabel;
            _worldsDeleteButton.Text = worlds.DeleteLabel;

            var rows = new List<string>();
            for (int i = 0; i < worlds.Worlds.Count; i++)
            {
                WorldItemViewModel w = worlds.Worlds[i];
                rows.Add(TuiComponents.ActiveDot + " " + w.DisplayName + " [" + w.VersionText + "]" + TuiComponents.SeparatorDot + w.StatusText);
            }

            TuiComponents.SetListItems(_worldsList, rows, _worldsList.SelectedItem);
            _worldsOpenButton.Enabled = rows.Count > 0;
            _worldsBackupButton.Enabled = rows.Count > 0;
            _worldsDeleteButton.Enabled = rows.Count > 0;
            _worldsStatusLabel.Text = worlds.HasError ? worlds.Error : (worlds.IsEmpty ? worlds.EmptyText : string.Empty);
        }

        private void RefreshServers()
        {
            VersionServersViewModel servers = _viewModel.Servers;
            _serversCard.Title = servers.Lead;
            _serversAddButton.Text = "+ " + servers.AddLabel;
            _serversRefreshButton.Text = servers.RefreshLabel;
            _serversSaveButton.Text = servers.SaveLabel;
            _serverNameInput.Caption = servers.NamePlaceholder;
            _serverAddrInput.Caption = servers.AddressPlaceholder;
            _serverUpButton.Text = servers.MoveUpLabel;
            _serverDownButton.Text = servers.MoveDownLabel;
            _serverDeleteButton.Text = servers.DeleteLabel;

            var rows = new List<string>();
            for (int i = 0; i < servers.Servers.Count; i++)
            {
                ServerItemViewModel s = servers.Servers[i];
                rows.Add(TuiComponents.BulletArrow + " " + s.Name + TuiComponents.SeparatorDot + s.Address);
            }

            TuiComponents.SetListItems(_serversList, rows, _serversList.SelectedItem);
            _serversStatusLabel.Text = servers.HasError ? servers.Error : (servers.IsEmpty ? servers.EmptyText : string.Empty);
            SyncSelectedServerEditor();
        }

        private void RefreshAdvanced()
        {
            _advancedCard.Title = _viewModel.GcTitle + TuiComponents.SeparatorDot + _viewModel.QuickPlayTitle;
            _gcLabel.Text = _viewModel.GcTitle;
            SetOptions(_gcCombo, _viewModel.GcOptions, _viewModel.GcMode);

            _qpModeLabel.Text = _viewModel.QuickPlayTitle;
            SetOptions(_qpModeCombo, _viewModel.QuickPlayModeOptions, _viewModel.QuickPlayMode);

            bool showTarget = _viewModel.IsQuickPlaySingleplayer || _viewModel.IsQuickPlayMultiplayer;
            _qpTargetLabel.Visible = showTarget;
            _qpTargetInput.Visible = showTarget;
            _qpTargetLabel.Text = _viewModel.IsQuickPlaySingleplayer ? _viewModel.QuickPlayWorldLabel : _viewModel.QuickPlayAddressLabel;
            _qpTargetInput.Caption = _viewModel.IsQuickPlaySingleplayer ? _viewModel.QuickPlayWorldPlaceholder : _viewModel.QuickPlayAddressPlaceholder;
            TuiComponents.SetFieldText(_qpTargetInput, _viewModel.QuickPlayTarget);

            VersionContentViewModel lc = _viewModel.LocalContent;
            _renderersLabel.Text = lc.RenderersTitle;
            _refreshRenderersButton.Text = lc.RefreshLabel;

            var rows = new List<string>();
            for (int i = 0; i < lc.Renderers.Count; i++)
            {
                RendererItemViewModel r = lc.Renderers[i];
                rows.Add(r.Name + " [" + r.StatusText + "]" + (string.IsNullOrEmpty(r.FileName) ? string.Empty : TuiComponents.SeparatorDot + r.FileName));
            }

            TuiComponents.SetListItems(_renderersList, rows, _renderersList.SelectedItem);
            int sel = _renderersList.SelectedItem;
            if (sel >= 0 && sel < lc.Renderers.Count)
            {
                _toggleRendererButton.Text = lc.Renderers[sel].ActionLabel;
                _toggleRendererButton.Enabled = lc.Renderers[sel].CanToggle;
            }
            else
            {
                _toggleRendererButton.Text = MoonLauncher.Core.Localization.L.ContentUi.Enable;
                _toggleRendererButton.Enabled = false;
            }
        }

        private static void SetOptions(OptionPicker combo, IList<SettingOption> options, string currentValue)
        {
            var labels = new List<string>();
            int selectedIdx = 0;
            if (options != null)
            {
                for (int i = 0; i < options.Count; i++)
                {
                    labels.Add(options[i].Label);
                    if (string.Equals(options[i].Value, currentValue, StringComparison.Ordinal))
                    {
                        selectedIdx = i;
                    }
                }
            }

            combo.SetItems(labels, selectedIdx);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _viewModel.LocalContent.Mods.CollectionChanged -= OnCollectionChanged;
                _viewModel.LocalContent.Packs.CollectionChanged -= OnCollectionChanged;
                _viewModel.LocalContent.Renderers.CollectionChanged -= OnCollectionChanged;
                _viewModel.Worlds.Worlds.CollectionChanged -= OnCollectionChanged;
                _viewModel.Servers.Servers.CollectionChanged -= OnCollectionChanged;
            }

            base.Dispose(disposing);
        }
    }
}
