using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using MoonLauncher.Core.Localization;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Settings;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views
{
    internal sealed class SettingsView : PageView
    {
        private readonly SettingsViewModel _viewModel;
        private readonly Action _openAccountManager;

        private readonly FrameView _leftRail;
        private readonly Button _commonModeButton;
        private readonly Button _advancedModeButton;
        private readonly ListView _sectionList;
        private readonly Label _saveHintLabel;

        private readonly View _rightPane;
        private readonly Label _headTitleLabel;
        private readonly Label _headSubtitleLabel;

        private readonly FrameView _launchCard;
        private readonly Label _isolationLabel;
        private readonly OptionPicker _isolationCombo;
        private readonly Label _afterLaunchLabel;
        private readonly OptionPicker _afterLaunchCombo;
        private readonly CheckBox _autoMemoryCheck;
        private readonly Label _memoryLabel;
        private readonly TextField _memoryInput;
        private readonly Label _windowSizeLabel;
        private readonly TextField _windowWidthInput;
        private readonly TextField _windowHeightInput;
        private readonly CheckBox _fullscreenCheck;
        private readonly Label _windowTitleLabel;
        private readonly TextField _windowTitleInput;

        private readonly FrameView _downloadCard;
        private readonly Label _gameSourceLabel;
        private readonly OptionPicker _gameSourceCombo;
        private readonly Label _modSourceLabel;
        private readonly OptionPicker _modSourceCombo;
        private readonly Label _threadsLabel;
        private readonly TextField _threadsInput;
        private readonly Label _speedLimitLabel;
        private readonly TextField _speedLimitInput;
        private readonly Label _proxyModeLabel;
        private readonly OptionPicker _proxyModeCombo;
        private readonly TextField _proxyAddressInput;

        private readonly FrameView _accountCard;
        private readonly Label _accountNameLabel;
        private readonly Label _accountTypeLabel;
        private readonly Label _accountLeadLabel;
        private readonly Button _manageAccountsButton;

        private readonly FrameView _appearanceCard;
        private readonly Label _themeLabel;
        private readonly Button _lightThemeButton;
        private readonly Button _darkThemeButton;
        private readonly Label _accentLabel;
        private readonly OptionPicker _accentCombo;
        private readonly Label _customAccentLabel;
        private readonly TextField _customAccentInput;
        private readonly Label _languageLabel;
        private readonly OptionPicker _languageCombo;
        private readonly Label _motionLabel;
        private readonly Button _motionFullButton;
        private readonly Button _motionReducedButton;
        private readonly Button _resetAppearanceButton;

        private readonly FrameView _updateCard;
        private readonly Label _updateStatusLabel;
        private readonly Button _checkUpdateButton;
        private readonly Button _cancelUpdateButton;
        private readonly Button _applyUpdateButton;
        private readonly CheckBox _autoCheckUpdatesCheck;

        private readonly FrameView _javaCard;
        private readonly Button _restoreAutoJavaButton;
        private readonly Button _scanJavaButton;
        private readonly Button _addJavaButton;
        private readonly Button _downloadJavaButton;
        private readonly Label _javaStatusLabel;
        private readonly Label _globalJavaLabel;
        private readonly OptionPicker _globalJavaCombo;
        private readonly ListView _javaList;

        private readonly FrameView _argsCard;
        private readonly Button _resetArgsButton;
        private readonly Label _jvmArgsLabel;
        private readonly TextView _jvmArgsText;
        private readonly Label _gameArgsLabel;
        private readonly TextView _gameArgsText;
        private readonly Label _argsWarningLabel;

        private readonly FrameView _mirrorsCard;
        private readonly Button _addMirrorButton;
        private readonly CheckBox _bmclapiCheck;
        private readonly CheckBox _mcimCheck;
        private readonly ListView _customMirrorsList;
        private readonly Button _toggleMirrorButton;
        private readonly Button _deleteMirrorButton;

        private readonly FrameView _widgetsCard;
        private readonly Button _widgetsInstallButton;
        private readonly ListView _widgetsList;
        private readonly Label _widgetsEmptyLabel;
        private readonly Button _widgetsToggleButton;
        private readonly Button _widgetsRunButton;
        private readonly Button _widgetsUninstallButton;
        private MoonLauncher.ViewModels.Ui.Widgets.WidgetsViewModel _subscribedWidgets;

        private readonly List<string> _sectionKeys = new List<string>();
        private readonly List<SettingsViewModel.MirrorRow> _displayedMirrors = new List<SettingsViewModel.MirrorRow>();

        public SettingsView(SettingsViewModel viewModel, Action openAccountManager)
        {
            _viewModel = viewModel;
            _openAccountManager = openAccountManager;

            _leftRail = TuiComponents.CreateRail(string.Empty, 26);

            _commonModeButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ShowCommonModeCommand));
            _commonModeButton.X = 0;
            _commonModeButton.Y = 0;
            _commonModeButton.Width = 10;

            _advancedModeButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ShowAdvancedModeCommand));
            _advancedModeButton.X = 11;
            _advancedModeButton.Y = 0;
            _advancedModeButton.Width = Dim.Fill();

            LineView railSep = TuiComponents.CreateHorizontalDivider();
            railSep.X = 0;
            railSep.Y = 2;

            _sectionList = TuiComponents.CreateListView();
            _sectionList.X = 0;
            _sectionList.Y = 3;
            _sectionList.Width = Dim.Fill();
            _sectionList.Height = Dim.Fill(2);
            _sectionList.ColorScheme = TuiTheme.Sidebar;
            _sectionList.SelectedItemChanged += (sender, args) =>
            {
                if (!IsUpdating && args.Item >= 0 && args.Item < _sectionKeys.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.SelectSectionCommand, _sectionKeys[args.Item]);
                }
            };

            _saveHintLabel = new Label
            {
                X = 0,
                Y = Pos.AnchorEnd(1),
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.MutedSidebar,
            };

            _leftRail.Add(_commonModeButton, _advancedModeButton, railSep, _sectionList, _saveHintLabel);

            _rightPane = new View
            {
                X = Pos.Right(_leftRail) + 1,
                Y = 0,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

            _headTitleLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.AccentCanvas,
            };
            _headSubtitleLabel = new Label
            {
                X = 0,
                Y = 1,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.MutedCanvas,
            };

            _launchCard = BuildSectionCard();
            _isolationLabel = MakeFieldLabel(0);
            _isolationCombo = MakeCombo(22, 0, 28, idx =>
            {
                if (idx >= 0 && idx < _viewModel.IsolationOptions.Count)
                {
                    _viewModel.Isolation = _viewModel.IsolationOptions[idx].Value;
                }
            });
            _afterLaunchLabel = MakeFieldLabel(2);
            _afterLaunchCombo = MakeCombo(22, 2, 28, idx =>
            {
                if (idx >= 0 && idx < _viewModel.AfterLaunchOptions.Count)
                {
                    _viewModel.AfterLaunch = _viewModel.AfterLaunchOptions[idx].Value;
                }
            });
            _autoMemoryCheck = new CheckBox { X = 0, Y = 4, ColorScheme = TuiTheme.Card };
            _autoMemoryCheck.CheckedStateChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.AutoMemory = _autoMemoryCheck.CheckedState == CheckState.Checked;
                }
            };
            _memoryLabel = MakeFieldLabel(6);
            _memoryInput = TuiComponents.CreateInput();
            _memoryInput.X = 22;
            _memoryInput.Y = 6;
            _memoryInput.Width = 14;
            _memoryInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating && int.TryParse(_memoryInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val) && val >= 256)
                {
                    _viewModel.MemoryMb = val;
                }
            };
            _windowSizeLabel = MakeFieldLabel(8);
            _windowWidthInput = TuiComponents.CreateInput();
            _windowWidthInput.X = 22;
            _windowWidthInput.Y = 8;
            _windowWidthInput.Width = 10;
            _windowWidthInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating && int.TryParse(_windowWidthInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val) && val >= 320)
                {
                    _viewModel.WindowWidth = val;
                }
            };
            _windowHeightInput = TuiComponents.CreateInput();
            _windowHeightInput.X = 35;
            _windowHeightInput.Y = 8;
            _windowHeightInput.Width = 10;
            _windowHeightInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating && int.TryParse(_windowHeightInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val) && val >= 240)
                {
                    _viewModel.WindowHeight = val;
                }
            };
            _fullscreenCheck = new CheckBox { X = 47, Y = 8, ColorScheme = TuiTheme.Card };
            _fullscreenCheck.CheckedStateChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.Fullscreen = _fullscreenCheck.CheckedState == CheckState.Checked;
                }
            };
            _windowTitleLabel = MakeFieldLabel(10);
            _windowTitleInput = TuiComponents.CreateInput();
            _windowTitleInput.X = 22;
            _windowTitleInput.Y = 10;
            _windowTitleInput.Width = Dim.Fill(2);
            _windowTitleInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.WindowTitle = _windowTitleInput.Text ?? string.Empty;
                }
            };
            _launchCard.Add(
                _isolationLabel,
                _afterLaunchLabel,
                _autoMemoryCheck,
                _memoryLabel,
                _memoryInput,
                _windowSizeLabel,
                _windowWidthInput,
                _windowHeightInput,
                _fullscreenCheck,
                _windowTitleLabel,
                _windowTitleInput,
                _afterLaunchCombo,
                _isolationCombo);

            _downloadCard = BuildSectionCard();
            _gameSourceLabel = MakeFieldLabel(0);
            _gameSourceCombo = MakeCombo(22, 0, 28, idx =>
            {
                if (idx >= 0 && idx < _viewModel.DownloadSourceOptions.Count)
                {
                    _viewModel.GameSource = _viewModel.DownloadSourceOptions[idx].Value;
                }
            });
            _modSourceLabel = MakeFieldLabel(2);
            _modSourceCombo = MakeCombo(22, 2, 28, idx =>
            {
                if (idx >= 0 && idx < _viewModel.DownloadSourceOptions.Count)
                {
                    _viewModel.ModSource = _viewModel.DownloadSourceOptions[idx].Value;
                }
            });
            _threadsLabel = MakeFieldLabel(4);
            _threadsInput = TuiComponents.CreateInput();
            _threadsInput.X = 22;
            _threadsInput.Y = 4;
            _threadsInput.Width = 10;
            _threadsInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating && int.TryParse(_threadsInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val) && val >= 1 && val <= 128)
                {
                    _viewModel.DownloadThreads = val;
                }
            };
            _speedLimitLabel = MakeFieldLabel(6);
            _speedLimitInput = TuiComponents.CreateInput();
            _speedLimitInput.X = 22;
            _speedLimitInput.Y = 6;
            _speedLimitInput.Width = 14;
            _speedLimitInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating && int.TryParse(_speedLimitInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val) && val >= 0)
                {
                    _viewModel.SpeedLimit = val;
                }
            };
            _proxyModeLabel = MakeFieldLabel(8);
            _proxyModeCombo = MakeCombo(22, 8, 22, idx =>
            {
                if (idx >= 0 && idx < _viewModel.ProxyModeOptions.Count)
                {
                    _viewModel.ProxyMode = _viewModel.ProxyModeOptions[idx].Value;
                }
            });
            _proxyAddressInput = TuiComponents.CreateInput();
            _proxyAddressInput.X = 22;
            _proxyAddressInput.Y = 10;
            _proxyAddressInput.Width = Dim.Fill(2);
            _proxyAddressInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.ProxyAddress = _proxyAddressInput.Text ?? string.Empty;
                }
            };
            _downloadCard.Add(
                _gameSourceLabel,
                _modSourceLabel,
                _threadsLabel,
                _threadsInput,
                _speedLimitLabel,
                _speedLimitInput,
                _proxyModeLabel,
                _proxyAddressInput,
                _proxyModeCombo,
                _modSourceCombo,
                _gameSourceCombo);

            _accountCard = BuildSectionCard();
            _accountNameLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(), ColorScheme = TuiTheme.AccentLabel };
            _accountTypeLabel = new Label { X = 0, Y = 1, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _accountLeadLabel = new Label { X = 0, Y = 3, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _manageAccountsButton = TuiComponents.CreatePrimaryButton(string.Empty, () => _openAccountManager?.Invoke());
            _manageAccountsButton.X = 0;
            _manageAccountsButton.Y = 5;
            _accountCard.Add(_accountNameLabel, _accountTypeLabel, _accountLeadLabel, _manageAccountsButton);

            _appearanceCard = BuildSectionCard();
            _themeLabel = MakeFieldLabel(0);
            _lightThemeButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.SelectLightThemeCommand));
            _lightThemeButton.X = 22;
            _lightThemeButton.Y = 0;
            _darkThemeButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.SelectDarkThemeCommand));
            _darkThemeButton.X = Pos.Right(_lightThemeButton) + 2;
            _darkThemeButton.Y = 0;

            _accentLabel = MakeFieldLabel(2);
            _accentCombo = MakeCombo(22, 2, 24, idx =>
            {
                if (idx >= 0 && idx < _viewModel.AccentOptions.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.SelectAccentCommand, _viewModel.AccentOptions[idx]);
                }
            });
            _customAccentLabel = MakeFieldLabel(4);
            _customAccentInput = TuiComponents.CreateInput("#RRGGBB");
            _customAccentInput.X = 22;
            _customAccentInput.Y = 4;
            _customAccentInput.Width = 14;
            _customAccentInput.TextChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.CustomAccentInput = _customAccentInput.Text ?? string.Empty;
                }
            };
            _languageLabel = MakeFieldLabel(6);
            _languageCombo = MakeCombo(22, 6, 24, idx =>
            {
                if (idx >= 0 && idx < _viewModel.LanguageOptions.Count)
                {
                    _viewModel.Language = _viewModel.LanguageOptions[idx].Value;
                }
            });
            _motionLabel = MakeFieldLabel(8);
            _motionFullButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.SelectFullMotionCommand));
            _motionFullButton.X = 22;
            _motionFullButton.Y = 8;
            _motionReducedButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.SelectReducedMotionCommand));
            _motionReducedButton.X = Pos.Right(_motionFullButton) + 2;
            _motionReducedButton.Y = 8;

            _resetAppearanceButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ResetAppearanceCommand));
            _resetAppearanceButton.X = 0;
            _resetAppearanceButton.Y = 11;

            _appearanceCard.Add(
                _themeLabel,
                _lightThemeButton,
                _darkThemeButton,
                _accentLabel,
                _customAccentLabel,
                _customAccentInput,
                _languageLabel,
                _motionLabel,
                _motionFullButton,
                _motionReducedButton,
                _resetAppearanceButton,
                _languageCombo,
                _accentCombo);

            _updateCard = BuildSectionCard();
            _updateStatusLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(), ColorScheme = TuiTheme.Card };
            _checkUpdateButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.CheckUpdateCommand));
            _checkUpdateButton.X = 0;
            _checkUpdateButton.Y = 2;
            _cancelUpdateButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.CancelUpdateCheckCommand));
            _cancelUpdateButton.X = Pos.Right(_checkUpdateButton) + 1;
            _cancelUpdateButton.Y = 2;
            _applyUpdateButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ApplyUpdateCommand));
            _applyUpdateButton.X = Pos.Right(_cancelUpdateButton) + 1;
            _applyUpdateButton.Y = 2;
            _autoCheckUpdatesCheck = new CheckBox { X = 0, Y = 4, ColorScheme = TuiTheme.Card };
            _autoCheckUpdatesCheck.CheckedStateChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.AutoCheckUpdates = _autoCheckUpdatesCheck.CheckedState == CheckState.Checked;
                }
            };
            _updateCard.Add(_updateStatusLabel, _checkUpdateButton, _cancelUpdateButton, _applyUpdateButton, _autoCheckUpdatesCheck);

            _javaCard = BuildSectionCard();
            _restoreAutoJavaButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.RestoreAutomaticJavaCommand));
            _restoreAutoJavaButton.X = 0;
            _restoreAutoJavaButton.Y = 0;
            _scanJavaButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ScanJavaCommand));
            _scanJavaButton.X = Pos.Right(_restoreAutoJavaButton) + 1;
            _scanJavaButton.Y = 0;
            _addJavaButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.AddJavaCommand));
            _addJavaButton.X = Pos.Right(_scanJavaButton) + 1;
            _addJavaButton.Y = 0;
            _downloadJavaButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.DownloadJavaCommand));
            _downloadJavaButton.X = Pos.Right(_addJavaButton) + 1;
            _downloadJavaButton.Y = 0;

            _javaStatusLabel = new Label { X = 0, Y = 2, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _globalJavaLabel = MakeFieldLabel(3);
            _globalJavaCombo = MakeCombo(22, 3, 40, idx =>
            {
                if (idx >= 0 && idx < _viewModel.JavaRuntimes.Count)
                {
                    _viewModel.SelectedJavaRuntime = _viewModel.JavaRuntimes[idx];
                }
            });
            _javaList = TuiComponents.CreateListView();
            _javaList.X = 0;
            _javaList.Y = 5;
            _javaList.Width = Dim.Fill();
            _javaList.Height = Dim.Fill();
            _javaCard.Add(
                _restoreAutoJavaButton,
                _scanJavaButton,
                _addJavaButton,
                _downloadJavaButton,
                _javaStatusLabel,
                _globalJavaLabel,
                _javaList,
                _globalJavaCombo);

            _argsCard = BuildSectionCard();
            _resetArgsButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ResetArgumentsCommand));
            _resetArgsButton.X = 0;
            _resetArgsButton.Y = 0;
            _jvmArgsLabel = new Label { X = 0, Y = 2, Width = Dim.Fill(), ColorScheme = TuiTheme.Card };
            _jvmArgsText = new TextView
            {
                X = 0,
                Y = 3,
                Width = Dim.Fill(),
                Height = 5,
                WordWrap = true,
                ColorScheme = TuiTheme.Input,
            };
            _jvmArgsText.ContentsChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.JvmArguments = _jvmArgsText.Text ?? string.Empty;
                }
            };
            _gameArgsLabel = new Label { X = 0, Y = 9, Width = Dim.Fill(), ColorScheme = TuiTheme.Card };
            _gameArgsText = new TextView
            {
                X = 0,
                Y = 10,
                Width = Dim.Fill(),
                Height = 5,
                WordWrap = true,
                ColorScheme = TuiTheme.Input,
            };
            _gameArgsText.ContentsChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.GameArguments = _gameArgsText.Text ?? string.Empty;
                }
            };
            _argsWarningLabel = new Label { X = 0, Y = 16, Width = Dim.Fill(), ColorScheme = TuiTheme.WarningLabel };
            _argsCard.Add(_resetArgsButton, _jvmArgsLabel, _jvmArgsText, _gameArgsLabel, _gameArgsText, _argsWarningLabel);

            _mirrorsCard = BuildSectionCard();
            _addMirrorButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenMirrorDialogCommand));
            _addMirrorButton.X = 0;
            _addMirrorButton.Y = 0;
            _bmclapiCheck = new CheckBox { X = 0, Y = 2, ColorScheme = TuiTheme.Card };
            _bmclapiCheck.CheckedStateChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.BmclapiEnabled = _bmclapiCheck.CheckedState == CheckState.Checked;
                }
            };
            _mcimCheck = new CheckBox { X = 0, Y = 3, ColorScheme = TuiTheme.Card };
            _mcimCheck.CheckedStateChanged += (sender, args) =>
            {
                if (!IsUpdating)
                {
                    _viewModel.McimEnabled = _mcimCheck.CheckedState == CheckState.Checked;
                }
            };
            _customMirrorsList = TuiComponents.CreateListView();
            _customMirrorsList.X = 0;
            _customMirrorsList.Y = 5;
            _customMirrorsList.Width = Dim.Fill();
            _customMirrorsList.Height = Dim.Fill(2);
            _toggleMirrorButton = TuiComponents.CreateSecondaryButton(L.ContentUi.Enable, () =>
            {
                int idx = _customMirrorsList.SelectedItem;
                if (idx >= 0 && idx < _displayedMirrors.Count)
                {
                    _displayedMirrors[idx].Enabled = !_displayedMirrors[idx].Enabled;
                    RefreshMirrorsCard();
                }
            });
            _toggleMirrorButton.X = 0;
            _toggleMirrorButton.Y = Pos.AnchorEnd(1);
            _deleteMirrorButton = TuiComponents.CreateDangerButton(L.ContentUi.Delete, () =>
            {
                int idx = _customMirrorsList.SelectedItem;
                if (idx >= 0 && idx < _displayedMirrors.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.DeleteMirrorCommand, _displayedMirrors[idx]);
                }
            });
            _deleteMirrorButton.X = Pos.Right(_toggleMirrorButton) + 1;
            _deleteMirrorButton.Y = Pos.AnchorEnd(1);
            _mirrorsCard.Add(_addMirrorButton, _bmclapiCheck, _mcimCheck, _customMirrorsList, _toggleMirrorButton, _deleteMirrorButton);

            _widgetsCard = BuildSectionCard();
            _widgetsInstallButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
            {
                if (_viewModel.WidgetList != null)
                {
                    TuiComponents.ExecuteCommand(_viewModel.WidgetList.InstallCommand);
                }
            });
            _widgetsInstallButton.X = 0;
            _widgetsInstallButton.Y = 0;
            _widgetsList = TuiComponents.CreateListView();
            _widgetsList.X = 0;
            _widgetsList.Y = 2;
            _widgetsList.Width = Dim.Fill();
            _widgetsList.Height = Dim.Fill(2);
            _widgetsList.OpenSelectedItem += (sender, args) => ToggleSelectedWidget();
            _widgetsEmptyLabel = new Label
            {
                X = 2,
                Y = 3,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };
            _widgetsToggleButton = TuiComponents.CreateSecondaryButton(string.Empty, ToggleSelectedWidget);
            _widgetsToggleButton.X = 0;
            _widgetsToggleButton.Y = Pos.AnchorEnd(1);
            _widgetsRunButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
            {
                int idx = _widgetsList.SelectedItem;
                if (_viewModel.WidgetList != null && idx >= 0 && idx < _viewModel.WidgetList.Widgets.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.WidgetList.RunCommand, _viewModel.WidgetList.Widgets[idx]);
                }
            });
            _widgetsRunButton.X = Pos.Right(_widgetsToggleButton) + 1;
            _widgetsRunButton.Y = Pos.AnchorEnd(1);
            _widgetsUninstallButton = TuiComponents.CreateDangerButton(string.Empty, () =>
            {
                int idx = _widgetsList.SelectedItem;
                if (_viewModel.WidgetList != null && idx >= 0 && idx < _viewModel.WidgetList.Widgets.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.WidgetList.UninstallCommand, _viewModel.WidgetList.Widgets[idx]);
                }
            });
            _widgetsUninstallButton.X = Pos.Right(_widgetsRunButton) + 1;
            _widgetsUninstallButton.Y = Pos.AnchorEnd(1);
            _widgetsCard.Add(_widgetsInstallButton, _widgetsList, _widgetsEmptyLabel, _widgetsToggleButton, _widgetsRunButton, _widgetsUninstallButton);

            _rightPane.Add(
                _headTitleLabel,
                _headSubtitleLabel,
                _launchCard,
                _downloadCard,
                _accountCard,
                _appearanceCard,
                _updateCard,
                _javaCard,
                _argsCard,
                _mirrorsCard,
                _widgetsCard);

            Add(_leftRail, _rightPane);
            Subscribe(_viewModel, OnViewModelChanged);
            RefreshAll();
        }

        private static FrameView BuildSectionCard()
        {
            FrameView card = TuiComponents.CreateCard(string.Empty);
            card.X = 0;
            card.Y = 2;
            card.Width = Dim.Fill();
            card.Height = Dim.Fill();
            return card;
        }

        private static Label MakeFieldLabel(int y)
        {
            return new Label
            {
                X = 0,
                Y = y,
                Width = 21,
                ColorScheme = TuiTheme.Card,
            };
        }

        private OptionPicker MakeCombo(int x, int y, int width, Action<int> onChanged)
        {
            var picker = new OptionPicker
            {
                X = x,
                Y = y,
                Width = Dim.Fill(2),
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

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            SyncWidgetsSubscription();
            RefreshAll();
        }

        public override void ApplyTheme()
        {
            base.ApplyTheme();
            _leftRail.ColorScheme = TuiTheme.Sidebar;
            _sectionList.ColorScheme = TuiTheme.Sidebar;
            _saveHintLabel.ColorScheme = TuiTheme.MutedSidebar;
            _rightPane.ColorScheme = TuiTheme.Canvas;
            _headTitleLabel.ColorScheme = TuiTheme.AccentCanvas;
            _headSubtitleLabel.ColorScheme = TuiTheme.MutedCanvas;
            ApplyCardTreeTheme(_launchCard);
            ApplyCardTreeTheme(_downloadCard);
            ApplyCardTreeTheme(_accountCard);
            ApplyCardTreeTheme(_appearanceCard);
            ApplyCardTreeTheme(_updateCard);
            ApplyCardTreeTheme(_javaCard);
            ApplyCardTreeTheme(_argsCard);
            ApplyCardTreeTheme(_mirrorsCard);
            ApplyCardTreeTheme(_widgetsCard);
            _accountNameLabel.ColorScheme = TuiTheme.AccentLabel;
            _accountTypeLabel.ColorScheme = TuiTheme.Muted;
            _accountLeadLabel.ColorScheme = TuiTheme.Muted;
            _manageAccountsButton.ColorScheme = TuiTheme.PrimaryButton;
            _checkUpdateButton.ColorScheme = TuiTheme.PrimaryButton;
            _applyUpdateButton.ColorScheme = TuiTheme.PrimaryButton;
            _downloadJavaButton.ColorScheme = TuiTheme.PrimaryButton;
            _javaStatusLabel.ColorScheme = TuiTheme.Muted;
            _jvmArgsText.ColorScheme = TuiTheme.Input;
            _gameArgsText.ColorScheme = TuiTheme.Input;
            _argsWarningLabel.ColorScheme = TuiTheme.WarningLabel;
            _addMirrorButton.ColorScheme = TuiTheme.PrimaryButton;
            _deleteMirrorButton.ColorScheme = TuiTheme.DangerButton;
            _widgetsInstallButton.ColorScheme = TuiTheme.PrimaryButton;
            _widgetsUninstallButton.ColorScheme = TuiTheme.DangerButton;
            RefreshAll();
            SetNeedsDraw();
        }

        public override void RefreshAll()
        {
            RunUpdating(() =>
            {
                SyncWidgetsSubscription();
                _leftRail.Title = _viewModel.SettingsTitle;
                _saveHintLabel.Text = _viewModel.SaveHint;

                _commonModeButton.Text = _viewModel.CommonModeLabel;
                _commonModeButton.ColorScheme = _viewModel.IsCommonMode ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;
                _advancedModeButton.Text = _viewModel.AdvancedModeLabel;
                _advancedModeButton.ColorScheme = _viewModel.IsAdvancedMode ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;

                _sectionKeys.Clear();
                var sectionLabels = new List<string>();
                int selectedSectionIdx = 0;

                if (_viewModel.IsCommonMode)
                {
                    AddSection("sec-launch", _viewModel.LaunchSectionLabel, _viewModel.IsLaunchSection, sectionLabels, ref selectedSectionIdx);
                    AddSection("sec-download", _viewModel.DownloadSectionLabel, _viewModel.IsDownloadSection, sectionLabels, ref selectedSectionIdx);
                    AddSection("sec-account", _viewModel.AccountSectionLabel, _viewModel.IsAccountSection, sectionLabels, ref selectedSectionIdx);
                    AddSection("sec-ui", _viewModel.AppearanceSectionLabel, _viewModel.IsAppearanceSection, sectionLabels, ref selectedSectionIdx);
                    AddSection("sec-update", _viewModel.UpdateSectionLabel, _viewModel.IsUpdateSection, sectionLabels, ref selectedSectionIdx);
                    AddSection("sec-widgets", _viewModel.WidgetsSectionLabel, _viewModel.IsWidgetsSection, sectionLabels, ref selectedSectionIdx);
                }
                else
                {
                    AddSection("sec-java", _viewModel.JavaSectionLabel, _viewModel.IsJavaSection, sectionLabels, ref selectedSectionIdx);
                    AddSection("sec-args", _viewModel.ArgumentsTitle, _viewModel.IsArgumentsSection, sectionLabels, ref selectedSectionIdx);
                    AddSection("sec-mirrors", _viewModel.MirrorsTitle, _viewModel.IsMirrorsSection, sectionLabels, ref selectedSectionIdx);
                }

                TuiComponents.SetListItems(_sectionList, sectionLabels, selectedSectionIdx);

                _headTitleLabel.Text = TuiComponents.BulletArrow + " " + _viewModel.HeadTitle;
                _headSubtitleLabel.Text = _viewModel.HeadSubtitle;

                _launchCard.Visible = _viewModel.IsCommonMode && _viewModel.IsLaunchSection;
                _downloadCard.Visible = _viewModel.IsCommonMode && _viewModel.IsDownloadSection;
                _accountCard.Visible = _viewModel.IsCommonMode && _viewModel.IsAccountSection;
                _appearanceCard.Visible = _viewModel.IsCommonMode && _viewModel.IsAppearanceSection;
                _updateCard.Visible = _viewModel.IsCommonMode && _viewModel.IsUpdateSection;
                _widgetsCard.Visible = _viewModel.IsCommonMode && _viewModel.IsWidgetsSection;
                _javaCard.Visible = _viewModel.IsAdvancedMode && _viewModel.IsJavaSection;
                _argsCard.Visible = _viewModel.IsAdvancedMode && _viewModel.IsArgumentsSection;
                _mirrorsCard.Visible = _viewModel.IsAdvancedMode && _viewModel.IsMirrorsSection;

                if (_launchCard.Visible) RefreshLaunchCard();
                if (_downloadCard.Visible) RefreshDownloadCard();
                if (_accountCard.Visible) RefreshAccountCard();
                if (_appearanceCard.Visible) RefreshAppearanceCard();
                if (_updateCard.Visible) RefreshUpdateCard();
                if (_widgetsCard.Visible) RefreshWidgetsCard();
                if (_javaCard.Visible) RefreshJavaCard();
                if (_argsCard.Visible) RefreshArgsCard();
                if (_mirrorsCard.Visible) RefreshMirrorsCard();
            });
        }

        private void AddSection(string key, string label, bool selected, List<string> labels, ref int selectedIdx)
        {
            if (selected)
            {
                selectedIdx = _sectionKeys.Count;
            }

            _sectionKeys.Add(key);
            labels.Add(TuiComponents.FormatNavLabel(label, selected));
        }

        private void RefreshLaunchCard()
        {
            _launchCard.Title = _viewModel.BasicLaunchTitle;
            _isolationLabel.Text = _viewModel.IsolationLabel;
            var isoLabels = new List<string>();
            int isoIdx = 0;
            for (int i = 0; i < _viewModel.IsolationOptions.Count; i++)
            {
                isoLabels.Add(_viewModel.IsolationOptions[i].Label);
                if (string.Equals(_viewModel.IsolationOptions[i].Value, _viewModel.Isolation, StringComparison.Ordinal))
                {
                    isoIdx = i;
                }
            }

            _isolationCombo.DialogTitle = _viewModel.IsolationLabel;
            _isolationCombo.SetItems(isoLabels, isoIdx);

            _afterLaunchLabel.Text = _viewModel.AfterLaunchLabel;
            _afterLaunchCombo.DialogTitle = _viewModel.AfterLaunchLabel;
            SetSettingOptionCombo(_afterLaunchCombo, _viewModel.AfterLaunchOptions, _viewModel.AfterLaunch);

            _autoMemoryCheck.Text = _viewModel.AutoMemoryLabel;
            TuiComponents.SetCheckState(_autoMemoryCheck, _viewModel.AutoMemory);

            _memoryLabel.Text = _viewModel.MemoryLabel + " (" + _viewModel.MemoryText + ")";
            _memoryInput.Enabled = _viewModel.IsMemoryManual;
            TuiComponents.SetFieldText(_memoryInput, _viewModel.MemoryMb.ToString(CultureInfo.InvariantCulture));

            _windowSizeLabel.Text = _viewModel.WindowSizeLabel;
            _windowWidthInput.Enabled = _viewModel.IsWindowSizeEditable;
            _windowHeightInput.Enabled = _viewModel.IsWindowSizeEditable;
            TuiComponents.SetFieldText(_windowWidthInput, _viewModel.WindowWidth.ToString(CultureInfo.InvariantCulture));
            TuiComponents.SetFieldText(_windowHeightInput, _viewModel.WindowHeight.ToString(CultureInfo.InvariantCulture));
            _fullscreenCheck.Text = _viewModel.FullscreenLabel;
            TuiComponents.SetCheckState(_fullscreenCheck, _viewModel.Fullscreen);

            _windowTitleLabel.Text = _viewModel.WindowTitleLabel;
            TuiComponents.SetFieldText(_windowTitleInput, _viewModel.WindowTitle);
        }

        private void RefreshDownloadCard()
        {
            _downloadCard.Title = _viewModel.DownloadSectionLabel;
            _gameSourceLabel.Text = _viewModel.GameSourceLabel;
            _gameSourceCombo.DialogTitle = _viewModel.GameSourceLabel;
            SetSettingOptionCombo(_gameSourceCombo, _viewModel.DownloadSourceOptions, _viewModel.GameSource);
            _modSourceLabel.Text = _viewModel.ModSourceLabel;
            _modSourceCombo.DialogTitle = _viewModel.ModSourceLabel;
            SetSettingOptionCombo(_modSourceCombo, _viewModel.DownloadSourceOptions, _viewModel.ModSource);

            _threadsLabel.Text = _viewModel.ThreadsLabel;
            TuiComponents.SetFieldText(_threadsInput, _viewModel.DownloadThreads.ToString(CultureInfo.InvariantCulture));

            _speedLimitLabel.Text = _viewModel.SpeedLimitLabel;
            TuiComponents.SetFieldText(_speedLimitInput, _viewModel.SpeedLimit.ToString(CultureInfo.InvariantCulture));

            _proxyModeLabel.Text = _viewModel.ProxyLabel;
            _proxyModeCombo.DialogTitle = _viewModel.ProxyLabel;
            SetSettingOptionCombo(_proxyModeCombo, _viewModel.ProxyModeOptions, _viewModel.ProxyMode);
            _proxyAddressInput.Visible = _viewModel.ShowProxyAddress;
            TuiComponents.SetFieldText(_proxyAddressInput, _viewModel.ProxyAddress);
        }

        private void RefreshAccountCard()
        {
            _accountCard.Title = _viewModel.AccountTitle;
            _accountNameLabel.Text = (_viewModel.HasAccount ? TuiComponents.ActiveDot : TuiComponents.InactiveDot) + " " + _viewModel.AccountName;
            _accountTypeLabel.Text = _viewModel.AccountTypeLabel;
            _accountLeadLabel.Text = _viewModel.AccountLead;
            _manageAccountsButton.Text = _viewModel.AccountManage;
        }

        private void RefreshAppearanceCard()
        {
            _appearanceCard.Title = _viewModel.AppearanceSectionLabel;
            _themeLabel.Text = _viewModel.ThemeLabel;
            _lightThemeButton.Text = _viewModel.ThemeLight;
            _lightThemeButton.ColorScheme = _viewModel.IsLightTheme ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;
            _darkThemeButton.Text = _viewModel.ThemeDark;
            _darkThemeButton.ColorScheme = _viewModel.IsDarkTheme ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;

            _accentLabel.Text = _viewModel.ThemeColorLabel;
            var accentLabels = new List<string>();
            int accentIdx = 0;
            for (int i = 0; i < _viewModel.AccentOptions.Count; i++)
            {
                SettingOption opt = _viewModel.AccentOptions[i];
                accentLabels.Add(opt.Label + " (" + opt.Value + ")");
                if (opt.IsSelected)
                {
                    accentIdx = i;
                }
            }

            _accentCombo.DialogTitle = _viewModel.ThemeColorLabel;
            _accentCombo.SetItems(accentLabels, accentIdx);

            _customAccentLabel.Text = _viewModel.CustomAccentLabel;
            TuiComponents.SetFieldText(_customAccentInput, _viewModel.CustomAccentInput);

            _languageLabel.Text = _viewModel.LanguageLabel;
            _languageCombo.DialogTitle = _viewModel.LanguageLabel;
            SetSettingOptionCombo(_languageCombo, _viewModel.LanguageOptions, _viewModel.Language);

            _motionLabel.Text = _viewModel.MotionLabel;
            _motionFullButton.Text = _viewModel.MotionFull;
            _motionFullButton.ColorScheme = _viewModel.IsMotionFull ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;
            _motionReducedButton.Text = _viewModel.MotionReduced;
            _motionReducedButton.ColorScheme = _viewModel.IsMotionReduced ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;

            _resetAppearanceButton.Text = _viewModel.AppearanceReset;
        }

        private void RefreshUpdateCard()
        {
            _updateCard.Title = _viewModel.UpdateSectionLabel;
            _updateStatusLabel.Text = _viewModel.UpdateStatusLabel + ": " + _viewModel.UpdateStatusText;
            _checkUpdateButton.Text = _viewModel.CheckUpdateText;
            _checkUpdateButton.Enabled = !_viewModel.IsCheckingUpdate;
            _cancelUpdateButton.Visible = _viewModel.IsCheckingUpdate;
            _cancelUpdateButton.Text = _viewModel.CancelUpdateCheckText;
            _applyUpdateButton.Visible = _viewModel.HasAvailableUpdate;
            _applyUpdateButton.Text = _viewModel.ApplyUpdateText;
            _autoCheckUpdatesCheck.Text = _viewModel.AutoCheckUpdatesLabel;
            TuiComponents.SetCheckState(_autoCheckUpdatesCheck, _viewModel.AutoCheckUpdates);
        }

        private void RefreshJavaCard()
        {
            _javaCard.Title = _viewModel.JavaSectionLabel;
            _restoreAutoJavaButton.Text = _viewModel.RestoreAutomaticJavaText;
            _scanJavaButton.Text = _viewModel.ScanJavaText;
            _addJavaButton.Text = _viewModel.AddJavaText;
            _downloadJavaButton.Text = _viewModel.DownloadJavaText;
            _javaStatusLabel.Text = _viewModel.OperationStatusText ?? string.Empty;
            _globalJavaLabel.Text = _viewModel.GlobalJavaLabel;

            var runtimeNames = new List<string>();
            int runtimeIdx = 0;
            for (int i = 0; i < _viewModel.JavaRuntimes.Count; i++)
            {
                runtimeNames.Add(_viewModel.JavaRuntimes[i].Name);
                if (ReferenceEquals(_viewModel.JavaRuntimes[i], _viewModel.SelectedJavaRuntime))
                {
                    runtimeIdx = i;
                }
            }

            _globalJavaCombo.DialogTitle = _viewModel.GlobalJavaLabel;
            _globalJavaCombo.SetItems(runtimeNames, runtimeIdx);

            var rows = new List<string>();
            for (int i = 0; i < _viewModel.JavaRuntimeItems.Count; i++)
            {
                JavaRuntimeOption item = _viewModel.JavaRuntimeItems[i];
                rows.Add(TuiComponents.ActiveDot + " " + item.Name + TuiComponents.SeparatorDot + item.Path);
            }

            TuiComponents.SetListItems(_javaList, rows, _javaList.SelectedItem);
        }

        private void RefreshArgsCard()
        {
            _argsCard.Title = _viewModel.ArgumentsTitle;
            _resetArgsButton.Text = _viewModel.ResetArgumentsText;
            _jvmArgsLabel.Text = _viewModel.JvmArgumentsLabel;
            string jvm = _viewModel.JvmArguments ?? string.Empty;
            if (!string.Equals(_jvmArgsText.Text, jvm, StringComparison.Ordinal))
            {
                _jvmArgsText.Text = jvm;
            }

            _gameArgsLabel.Text = _viewModel.GameArgumentsLabel;
            string game = _viewModel.GameArguments ?? string.Empty;
            if (!string.Equals(_gameArgsText.Text, game, StringComparison.Ordinal))
            {
                _gameArgsText.Text = game;
            }

            _argsWarningLabel.Text = _viewModel.ArgumentsWarning;
        }

        private void RefreshMirrorsCard()
        {
            _mirrorsCard.Title = _viewModel.MirrorsTitle;
            _addMirrorButton.Text = "+ " + _viewModel.MirrorsAdd;
            _bmclapiCheck.Text = _viewModel.BmclapiLabel + TuiComponents.SeparatorDot + _viewModel.MirrorsBmclapiDesc;
            TuiComponents.SetCheckState(_bmclapiCheck, _viewModel.BmclapiEnabled);
            _mcimCheck.Text = _viewModel.McimLabel + TuiComponents.SeparatorDot + _viewModel.MirrorsMcimDesc;
            TuiComponents.SetCheckState(_mcimCheck, _viewModel.McimEnabled);

            _displayedMirrors.Clear();
            var rows = new List<string>();
            for (int i = 0; i < _viewModel.CustomMirrors.Count; i++)
            {
                SettingsViewModel.MirrorRow row = _viewModel.CustomMirrors[i];
                _displayedMirrors.Add(row);
                string mark = row.Enabled ? TuiComponents.CheckGlyph : TuiComponents.CrossGlyph;
                rows.Add("[" + mark + "] " + row.Name + " (" + row.Host + ")");
            }

            TuiComponents.SetListItems(_customMirrorsList, rows, _customMirrorsList.SelectedItem);
            _toggleMirrorButton.Text = L.ContentUi.Enable;
            _deleteMirrorButton.Text = L.ContentUi.Delete;
            _toggleMirrorButton.Enabled = _displayedMirrors.Count > 0;
            _deleteMirrorButton.Enabled = _displayedMirrors.Count > 0;
        }

        private void ToggleSelectedWidget()
        {
            var widgets = _viewModel.WidgetList;
            int idx = _widgetsList.SelectedItem;
            if (widgets != null && idx >= 0 && idx < widgets.Widgets.Count)
            {
                TuiComponents.ExecuteCommand(widgets.ToggleCommand, widgets.Widgets[idx]);
            }
        }

        private void SyncWidgetsSubscription()
        {
            var next = _viewModel.WidgetList;
            if (ReferenceEquals(_subscribedWidgets, next))
            {
                return;
            }

            if (_subscribedWidgets != null)
            {
                _subscribedWidgets.Widgets.CollectionChanged -= OnSubscribedWidgetsCollectionChanged;
                _subscribedWidgets.PropertyChanged -= OnSubscribedWidgetsPropertyChanged;
            }

            _subscribedWidgets = next;
            if (_subscribedWidgets != null)
            {
                _subscribedWidgets.Widgets.CollectionChanged += OnSubscribedWidgetsCollectionChanged;
                _subscribedWidgets.PropertyChanged += OnSubscribedWidgetsPropertyChanged;
            }
        }

        private void OnSubscribedWidgetsCollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args)
        {
            RefreshAll();
        }

        private void OnSubscribedWidgetsPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            RefreshAll();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                var current = _subscribedWidgets;
                _subscribedWidgets = null;
                if (current != null)
                {
                    current.Widgets.CollectionChanged -= OnSubscribedWidgetsCollectionChanged;
                    current.PropertyChanged -= OnSubscribedWidgetsPropertyChanged;
                }
            }

            base.Dispose(disposing);
        }

        private void RefreshWidgetsCard()
        {
            var widgets = _viewModel.WidgetList;
            _widgetsCard.Title = widgets == null ? _viewModel.WidgetsSectionLabel : widgets.Title;
            _widgetsInstallButton.Text = widgets == null ? _viewModel.WidgetsSectionLabel : "+ " + widgets.InstallButtonText;
            _widgetsUninstallButton.Text = widgets == null ? string.Empty : widgets.UninstallButtonText;
            _widgetsRunButton.Text = widgets == null ? string.Empty : widgets.RunButtonText;
            _widgetsToggleButton.Text = L.ContentUi.Enable + "/" + L.ContentUi.Disable;
            _widgetsEmptyLabel.Text = widgets == null ? string.Empty : widgets.EmptyText;

            var rows = new List<string>();
            if (widgets != null)
            {
                for (int i = 0; i < widgets.Widgets.Count; i++)
                {
                    var row = widgets.Widgets[i];
                    string mark = row.IsEnabled ? TuiComponents.CheckGlyph : TuiComponents.CrossGlyph;
                    string state = string.IsNullOrEmpty(row.StateText) ? string.Empty : " | " + row.StateText;
                    rows.Add("[" + mark + "] [" + row.Kind.ToUpperInvariant() + "] " + row.Title + " (" + row.Version + ")"
                        + TuiComponents.SeparatorDot + row.Description + " | " + row.PermissionText + state);
                }
            }

            bool hasRows = rows.Count > 0;
            _widgetsList.Visible = hasRows;
            _widgetsEmptyLabel.Visible = !hasRows;
            _widgetsToggleButton.Enabled = hasRows;
            _widgetsRunButton.Enabled = hasRows;
            _widgetsUninstallButton.Enabled = hasRows;
            TuiComponents.SetListItems(_widgetsList, rows, _widgetsList.SelectedItem);
        }

        private static void SetSettingOptionCombo(OptionPicker combo, IList<SettingOption> options, string currentValue)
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
    }
}
