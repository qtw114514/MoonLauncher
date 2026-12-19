using System;
using System.Collections.Generic;
using System.ComponentModel;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Maintenance;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui.More;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views.Overlays
{
    internal sealed class LauncherLogDialog : Dialog
    {
        private readonly MoreViewModel _viewModel;
        private readonly TextView _logView;

        public LauncherLogDialog(MoreViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.LogDialogTitle;
            Width = Dim.Percent(84);
            Height = Dim.Percent(78);
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            _logView = new TextView
            {
                X = 1,
                Y = 1,
                Width = Dim.Fill(1),
                Height = Dim.Fill(2),
                ReadOnly = true,
                WordWrap = false,
                ColorScheme = TuiTheme.Log,
                Text = viewModel.LauncherLogText ?? string.Empty,
            };
            Add(_logView);

            Button copyBtn = TuiComponents.CreateSecondaryButton(viewModel.CopyDiagnosticsLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.CopyLogCommand));
            Button closeBtn = TuiComponents.CreatePrimaryButton(viewModel.DialogCloseLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseLogDialogCommand);
                Application.RequestStop(this);
            });
            AddButton(copyBtn);
            AddButton(closeBtn);

            _viewModel.PropertyChanged += OnViewModelChanged;
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsLogDialogOpen" && !_viewModel.IsLogDialogOpen)
            {
                Application.RequestStop(this);
                return;
            }

            if (args.PropertyName == "LauncherLogText")
            {
                _logView.Text = _viewModel.LauncherLogText ?? string.Empty;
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

    internal sealed class CrashAnalyzerDialog : Dialog
    {
        private readonly MoreViewModel _viewModel;
        private readonly ListView _reportsList;
        private readonly Label _noteLabel;
        private readonly Label _adviceLabel;
        private bool _updating;

        public CrashAnalyzerDialog(MoreViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.CrashDialogTitle;
            Width = Dim.Percent(70);
            Height = 18;
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            var selectLabel = new Label
            {
                X = 1,
                Y = 1,
                Width = Dim.Fill(1),
                Text = viewModel.CrashSelectLabel,
                ColorScheme = TuiTheme.Dialog,
            };

            _reportsList = TuiComponents.CreateListView();
            _reportsList.X = 1;
            _reportsList.Y = 2;
            _reportsList.Width = Dim.Fill(1);
            _reportsList.Height = 6;
            _reportsList.SelectedItemChanged += (sender, args) =>
            {
                if (!_updating && args.Item >= 0 && args.Item < _viewModel.CrashReports.Count)
                {
                    _viewModel.SelectedCrashReport = _viewModel.CrashReports[args.Item];
                }
            };

            _noteLabel = new Label { X = 1, Y = 9, Width = Dim.Fill(1), ColorScheme = TuiTheme.Muted };
            _adviceLabel = new Label { X = 1, Y = 11, Width = Dim.Fill(1), Height = 2, ColorScheme = TuiTheme.SubtleCard };

            Add(selectLabel, _reportsList, _noteLabel, _adviceLabel);

            Button pickBtn = TuiComponents.CreateSecondaryButton(viewModel.CrashPickLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.PickCrashFileCommand));
            Button confirmBtn = TuiComponents.CreatePrimaryButton(viewModel.CrashDoneLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.ConfirmCrashAnalysisCommand));
            Button closeBtn = TuiComponents.CreateSecondaryButton(L.Ui.CommonClose, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseCrashDialogCommand);
                Application.RequestStop(this);
            });
            AddButton(pickBtn);
            AddButton(closeBtn);
            AddButton(confirmBtn);

            _viewModel.PropertyChanged += OnViewModelChanged;
            Refresh();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsCrashDialogOpen" && !_viewModel.IsCrashDialogOpen)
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
                var rows = new List<string>();
                int selectedIdx = 0;
                for (int i = 0; i < _viewModel.CrashReports.Count; i++)
                {
                    MoreViewModel.CrashReportOption report = _viewModel.CrashReports[i];
                    rows.Add(report.FileName);
                    if (ReferenceEquals(report, _viewModel.SelectedCrashReport))
                    {
                        selectedIdx = i;
                    }
                }

                TuiComponents.SetListItems(_reportsList, rows, selectedIdx);
                _noteLabel.Text = _viewModel.CrashNoteText;
                _adviceLabel.Text = _viewModel.CrashAdviceTitle + " [" + _viewModel.CrashAdviceTag + "]\n" + _viewModel.CrashAdviceText;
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

    internal sealed class SourcesCheckDialog : Dialog
    {
        private readonly MoreViewModel _viewModel;
        private readonly ListView _sourcesList;

        public SourcesCheckDialog(MoreViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.SourcesDialogTitle;
            Width = Dim.Percent(62);
            Height = 16;
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            _sourcesList = TuiComponents.CreateListView();
            _sourcesList.X = 1;
            _sourcesList.Y = 1;
            _sourcesList.Width = Dim.Fill(1);
            _sourcesList.Height = Dim.Fill(2);
            Add(_sourcesList);

            Button closeBtn = TuiComponents.CreatePrimaryButton(viewModel.DialogCloseLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseSourcesDialogCommand);
                Application.RequestStop(this);
            });
            AddButton(closeBtn);

            _viewModel.PropertyChanged += OnViewModelChanged;
            Refresh();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsSourcesDialogOpen" && !_viewModel.IsSourcesDialogOpen)
            {
                Application.RequestStop(this);
                return;
            }

            Refresh();
        }

        private void Refresh()
        {
            var rows = new List<string>();
            if (_viewModel.SourceResults != null)
            {
                for (int i = 0; i < _viewModel.SourceResults.Count; i++)
                {
                    SourceConnectivityResult item = _viewModel.SourceResults[i];
                    string mark = item.IsReachable ? TuiComponents.CheckGlyph : TuiComponents.CrossGlyph;
                    string status = item.IsReachable
                        ? L.More.SourceReachable + TuiComponents.SeparatorDot + item.LatencyMilliseconds + " ms"
                        : L.More.SourceUnreachable;
                    rows.Add("[" + mark + "] " + item.SourceName + TuiComponents.SeparatorDot + status);
                }
            }

            TuiComponents.SetListItems(_sourcesList, rows, 0);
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

    internal sealed class AddMirrorDialog : Dialog
    {
        private readonly SettingsViewModel _viewModel;
        private readonly TextField _nameInput;
        private readonly TextField _urlInput;
        private readonly Label _errorLabel;
        private bool _updating;

        public AddMirrorDialog(SettingsViewModel viewModel)
        {
            _viewModel = viewModel;
            Title = viewModel.MirrorDialogTitle;
            Width = Dim.Percent(62);
            Height = 15;
            BorderStyle = LineStyle.Rounded;
            ColorScheme = TuiTheme.Dialog;

            var nameLabel = new Label { X = 1, Y = 1, Width = Dim.Fill(1), Text = viewModel.MirrorNameLabelText, ColorScheme = TuiTheme.Dialog };
            _nameInput = TuiComponents.CreateInput(viewModel.MirrorNamePlaceholderText);
            _nameInput.X = 1;
            _nameInput.Y = 2;
            _nameInput.Width = Dim.Fill(1);
            _nameInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.MirrorName = _nameInput.Text ?? string.Empty;
                }
            };

            var urlLabel = new Label { X = 1, Y = 4, Width = Dim.Fill(1), Text = viewModel.MirrorUrlLabelText, ColorScheme = TuiTheme.Dialog };
            _urlInput = TuiComponents.CreateInput(viewModel.MirrorUrlPlaceholderText);
            _urlInput.X = 1;
            _urlInput.Y = 5;
            _urlInput.Width = Dim.Fill(1);
            _urlInput.TextChanged += (sender, args) =>
            {
                if (!_updating)
                {
                    _viewModel.MirrorUrl = _urlInput.Text ?? string.Empty;
                }
            };

            _errorLabel = new Label { X = 1, Y = 7, Width = Dim.Fill(1), ColorScheme = TuiTheme.DangerLabel };
            var noteLabel = new Label { X = 1, Y = 8, Width = Dim.Fill(1), Text = viewModel.MirrorNoteText, ColorScheme = TuiTheme.Muted };

            Add(nameLabel, _nameInput, urlLabel, _urlInput, _errorLabel, noteLabel);

            Button cancelBtn = TuiComponents.CreateSecondaryButton(viewModel.MirrorCancelLabel, () =>
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseMirrorDialogCommand);
                Application.RequestStop(this);
            });
            Button confirmBtn = TuiComponents.CreatePrimaryButton(viewModel.MirrorAddLabel, () =>
                TuiComponents.ExecuteCommand(_viewModel.ConfirmMirrorCommand));
            AddButton(cancelBtn);
            AddButton(confirmBtn);

            _viewModel.PropertyChanged += OnViewModelChanged;
            Refresh();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsMirrorDialogOpen" && !_viewModel.IsMirrorDialogOpen)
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
                TuiComponents.SetFieldText(_nameInput, _viewModel.MirrorName);
                TuiComponents.SetFieldText(_urlInput, _viewModel.MirrorUrl);
                _errorLabel.Visible = _viewModel.HasMirrorUrlError;
                _errorLabel.Text = _viewModel.MirrorErrorText ?? string.Empty;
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
