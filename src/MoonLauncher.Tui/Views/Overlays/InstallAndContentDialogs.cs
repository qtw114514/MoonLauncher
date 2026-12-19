using System;
using System.Collections.Generic;
using System.ComponentModel;
using MoonLauncher.Core.Content;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views.Overlays
{
    internal sealed class InstallVersionDialog : Dialog
    {
        private readonly VersionsViewModel _viewModel;
        private readonly Label _summaryLabel;
        private readonly TextField _versionNameInput;
        private readonly Label _targetLabel;
        private readonly LoaderSelectionPanel _loaderPanel;
        private bool _updating;

        public InstallVersionDialog(VersionsViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.InstallDialogTitle;
            Width = Dim.Percent(86);
            Height = Dim.Percent(80);
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            FrameView leftPane = TuiComponents.CreateSubtleCard(viewModel.InstallDialogSummaryLabel);
            leftPane.X = 1;
            leftPane.Y = 1;
            leftPane.Width = 30;
            leftPane.Height = Dim.Fill(2);

            _summaryLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                Height = 3,
                ColorScheme = TuiTheme.AccentLabel,
            };
            var nameTitle = new Label
            {
                X = 0,
                Y = 4,
                Width = Dim.Fill(),
                Text = viewModel.InstallDialogVersionNameLabel,
                ColorScheme = TuiTheme.SubtleCard,
            };
            _versionNameInput = TuiComponents.CreateInput();
            _versionNameInput.X = 0;
            _versionNameInput.Y = 5;
            _versionNameInput.Width = Dim.Fill();
            _versionNameInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.InstallDialogVersionName = _versionNameInput.Text ?? string.Empty;
                }
            };
            var targetTitle = new Label
            {
                X = 0,
                Y = 7,
                Width = Dim.Fill(),
                Text = viewModel.InstallDialogTargetLabel,
                ColorScheme = TuiTheme.SubtleCard,
            };
            _targetLabel = new Label
            {
                X = 0,
                Y = 8,
                Width = Dim.Fill(),
                Height = 3,
                ColorScheme = TuiTheme.Muted,
            };
            leftPane.Add(_summaryLabel, nameTitle, _versionNameInput, targetTitle, _targetLabel);

            _loaderPanel = new LoaderSelectionPanel(viewModel.LoaderSelection);
            _loaderPanel.X = Pos.Right(leftPane) + 1;
            _loaderPanel.Y = 1;
            _loaderPanel.Width = Dim.Fill(1);
            _loaderPanel.Height = Dim.Fill(2);

            Add(leftPane, _loaderPanel);

            Button cancelBtn = TuiComponents.CreateSecondaryButton(viewModel.InstallDialogCancelLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseInstallDialogCommand);
                Application.RequestStop(this);
            });
            Button startBtn = TuiComponents.CreatePrimaryButton(viewModel.InstallDialogStartLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.StartInstallCommand));
            AddButton(cancelBtn);
            AddButton(startBtn);

            _viewModel.PropertyChanged += OnViewModelChanged;
            _viewModel.LoaderSelection.PropertyChanged += OnViewModelChanged;
            Refresh();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsInstallDialogOpen" && !_viewModel.IsInstallDialogOpen)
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
                Title = _viewModel.InstallDialogTitle;
                _summaryLabel.Text = _viewModel.LoaderSelection.SelectionSummary;
                TuiComponents.SetFieldText(_versionNameInput, _viewModel.InstallDialogVersionName);
                _targetLabel.Text = _viewModel.InstallDialogTarget;
                _loaderPanel.Refresh();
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
                _viewModel.LoaderSelection.PropertyChanged -= OnViewModelChanged;
            }

            base.Dispose(disposing);
        }
    }

    internal sealed class ImportModpackDialog : Dialog
    {
        private readonly ContentViewModel _viewModel;
        private readonly TextField _pathInput;
        private readonly Label _errorLabel;
        private readonly CheckBox _updateCheck;
        private bool _updating;

        public ImportModpackDialog(ContentViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.ImportDialogTitle;
            Width = Dim.Percent(68);
            Height = 14;
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            var pathLabel = new Label
            {
                X = 1,
                Y = 1,
                Width = Dim.Fill(1),
                Text = viewModel.ImportPathLabel,
                ColorScheme = TuiTheme.Dialog,
            };
            _pathInput = TuiComponents.CreateInput(viewModel.ImportPathPlaceholder);
            _pathInput.X = 1;
            _pathInput.Y = 2;
            _pathInput.Width = Dim.Fill(15);
            _pathInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.ImportPackPath = _pathInput.Text ?? string.Empty;
                }
            };

            Button browseBtn = TuiComponents.CreateSecondaryButton(viewModel.ImportBrowseLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.BrowseImportPathCommand));
            browseBtn.X = Pos.AnchorEnd(13);
            browseBtn.Y = 2;

            _errorLabel = new Label
            {
                X = 1,
                Y = 4,
                Width = Dim.Fill(1),
                Text = viewModel.ImportPathRequired,
                ColorScheme = TuiTheme.DangerLabel,
            };

            var hintLabel = new Label
            {
                X = 1,
                Y = 5,
                Width = Dim.Fill(1),
                Text = viewModel.ImportPathHint,
                ColorScheme = TuiTheme.Muted,
            };

            _updateCheck = new CheckBox
            {
                X = 1,
                Y = 7,
                Text = viewModel.UpdateModpackLabel,
                ColorScheme = TuiTheme.Dialog,
            };
            _updateCheck.CheckedStateChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.ImportIntoSelectedInstance = _updateCheck.CheckedState == CheckState.Checked;
                }
            };

            Add(pathLabel, _pathInput, browseBtn, _errorLabel, hintLabel, _updateCheck);

            Button cancelBtn = TuiComponents.CreateSecondaryButton(viewModel.ImportCancelLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseImportDialogCommand);
                Application.RequestStop(this);
            });
            Button confirmBtn = TuiComponents.CreatePrimaryButton(viewModel.ImportConfirmLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.ConfirmImportCommand));
            AddButton(cancelBtn);
            AddButton(confirmBtn);

            _viewModel.PropertyChanged += OnViewModelChanged;
            Refresh();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsImportDialogOpen" && !_viewModel.IsImportDialogOpen)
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
                TuiComponents.SetFieldText(_pathInput, _viewModel.ImportPackPath);
                _errorLabel.Visible = _viewModel.HasImportPathError;
                _updateCheck.Enabled = _viewModel.CanImportIntoSelectedInstance;
                TuiComponents.SetCheckState(_updateCheck, _viewModel.ImportIntoSelectedInstance);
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

    internal sealed class LocalContentDialog : Dialog
    {
        private readonly ContentViewModel _viewModel;
        private readonly ListView _itemsList;
        private readonly Label _emptyLabel;
        private readonly Button _toggleButton;
        private readonly Button _deleteButton;
        private readonly List<LocalModItem> _displayed = new List<LocalModItem>();

        public LocalContentDialog(ContentViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.LocalDialogTitle;
            Width = Dim.Percent(74);
            Height = Dim.Percent(68);
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            var hintLabel = new Label
            {
                X = 1,
                Y = 1,
                Width = Dim.Fill(1),
                Text = viewModel.LocalHintLabel,
                ColorScheme = TuiTheme.Muted,
            };

            _itemsList = TuiComponents.CreateListView();
            _itemsList.X = 1;
            _itemsList.Y = 2;
            _itemsList.Width = Dim.Fill(1);
            _itemsList.Height = Dim.Fill(4);
            _itemsList.OpenSelectedItem += (sender, args) => ToggleSelected();

            _emptyLabel = new Label
            {
                X = Pos.Center(),
                Y = Pos.Center(),
                Text = viewModel.LocalEmptyLabel,
                ColorScheme = TuiTheme.Muted,
            };

            _toggleButton = TuiComponents.CreatePrimaryButton(viewModel.EnableLabel + "/" + viewModel.DisableLabel, ToggleSelected);
            _toggleButton.X = 1;
            _toggleButton.Y = Pos.AnchorEnd(2);

            _deleteButton = TuiComponents.CreateDangerButton(viewModel.DeleteLabel, () =>
            {
                int idx = _itemsList.SelectedItem;
                if (idx >= 0 && idx < _displayed.Count)
                {
                    TuiComponents.ExecuteCommand(_viewModel.DeleteLocalCommand, _displayed[idx]);
                }
            });
            _deleteButton.X = Pos.Right(_toggleButton) + 1;
            _deleteButton.Y = Pos.AnchorEnd(2);

            Add(hintLabel, _itemsList, _emptyLabel, _toggleButton, _deleteButton);

            Button refreshBtn = TuiComponents.CreateSecondaryButton(viewModel.LocalRefreshLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.RefreshLocalCommand));
            Button closeBtn = TuiComponents.CreatePrimaryButton(viewModel.LocalCloseLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseLocalDialogCommand);
                Application.RequestStop(this);
            });
            AddButton(refreshBtn);
            AddButton(closeBtn);

            _viewModel.PropertyChanged += OnViewModelChanged;
            Refresh();
        }

        private void ToggleSelected()
        {
            int idx = _itemsList.SelectedItem;
            if (idx >= 0 && idx < _displayed.Count)
            {
                TuiComponents.ExecuteCommand(_viewModel.ToggleLocalCommand, _displayed[idx]);
            }
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsLocalDialogOpen" && !_viewModel.IsLocalDialogOpen)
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
            if (_viewModel.LocalItems != null)
            {
                for (int i = 0; i < _viewModel.LocalItems.Count; i++)
                {
                    LocalModItem item = _viewModel.LocalItems[i];
                    _displayed.Add(item);
                    string mark = item.Enabled ? TuiComponents.CheckGlyph : TuiComponents.CrossGlyph;
                    string ver = string.IsNullOrEmpty(item.Version) ? string.Empty : " (" + item.Version + ")";
                    rows.Add("[" + mark + "] " + item.DisplayName + ver + TuiComponents.SeparatorDot + item.FileName);
                }
            }

            bool hasItems = rows.Count > 0;
            _itemsList.Visible = hasItems;
            _emptyLabel.Visible = !hasItems;
            _toggleButton.Enabled = hasItems;
            _deleteButton.Enabled = hasItems;
            TuiComponents.SetListItems(_itemsList, rows, _itemsList.SelectedItem);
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

    internal sealed class InstanceDialog : Dialog
    {
        private readonly HomeViewModel _viewModel;
        private readonly Label _nameLabel;
        private readonly Label _metaLabel;
        private readonly Label _pathLabel;

        public InstanceDialog(HomeViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.InstanceDialogTitle;
            Width = Dim.Percent(62);
            Height = 13;
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            _nameLabel = new Label { X = 1, Y = 1, Width = Dim.Fill(1), ColorScheme = TuiTheme.AccentLabel };
            _metaLabel = new Label { X = 1, Y = 2, Width = Dim.Fill(1), ColorScheme = TuiTheme.Muted };
            _pathLabel = new Label { X = 1, Y = 4, Width = Dim.Fill(1), Height = 2, ColorScheme = TuiTheme.SubtleCard };

            Add(_nameLabel, _metaLabel, _pathLabel);

            Button openFolderBtn = TuiComponents.CreateSecondaryButton(viewModel.InstanceOpenFolderLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenInstanceFolderCommand));
            Button settingsBtn = TuiComponents.CreateSecondaryButton(viewModel.InstanceLaunchSettingsLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.OpenInstanceLaunchSettingsCommand);
                Application.RequestStop(this);
            });
            Button deleteBtn = TuiComponents.CreateDangerButton(viewModel.InstanceDeleteLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.DeleteInstanceCommand));
            Button closeBtn = TuiComponents.CreatePrimaryButton(viewModel.InstanceCloseLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseInstanceDialogCommand);
                Application.RequestStop(this);
            });
            AddButton(openFolderBtn);
            AddButton(settingsBtn);
            AddButton(deleteBtn);
            AddButton(closeBtn);

            _viewModel.PropertyChanged += OnViewModelChanged;
            Refresh();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsInstanceDialogOpen" && !_viewModel.IsInstanceDialogOpen)
            {
                Application.RequestStop(this);
                return;
            }

            Refresh();
        }

        private void Refresh()
        {
            _nameLabel.Text = TuiComponents.ActiveDot + " " + _viewModel.InstanceName;
            _metaLabel.Text = _viewModel.InstanceLoaderText + TuiComponents.SeparatorDot + _viewModel.InstanceStateText;
            _pathLabel.Text = _viewModel.InstancePath;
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
