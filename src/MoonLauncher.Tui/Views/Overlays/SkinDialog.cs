using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Accounts;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views.Overlays
{
    internal sealed class SkinDialog : Dialog
    {
        private readonly AccountsViewModel _viewModel;
        private readonly AccountsViewModel.AccountRow _row;
        private readonly AccountStore _accountStore;
        private readonly OfflineSkinStore _skinStore;
        private readonly OfflineAccount _offlineAccount;
        private readonly TextField _pathInput;
        private readonly Button _modelButton;
        private readonly Button _applyButton;
        private readonly Label _statusLabel;
        private bool _slim;

        public SkinDialog(AccountsViewModel viewModel, AccountsViewModel.AccountRow row, AccountStore accountStore)
        {
            _viewModel = viewModel;
            _row = row;
            _accountStore = accountStore;
            _offlineAccount = row == null ? null : row.Account as OfflineAccount;
            _skinStore = new OfflineSkinStore(AppPaths.ConfigDir);
            _slim = _offlineAccount != null && _offlineAccount.CustomSlim;

            Title = viewModel.ManageSkinLabel;
            Width = Dim.Percent(66);
            Height = 16;
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            Add(new Label
            {
                X = 1,
                Y = 0,
                Width = Dim.Fill(1),
                Text = row == null ? string.Empty : row.UserName + " (" + row.TypeLabel + ")",
                ColorScheme = TuiTheme.Dialog,
            });

            if (_offlineAccount != null)
            {
                _pathInput = TuiComponents.CreateInput();
                _pathInput.X = 1;
                _pathInput.Y = 3;
                _pathInput.Width = Dim.Fill(1);

                _modelButton = TuiComponents.CreateSecondaryButton(GetModelButtonText(), ToggleModel);
                _modelButton.X = 1;
                _modelButton.Y = 5;

                _applyButton = TuiComponents.CreatePrimaryButton(viewModel.ChangeGameSkinLabel, () => { var ignored = ApplyAsync(); });
                _applyButton.X = 1;
                _applyButton.Y = 7;

                Button clearButton = TuiComponents.CreateSecondaryButton(viewModel.ClearCustomSkinLabel, ClearSkin);
                clearButton.X = Pos.Right(_applyButton) + 2;
                clearButton.Y = 7;

                _statusLabel = new Label { X = 1, Y = 9, Width = Dim.Fill(1), Height = 2, ColorScheme = TuiTheme.Muted };
                Add(
                    new Label { X = 1, Y = 2, Width = Dim.Fill(1), Text = viewModel.PickSkinPngLabel, ColorScheme = TuiTheme.Dialog },
                    _pathInput,
                    _modelButton,
                    _applyButton,
                    clearButton,
                    _statusLabel);
            }
            else
            {
                _applyButton = TuiComponents.CreatePrimaryButton(viewModel.RefreshSkinLabel, () =>
                    TuiComponents.ExecuteCommand(viewModel.RefreshSkinCommand, _row));
                _applyButton.X = 1;
                _applyButton.Y = 5;

                _statusLabel = new Label
                {
                    X = 1,
                    Y = 2,
                    Width = Dim.Fill(1),
                    Height = 2,
                    Text = L.AccountsUi.SkinChangeUnsupported,
                    ColorScheme = TuiTheme.Muted,
                };
                Add(_statusLabel, _applyButton);
            }

            Button closeButton = TuiComponents.CreateSecondaryButton(L.Ui.CommonClose, () =>
            {
                TuiComponents.ExecuteCommand(viewModel.CloseSkinCommand);
                Application.RequestStop(this);
            });
            AddButton(closeButton);
        }

        private string GetModelButtonText()
        {
            return _viewModel.SkinModelLabel + ": " + (_slim ? L.AccountsUi.SkinModelSlim : L.AccountsUi.SkinModelClassic);
        }

        private void ToggleModel()
        {
            _slim = !_slim;
            _modelButton.Text = GetModelButtonText();
        }

        private async Task ApplyAsync()
        {
            if (_offlineAccount == null || _pathInput == null)
            {
                return;
            }

            string path = (_pathInput.Text ?? string.Empty).Trim().Trim('"');
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            _applyButton.Enabled = false;
            try
            {
                await _skinStore.ImportAsync(_offlineAccount, path, _slim, CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    if (_accountStore != null)
                    {
                        _accountStore.Save();
                    }

                    SetStatus(L.AccountsUi.SkinUpdated);
                    NotifySkinUpdated();
                });
            }
            catch (Exception ex)
            {
                RunOnUi(() => SetStatus(ex.Message));
            }
            finally
            {
                RunOnUi(() => _applyButton.Enabled = true);
            }
        }

        private void ClearSkin()
        {
            if (_offlineAccount == null)
            {
                return;
            }

            _skinStore.ClearCustomSkin(_offlineAccount);
            if (_accountStore != null)
            {
                _accountStore.Save();
            }

            SetStatus(L.AccountsUi.SkinUpdated);
            NotifySkinUpdated();
        }

        private void NotifySkinUpdated()
        {
            Action<string> handler = _viewModel.ToastRequested;
            if (handler != null)
            {
                handler(L.AccountsUi.SkinUpdated);
            }
        }

        private void SetStatus(string message)
        {
            _statusLabel.Text = message ?? string.Empty;
        }

        private static void RunOnUi(Action action)
        {
            if (Application.Initialized)
            {
                Application.Invoke(action);
            }
            else
            {
                action();
            }
        }
    }
}
