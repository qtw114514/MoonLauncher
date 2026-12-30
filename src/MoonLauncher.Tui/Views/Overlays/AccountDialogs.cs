using System;
using System.Collections.Generic;
using System.ComponentModel;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Accounts;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views.Overlays
{
    internal sealed class AccountManagerDialog : Dialog
    {
        private readonly AccountsViewModel _viewModel;
        private readonly ListView _accountsList;
        private readonly Label _noteLabel;
        private readonly Button _selectButton;
        private readonly Button _deleteButton;
        private readonly Button _reloginButton;
        private readonly Button _skinButton;
        private readonly List<AccountsViewModel.AccountRow> _displayed = new List<AccountsViewModel.AccountRow>();

        public AccountManagerDialog(AccountsViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.ManagerTitleLabel;
            Width = Dim.Percent(64);
            Height = Dim.Percent(62);
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            _accountsList = TuiComponents.CreateListView();
            _accountsList.X = 1;
            _accountsList.Y = 1;
            _accountsList.Width = Dim.Fill(1);
            _accountsList.Height = Dim.Fill(8);
            _accountsList.OpenSelectedItem += (sender, args) => SelectCurrent();
            _accountsList.SelectedItemChanged += (sender, args) => UpdateActionButtons();

            _noteLabel = new Label
            {
                X = 1,
                Y = Pos.AnchorEnd(4),
                Width = Dim.Fill(1),
                ColorScheme = TuiTheme.Muted,
            };

            _selectButton = TuiComponents.CreatePrimaryButton(viewModel.CurrentLabel, SelectCurrent);
            _selectButton.X = 1;
            _selectButton.Y = Pos.AnchorEnd(2);

            _deleteButton = TuiComponents.CreateDangerButton(viewModel.DeleteLabel, () =>
            {
                int idx = _accountsList.SelectedItem;
                if (idx >= 0 && idx < _displayed.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.DeleteAccountCommand, _displayed[idx]);
                }
            });
            _deleteButton.X = Pos.Right(_selectButton) + 1;
            _deleteButton.Y = Pos.AnchorEnd(2);

            _reloginButton = TuiComponents.CreateSecondaryButton(viewModel.ReloginLabel, ReloginSelected);
            _reloginButton.X = 1;
            _reloginButton.Y = Pos.AnchorEnd(7);

            _skinButton = TuiComponents.CreateSecondaryButton(viewModel.ManageSkinLabel, OpenSkinSelected);
            _skinButton.X = Pos.Right(_reloginButton) + 1;
            _skinButton.Y = Pos.AnchorEnd(7);

            Add(_accountsList, _noteLabel, _selectButton, _deleteButton, _reloginButton, _skinButton);

            Button addBtn = TuiComponents.CreateSecondaryButton("+ " + viewModel.AddAccountLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.OpenAddDialogCommand);
                Application.RequestStop(this);
            });
            Button doneBtn = TuiComponents.CreatePrimaryButton(viewModel.DoneLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseManagerCommand);
                Application.RequestStop(this);
            });
            AddButton(addBtn);
            AddButton(doneBtn);

            _viewModel.PropertyChanged += OnViewModelChanged;
            Refresh();
        }

        private void SelectCurrent()
        {
            int idx = _accountsList.SelectedItem;
            if (idx >= 0 && idx < _displayed.Count)
            {
                TuiComponents.ExecuteCommand(_viewModel.SelectAccountCommand, _displayed[idx]);
            }
        }

        private AccountsViewModel.AccountRow SelectedRow()
        {
            int idx = _accountsList.SelectedItem;
            return idx >= 0 && idx < _displayed.Count ? _displayed[idx] : null;
        }

        private void UpdateActionButtons()
        {
            AccountsViewModel.AccountRow row = SelectedRow();
            _reloginButton.Enabled = row != null && !row.IsOffline;
            _skinButton.Enabled = row != null;
        }

        private void ReloginSelected()
        {
            AccountsViewModel.AccountRow row = SelectedRow();
            if (row == null || row.IsOffline)
            {
                return;
            }

            _ = _viewModel.ReloginAccountAsync(row);
            TuiComponents.ExecuteCommand(_viewModel.CloseManagerCommand);
            Application.RequestStop(this);
        }

        private void OpenSkinSelected()
        {
            AccountsViewModel.AccountRow row = SelectedRow();
            if (row == null)
            {
                return;
            }

            TuiComponents.ExecuteCommand(_viewModel.OpenSkinCommand, row);
            TuiComponents.ExecuteCommand(_viewModel.CloseManagerCommand);
            Application.RequestStop(this);
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsManagerDialogOpen" && !_viewModel.IsManagerDialogOpen)
            {
                Application.RequestStop(this);
                return;
            }

            Refresh();
        }

        private void Refresh()
        {
            _displayed.Clear();
            var rows = new List<string>();
            int selectedIdx = 0;
            if (_viewModel.Accounts != null)
            {
                for (int i = 0; i < _viewModel.Accounts.Count; i++)
                {
                    AccountsViewModel.AccountRow row = _viewModel.Accounts[i];
                    _displayed.Add(row);
                    string mark = row.IsCurrent ? TuiComponents.ActiveDot : TuiComponents.InactiveDot;
                    string expired = row.NeedsRelogin ? " [" + _viewModel.ExpiredBadgeLabel + "]" : string.Empty;
                    rows.Add(mark + " " + row.UserName + " (" + row.TypeLabel + ")" + expired);
                    if (row.IsCurrent)
                    {
                        selectedIdx = i;
                    }
                }
            }

            _noteLabel.Text = rows.Count == 0 ? _viewModel.EmptyHintLabel : _viewModel.ManagerNoteLabel;
            _selectButton.Enabled = rows.Count > 0;
            _deleteButton.Enabled = rows.Count > 0;
            TuiComponents.SetListItems(_accountsList, rows, selectedIdx);
            UpdateActionButtons();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _viewModel.PropertyChanged -= OnViewModelChanged;
            }

            base.Dispose(disposing);
        }
    }

    internal sealed class AddAccountDialog : Dialog
    {
        private readonly AccountsViewModel _viewModel;
        private readonly Button _offlineKindButton;
        private readonly Button _microsoftKindButton;
        private readonly Button _yggdrasilKindButton;

        private readonly View _offlinePane;
        private readonly Label _offlineLabel;
        private readonly TextField _offlineInput;

        private readonly View _microsoftPane;
        private readonly Label _deviceCodeTitleLabel;
        private readonly Label _deviceCodeValueLabel;
        private readonly Label _deviceCodeUrlLabel;
        private readonly Label _microsoftStatusLabel;
        private readonly Button _copyCodeButton;
        private readonly Button _openVerifyButton;
        private readonly Button _cancelMsButton;

        private readonly View _yggdrasilPane;
        private readonly Label _yggUrlLabel;
        private readonly TextField _yggUrlInput;
        private readonly Label _yggUserLabel;
        private readonly TextField _yggUserInput;
        private readonly Label _yggPassLabel;
        private readonly TextField _yggPassInput;

        private readonly Label _errorLabel;
        private readonly Button _confirmButton;
        private bool _updating;

        public AddAccountDialog(AccountsViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.AddDialogTitle;
            Width = Dim.Percent(66);
            Height = 20;
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            _offlineKindButton = TuiComponents.CreateSecondaryButton(viewModel.TypeOfflineLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.SelectAddKindCommand, AccountsViewModel.AddKindOffline));
            _offlineKindButton.X = 1;
            _offlineKindButton.Y = 1;

            _microsoftKindButton = TuiComponents.CreateSecondaryButton(viewModel.TypeMicrosoftLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.SelectAddKindCommand, AccountsViewModel.AddKindMicrosoft));
            _microsoftKindButton.X = Pos.Right(_offlineKindButton) + 1;
            _microsoftKindButton.Y = 1;

            _yggdrasilKindButton = TuiComponents.CreateSecondaryButton(viewModel.TypeYggdrasilLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.SelectAddKindCommand, AccountsViewModel.AddKindYggdrasil));
            _yggdrasilKindButton.X = Pos.Right(_microsoftKindButton) + 1;
            _yggdrasilKindButton.Y = 1;

            _offlinePane = new View { X = 1, Y = 3, Width = Dim.Fill(1), Height = 10, ColorScheme = TuiTheme.Dialog, CanFocus = true };
            _offlineLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(), Text = viewModel.OfflineNameLabel, ColorScheme = TuiTheme.Dialog };
            _offlineInput = TuiComponents.CreateInput();
            _offlineInput.X = 0;
            _offlineInput.Y = 1;
            _offlineInput.Width = Dim.Fill();
            _offlineInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.OfflineName = _offlineInput.Text ?? string.Empty;
                }
            };
            _offlinePane.Add(_offlineLabel, _offlineInput);

            _microsoftPane = new View { X = 1, Y = 3, Width = Dim.Fill(1), Height = 10, ColorScheme = TuiTheme.Dialog, CanFocus = true };
            _deviceCodeTitleLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(), Text = viewModel.DeviceCodeTitleLabel, ColorScheme = TuiTheme.Dialog };
            _deviceCodeValueLabel = new Label { X = 0, Y = 1, Width = Dim.Fill(), ColorScheme = TuiTheme.AccentLabel };
            _deviceCodeUrlLabel = new Label { X = 0, Y = 2, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _microsoftStatusLabel = new Label { X = 0, Y = 3, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _copyCodeButton = TuiComponents.CreateSecondaryButton(viewModel.CopyCodeLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.CopyUserCodeCommand));
            _copyCodeButton.X = 0;
            _copyCodeButton.Y = 5;
            _openVerifyButton = TuiComponents.CreateSecondaryButton(viewModel.OpenVerificationLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenVerificationCommand));
            _openVerifyButton.X = Pos.Right(_copyCodeButton) + 1;
            _openVerifyButton.Y = 5;
            _cancelMsButton = TuiComponents.CreateDangerButton(viewModel.MicrosoftCancelLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.CancelMicrosoftCommand));
            _cancelMsButton.X = Pos.Right(_openVerifyButton) + 1;
            _cancelMsButton.Y = 5;
            _microsoftPane.Add(
                _deviceCodeTitleLabel,
                _deviceCodeValueLabel,
                _deviceCodeUrlLabel,
                _microsoftStatusLabel,
                _copyCodeButton,
                _openVerifyButton,
                _cancelMsButton);

            _yggdrasilPane = new View { X = 1, Y = 3, Width = Dim.Fill(1), Height = 10, ColorScheme = TuiTheme.Dialog, CanFocus = true };
            _yggUrlLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(), Text = viewModel.BaseUrlLabel, ColorScheme = TuiTheme.Dialog };
            _yggUrlInput = TuiComponents.CreateInput();
            _yggUrlInput.X = 0;
            _yggUrlInput.Y = 1;
            _yggUrlInput.Width = Dim.Fill();
            _yggUrlInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.YggdrasilBaseUrl = _yggUrlInput.Text ?? string.Empty;
                }
            };
            _yggUserLabel = new Label { X = 0, Y = 3, Width = Dim.Fill(), Text = viewModel.UserNameLabel, ColorScheme = TuiTheme.Dialog };
            _yggUserInput = TuiComponents.CreateInput();
            _yggUserInput.X = 0;
            _yggUserInput.Y = 4;
            _yggUserInput.Width = Dim.Fill();
            _yggUserInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.YggdrasilUserName = _yggUserInput.Text ?? string.Empty;
                }
            };
            _yggPassLabel = new Label { X = 0, Y = 6, Width = Dim.Fill(), Text = viewModel.PasswordLabel, ColorScheme = TuiTheme.Dialog };
            _yggPassInput = TuiComponents.CreateInput(null, true);
            _yggPassInput.X = 0;
            _yggPassInput.Y = 7;
            _yggPassInput.Width = Dim.Fill();
            _yggPassInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.YggdrasilPassword = _yggPassInput.Text ?? string.Empty;
                }
            };
            _yggdrasilPane.Add(_yggUrlLabel, _yggUrlInput, _yggUserLabel, _yggUserInput, _yggPassLabel, _yggPassInput);

            _errorLabel = new Label
            {
                X = 1,
                Y = Pos.AnchorEnd(3),
                Width = Dim.Fill(1),
                ColorScheme = TuiTheme.DangerLabel,
            };

            Add(_offlineKindButton, _microsoftKindButton, _yggdrasilKindButton, _offlinePane, _microsoftPane, _yggdrasilPane, _errorLabel);

            Button cancelBtn = TuiComponents.CreateSecondaryButton(viewModel.MicrosoftCancelLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseAddDialogCommand);
                Application.RequestStop(this);
            });
            _confirmButton = TuiComponents.CreatePrimaryButton(viewModel.AddConfirmLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.ConfirmAddCommand));
            AddButton(cancelBtn);
            AddButton(_confirmButton);

            _viewModel.PropertyChanged += OnViewModelChanged;
            Refresh();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsAddDialogOpen" && !_viewModel.IsAddDialogOpen)
            {
                Application.RequestStop(this);
                return;
            }

            Refresh();
        }

        private void Refresh()
        {
            if (_updating)
            {
                return;
            }

            _updating = true;
            try
            {
                _offlineKindButton.ColorScheme = _viewModel.IsOfflineKind ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;
                _microsoftKindButton.ColorScheme = _viewModel.IsMicrosoftKind ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;
                _yggdrasilKindButton.ColorScheme = _viewModel.IsYggdrasilKind ? TuiTheme.PrimaryButton : TuiTheme.SecondaryButton;

                _offlinePane.Visible = _viewModel.IsOfflineKind;
                _microsoftPane.Visible = _viewModel.IsMicrosoftKind;
                _yggdrasilPane.Visible = _viewModel.IsYggdrasilKind;

                TuiComponents.SetFieldText(_offlineInput, _viewModel.OfflineName);
                TuiComponents.SetFieldText(_yggUrlInput, _viewModel.YggdrasilBaseUrl);
                TuiComponents.SetFieldText(_yggUserInput, _viewModel.YggdrasilUserName);
                TuiComponents.SetFieldText(_yggPassInput, _viewModel.YggdrasilPassword);

                bool waiting = _viewModel.IsWaitingDeviceCode;
                _deviceCodeTitleLabel.Visible = waiting;
                _deviceCodeValueLabel.Visible = waiting;
                _deviceCodeUrlLabel.Visible = waiting;
                _copyCodeButton.Visible = waiting;
                _openVerifyButton.Visible = waiting;
                _cancelMsButton.Visible = waiting;
                _deviceCodeValueLabel.Text = _viewModel.ActiveDeviceCode == null ? string.Empty : _viewModel.ActiveDeviceCode.UserCode;
                _deviceCodeUrlLabel.Text = _viewModel.ActiveDeviceCode == null ? string.Empty : _viewModel.ActiveDeviceCode.VerificationUri;
                _microsoftStatusLabel.Text = string.IsNullOrEmpty(_viewModel.MicrosoftStatusText)
                    ? _viewModel.DeviceCodeHintLabel
                    : _viewModel.MicrosoftStatusText;

                _errorLabel.Visible = _viewModel.HasAddError;
                _errorLabel.Text = _viewModel.AddErrorText ?? string.Empty;
                _confirmButton.Enabled = _viewModel.ConfirmAddCommand.CanExecute(null);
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
                _viewModel.PropertyChanged -= OnViewModelChanged;
            }

            base.Dispose(disposing);
        }
    }
}
