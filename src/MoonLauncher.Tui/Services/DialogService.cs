using System;
using System.Text;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.Tui.Themes;
using Terminal.Gui;

namespace MoonLauncher.Tui.Services
{
    public sealed class DialogService : IDialogService
    {
        private readonly IUiDispatcher _dispatcher;

        public DialogService(IUiDispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        public Task ShowMessageAsync(string title, string message)
        {
            return ShowAsync(title, message, false, null);
        }

        public Task<bool> ShowConfirmAsync(string title, string message)
        {
            return ShowAsync(title, message, true, null);
        }

        public Task<bool> ShowRetryAsync(string title, string message, string retryText)
        {
            return ShowAsync(title, message, false, retryText);
        }

        public Task ShowCrashAsync(CrashReport report)
        {
            var text = new StringBuilder();
            if (report != null)
            {
                for (int i = 0; i < report.Causes.Count; i++)
                {
                    CrashCause cause = report.Causes[i];
                    text.AppendLine(TuiComponents.ActiveDot + " " + cause.Message);
                    if (!string.IsNullOrEmpty(cause.Details))
                    {
                        text.AppendLine("  " + cause.Details);
                    }
                }

                if (report.Suggestions.Count > 0)
                {
                    text.AppendLine();
                    for (int i = 0; i < report.Suggestions.Count; i++)
                    {
                        text.AppendLine(TuiComponents.BulletArrow + " " + report.Suggestions[i]);
                    }
                }
            }

            string title = report == null ? L.Crash.Title : report.Title;
            return ShowAsync(title, text.ToString(), false, null);
        }

        private Task<bool> ShowAsync(string title, string message, bool confirm, string retryText)
        {
            var completion = new TaskCompletionSource<bool>();
            _dispatcher.Post(() =>
            {
                try
                {
                    bool confirmed = RunDialog(title, message, confirm, retryText);
                    completion.TrySetResult(confirmed);
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                }
            });
            return completion.Task;
        }

        private static bool RunDialog(string title, string message, bool confirm, string retryText)
        {
            bool accepted = false;
            var dialog = new Dialog
            {
                Title = title ?? string.Empty,
                Width = Dim.Percent(72),
                Height = Dim.Percent(58),
                BorderStyle = LineStyle.Rounded,
                ColorScheme = TuiTheme.Dialog,
            };

            var body = new TextView
            {
                X = 1,
                Y = 1,
                Width = Dim.Fill(1),
                Height = Dim.Fill(2),
                ReadOnly = true,
                WordWrap = true,
                Text = message ?? string.Empty,
                ColorScheme = TuiTheme.Card,
            };
            dialog.Add(body);

            if (confirm)
            {
                Button cancel = TuiComponents.CreateSecondaryButton(L.Ui.CommonCancel, () =>
                {
                    accepted = false;
                    Application.RequestStop(dialog);
                });
                Button ok = TuiComponents.CreatePrimaryButton(L.Ui.CommonOk, () =>
                {
                    accepted = true;
                    Application.RequestStop(dialog);
                });
                ok.IsDefault = true;
                dialog.AddButton(cancel);
                dialog.AddButton(ok);
            }
            else if (!string.IsNullOrEmpty(retryText))
            {
                Button close = TuiComponents.CreateSecondaryButton(L.Ui.CommonClose, () =>
                {
                    accepted = false;
                    Application.RequestStop(dialog);
                });
                Button retry = TuiComponents.CreatePrimaryButton(retryText, () =>
                {
                    accepted = true;
                    Application.RequestStop(dialog);
                });
                retry.IsDefault = true;
                dialog.AddButton(close);
                dialog.AddButton(retry);
            }
            else
            {
                Button close = TuiComponents.CreatePrimaryButton(L.Ui.CommonClose, () =>
                {
                    accepted = true;
                    Application.RequestStop(dialog);
                });
                close.IsDefault = true;
                dialog.AddButton(close);
            }

            Application.Run(dialog);
            dialog.Dispose();
            return accepted;
        }
    }
}
