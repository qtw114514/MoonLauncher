using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using MoonLauncher.Tui.Themes;
using MoonLauncher.ViewModels.Ui.More;
using Terminal.Gui;

namespace MoonLauncher.Tui.Views
{
    internal sealed class MoreView : PageView
    {
        private readonly MoreViewModel _viewModel;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;

        private readonly FrameView _maintenanceCard;
        private readonly Button _crashButton;
        private readonly Button _logButton;
        private readonly Button _cacheButton;
        private readonly Button _sourcesButton;
        private readonly Label _maintenanceHintLabel;

        private readonly FrameView _widgetsCard;
        private readonly Label _widgetsDescLabel;
        private readonly Button _openWidgetsButton;

        private readonly FrameView _aboutCard;
        private readonly Label _aboutNameLabel;
        private readonly Label _aboutMetaLabel;
        private readonly Label _aboutIntroLabel;
        private readonly Button _projectHomeButton;
        private readonly Button _checkUpdateButton;
        private readonly Button _cancelUpdateButton;
        private readonly Button _applyUpdateButton;
        private readonly Button _openDataDirButton;
        private readonly Label _updateStatusLabel;

        private readonly FrameView _faqCard;
        private readonly ListView _faqList;
        private readonly TextView _faqAnswerView;

        private readonly FrameView _ackCard;
        private readonly TextView _ackTextView;

        public MoreView(MoreViewModel viewModel)
        {
            _viewModel = viewModel;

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

            _maintenanceCard = TuiComponents.CreateCard(string.Empty);
            _maintenanceCard.X = 0;
            _maintenanceCard.Y = 2;
            _maintenanceCard.Width = Dim.Percent(50);
            _maintenanceCard.Height = 7;

            _crashButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.AnalyzeCrashCommand));
            _crashButton.X = 0;
            _crashButton.Y = 0;

            _logButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ViewLauncherLogCommand));
            _logButton.X = Pos.Right(_crashButton) + 1;
            _logButton.Y = 0;

            _cacheButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.CleanCacheCommand));
            _cacheButton.X = 0;
            _cacheButton.Y = 2;

            _sourcesButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.TestSourcesCommand));
            _sourcesButton.X = Pos.Right(_cacheButton) + 1;
            _sourcesButton.Y = 2;

            _maintenanceHintLabel = new Label
            {
                X = 0,
                Y = 4,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Muted,
            };
            _maintenanceCard.Add(_crashButton, _logButton, _cacheButton, _sourcesButton, _maintenanceHintLabel);

            _widgetsCard = TuiComponents.CreateCard(string.Empty);
            _widgetsCard.X = Pos.Right(_maintenanceCard) + 1;
            _widgetsCard.Y = 2;
            _widgetsCard.Width = Dim.Fill();
            _widgetsCard.Height = 7;

            _widgetsDescLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                Height = 2,
                ColorScheme = TuiTheme.Muted,
            };
            _openWidgetsButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenWidgetsCommand));
            _openWidgetsButton.X = 0;
            _openWidgetsButton.Y = 3;
            _widgetsCard.Add(_widgetsDescLabel, _openWidgetsButton);

            _aboutCard = TuiComponents.CreateCard(string.Empty);
            _aboutCard.X = 0;
            _aboutCard.Y = Pos.Bottom(_maintenanceCard);
            _aboutCard.Width = Dim.Fill();
            _aboutCard.Height = 8;

            _aboutNameLabel = new Label { X = 0, Y = 0, Width = Dim.Fill(), ColorScheme = TuiTheme.AccentLabel };
            _aboutMetaLabel = new Label { X = 0, Y = 1, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };
            _aboutIntroLabel = new Label { X = 0, Y = 2, Width = Dim.Fill(), ColorScheme = TuiTheme.Card };

            _projectHomeButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenProjectCommand));
            _projectHomeButton.X = 0;
            _projectHomeButton.Y = 4;

            _checkUpdateButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.CheckUpdateCommand));
            _checkUpdateButton.X = Pos.Right(_projectHomeButton) + 1;
            _checkUpdateButton.Y = 4;

            _cancelUpdateButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.CancelUpdateCheckCommand));
            _cancelUpdateButton.X = Pos.Right(_checkUpdateButton) + 1;
            _cancelUpdateButton.Y = 4;

            _applyUpdateButton = TuiComponents.CreatePrimaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ApplyUpdateCommand));
            _applyUpdateButton.X = Pos.Right(_cancelUpdateButton) + 1;
            _applyUpdateButton.Y = 4;

            _openDataDirButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.OpenDataDirectoryCommand));
            _openDataDirButton.X = Pos.Right(_applyUpdateButton) + 1;
            _openDataDirButton.Y = 4;

            _updateStatusLabel = new Label { X = 0, Y = 5, Width = Dim.Fill(), ColorScheme = TuiTheme.Muted };

            _aboutCard.Add(
                _aboutNameLabel,
                _aboutMetaLabel,
                _aboutIntroLabel,
                _projectHomeButton,
                _checkUpdateButton,
                _cancelUpdateButton,
                _applyUpdateButton,
                _openDataDirButton,
                _updateStatusLabel);

            _faqCard = TuiComponents.CreateCard(string.Empty);
            _faqCard.X = 0;
            _faqCard.Y = Pos.Bottom(_aboutCard);
            _faqCard.Width = Dim.Percent(58);
            _faqCard.Height = Dim.Fill();

            _faqList = TuiComponents.CreateListView();
            _faqList.X = 0;
            _faqList.Y = 0;
            _faqList.Width = Dim.Fill();
            _faqList.Height = Dim.Percent(45);
            _faqList.SelectedItemChanged += (sender, args) => RefreshSelectedFaq(args.Item);

            _faqAnswerView = new TextView
            {
                X = 0,
                Y = Pos.Bottom(_faqList) + 1,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ReadOnly = true,
                WordWrap = true,
                ColorScheme = TuiTheme.SubtleCard,
            };
            _faqCard.Add(_faqList, _faqAnswerView);

            _ackCard = TuiComponents.CreateCard(string.Empty);
            _ackCard.X = Pos.Right(_faqCard) + 1;
            _ackCard.Y = Pos.Bottom(_aboutCard);
            _ackCard.Width = Dim.Fill();
            _ackCard.Height = Dim.Fill();

            _ackTextView = new TextView
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                Height = Dim.Fill(),
                ReadOnly = true,
                WordWrap = true,
                ColorScheme = TuiTheme.Card,
            };
            _ackCard.Add(_ackTextView);

            Add(_titleLabel, _subtitleLabel, _maintenanceCard, _widgetsCard, _aboutCard, _faqCard, _ackCard);
            Subscribe(_viewModel, OnViewModelChanged);
            RefreshAll();
        }

        private void OnViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            RefreshAll();
        }

        public override void ApplyTheme()
        {
            base.ApplyTheme();
            _titleLabel.ColorScheme = TuiTheme.AccentCanvas;
            _subtitleLabel.ColorScheme = TuiTheme.MutedCanvas;
            ApplyCardTreeTheme(_maintenanceCard);
            _maintenanceHintLabel.ColorScheme = TuiTheme.Muted;
            ApplyCardTreeTheme(_widgetsCard);
            _widgetsDescLabel.ColorScheme = TuiTheme.Muted;
            _openWidgetsButton.ColorScheme = TuiTheme.PrimaryButton;
            ApplyCardTreeTheme(_aboutCard);
            _aboutNameLabel.ColorScheme = TuiTheme.AccentLabel;
            _aboutMetaLabel.ColorScheme = TuiTheme.Muted;
            _checkUpdateButton.ColorScheme = TuiTheme.PrimaryButton;
            _applyUpdateButton.ColorScheme = TuiTheme.PrimaryButton;
            _updateStatusLabel.ColorScheme = TuiTheme.Muted;
            ApplyCardTreeTheme(_faqCard);
            _faqAnswerView.ColorScheme = TuiTheme.SubtleCard;
            ApplyCardTreeTheme(_ackCard);
            SetNeedsDraw();
        }

        public override void RefreshAll()
        {
            RunUpdating(() =>
            {
                _titleLabel.Text = TuiComponents.BulletArrow + " " + _viewModel.Title;
                _subtitleLabel.Text = _viewModel.Subtitle;

                _maintenanceCard.Title = _viewModel.MaintenanceTitle;
                _crashButton.Text = _viewModel.AnalyzeCrashButtonText;
                _logButton.Text = _viewModel.ViewLogButtonText;
                _cacheButton.Text = _viewModel.CleanCacheButtonText;
                _sourcesButton.Text = _viewModel.TestSourcesButtonText;
                _maintenanceHintLabel.Text = _viewModel.MaintenanceDescription;

                _widgetsCard.Title = _viewModel.WidgetsEntryTitle;
                _widgetsDescLabel.Text = _viewModel.WidgetsEntryDescription;
                _openWidgetsButton.Text = _viewModel.WidgetsEntryButtonText;

                _aboutCard.Title = _viewModel.AboutSectionTitle;
                _aboutNameLabel.Text = TuiComponents.BrandGlyph + " " + _viewModel.AboutName;
                _aboutMetaLabel.Text = _viewModel.AboutMeta;
                _aboutIntroLabel.Text = _viewModel.AboutIntro;
                _projectHomeButton.Text = _viewModel.ProjectHomeButtonText;
                _checkUpdateButton.Text = _viewModel.CheckUpdateButtonText;
                _checkUpdateButton.Enabled = !_viewModel.IsCheckingUpdate;
                _cancelUpdateButton.Visible = _viewModel.IsCheckingUpdate;
                _cancelUpdateButton.Text = _viewModel.CancelUpdateCheckText;
                _applyUpdateButton.Visible = _viewModel.HasAvailableUpdate;
                _applyUpdateButton.Text = _viewModel.ApplyUpdateButtonText;
                _openDataDirButton.Text = _viewModel.OpenDataDirectoryButtonText;
                _updateStatusLabel.Text = _viewModel.UpdateStatusText ?? string.Empty;

                _faqCard.Title = _viewModel.FaqTitle;
                var faqRows = new List<string>();
                if (_viewModel.FaqItems != null)
                {
                    for (int i = 0; i < _viewModel.FaqItems.Count; i++)
                    {
                        faqRows.Add(TuiComponents.BulletArrow + " " + _viewModel.FaqItems[i].Question);
                    }
                }

                TuiComponents.SetListItems(_faqList, faqRows, _faqList.SelectedItem);
                RefreshSelectedFaq(_faqList.SelectedItem);

                _ackCard.Title = _viewModel.AcknowledgementsTitle;
                var ack = new StringBuilder();
                if (!string.IsNullOrEmpty(_viewModel.AcknowledgementsProjects))
                {
                    ack.AppendLine(_viewModel.AcknowledgementsProjects);
                }

                if (!string.IsNullOrEmpty(_viewModel.LegalText))
                {
                    ack.AppendLine();
                    ack.Append(_viewModel.LegalText);
                }

                _ackTextView.Text = ack.ToString().Trim();
            });
        }

        private void RefreshSelectedFaq(int index)
        {
            if (_viewModel.FaqItems != null && index >= 0 && index < _viewModel.FaqItems.Count)
            {
                _faqAnswerView.Text = _viewModel.FaqItems[index].Answer ?? string.Empty;
            }
            else
            {
                _faqAnswerView.Text = string.Empty;
            }
        }
    }
}
