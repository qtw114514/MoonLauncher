using System;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Wpf.Services
{
    public sealed class DialogService : IDialogService
    {
        public async Task ShowMessageAsync(string title, string message)
        {
            await ShowAsync(title, message, false);
        }

        public Task<bool> ShowConfirmAsync(string title, string message)
        {
            return ShowAsync(title, message, true);
        }

        public Task<bool> ShowRetryAsync(string title, string message, string retryText)
        {
            return ShowAsync(title, message, false, retryText);
        }

        public async Task ShowCrashAsync(CrashReport report)
        {
            Window owner = Owner;
            if (owner != null)
            {
                await owner.Dispatcher.InvokeAsync(new Action(() =>
                {
                    if (owner.WindowState == WindowState.Minimized)
                    {
                        owner.WindowState = WindowState.Normal;
                    }

                    owner.Activate();
                }));
            }

            await ShowAsync(report == null ? L.Crash.Title : report.Title, CrashLogExporter.BuildReportText(report), false, crashReport: report);
        }

        private static Window Owner
        {
            get { return Application.Current == null ? null : Application.Current.MainWindow; }
        }

        private static async Task<bool> ShowAsync(string title, string message, bool confirm, string retryText = null, CrashReport crashReport = null)
        {
            Window owner = Owner;
            if (owner == null || owner.Dispatcher.HasShutdownStarted || owner.Dispatcher.HasShutdownFinished)
            {
                return false;
            }

            if (!owner.Dispatcher.CheckAccess())
            {
                return await owner.Dispatcher.InvokeAsync(() => ShowAsync(title, message, confirm, retryText, crashReport)).Task.Unwrap();
            }

            if (!owner.IsLoaded && !owner.IsVisible)
            {
                return false;
            }

            var host = owner.FindName("SystemDialogHost") as Grid;
            if (host == null)
            {
                return false;
            }

            var viewModel = owner.DataContext as MainViewModel;
            bool reducedMotion = viewModel != null && viewModel.Settings != null && viewModel.Settings.IsMotionReduced;
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var layer = new Grid { Background = Resource<Brush>(owner, "Brush.DialogScrim") };
            var dialog = new Border
            {
                Style = Resource<Style>(owner, "Overlay.DialogBase"),
                Width = 520,
                MaxHeight = Math.Max(320, owner.ActualHeight - 120),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            KeyboardNavigation.SetTabNavigation(dialog, KeyboardNavigationMode.Cycle);
            var translate = new TranslateTransform { Y = reducedMotion ? 0 : 6 };
            dialog.RenderTransform = translate;

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var head = new Grid { Style = Resource<Style>(owner, "Overlay.DialogHeader") };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titleText = new TextBlock
            {
                Style = Resource<Style>(owner, "Overlay.DialogTitle"),
                Text = title ?? string.Empty,
            };
            var close = new Button { Style = Resource<Style>(owner, "Overlay.CloseButton") };
            close.Content = Icon(owner, "Icon.Close");
            close.Click += (sender, args) => CloseDialog(host, layer, result, false);
            Grid.SetColumn(close, 1);
            head.Children.Add(titleText);
            head.Children.Add(close);

            var body = new TextBox
            {
                Style = Resource<Style>(owner, "Overlay.SelectableText"),
                Text = message ?? string.Empty,
                MaxHeight = 380,
            };
            var bodyScroll = new ScrollViewer
            {
                Content = body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(20, 14, 20, 18),
            };
            Grid.SetRow(bodyScroll, 1);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
            };

            if (confirm)
            {
                Button cancel = FooterButton(owner, L.Ui.CommonCancel, false);
                cancel.Margin = new Thickness(0);
                cancel.Click += (sender, args) => CloseDialog(host, layer, result, false);
                buttons.Children.Add(cancel);
            }
            else if (retryText != null)
            {
                Button closeButton = FooterButton(owner, L.Ui.CommonClose, false);
                closeButton.Margin = new Thickness(0);
                closeButton.Click += (sender, args) => CloseDialog(host, layer, result, false);
                buttons.Children.Add(closeButton);
            }

            string acceptText = retryText ?? (confirm ? L.Ui.CommonOk : L.Ui.CommonClose);
            Button ok = FooterButton(owner, acceptText, true);
            if (!confirm && retryText == null)
            {
                ok.Margin = new Thickness(0);
            }

            ok.Click += (sender, args) => CloseDialog(host, layer, result, true);
            buttons.Children.Add(ok);

            UIElement footer = buttons;
            if (crashReport != null)
            {
                var footerGrid = new Grid { Margin = new Thickness(20, 0, 20, 18) };
                footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var export = FooterButton(owner, L.Crash.ExportButton, false);
                export.HorizontalAlignment = HorizontalAlignment.Left;
                export.Click += async (sender, args) => await ExportCrashAsync(export, crashReport);
                footerGrid.Children.Add(export);
                Grid.SetColumn(buttons, 1);
                footerGrid.Children.Add(buttons);
                footer = footerGrid;
            }
            else
            {
                buttons.Margin = new Thickness(20, 0, 20, 18);
            }

            Grid.SetRow(footer, 2);
            root.Children.Add(head);
            root.Children.Add(bodyScroll);
            root.Children.Add(footer);
            dialog.Child = root;
            KeyEventHandler ownerPreviewKeyDown = (sender, args) =>
            {
                if (args.Key == Key.Escape
                    && host.Children.Count > 0
                    && ReferenceEquals(host.Children[host.Children.Count - 1], layer))
                {
                    args.Handled = true;
                    CloseDialog(host, layer, result, false);
                }
            };

            EventHandler ownerClosed = (sender, args) => CloseDialog(host, layer, result, false);
            owner.PreviewKeyDown += ownerPreviewKeyDown;
            owner.Closed += ownerClosed;
            layer.Children.Add(dialog);
            host.Children.Add(layer);
            host.IsHitTestVisible = true;

            try
            {
                var ignored = owner.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!reducedMotion)
                    {
                        PlayOpenAnimation(layer, dialog, translate);
                    }

                    ok.Focus();
                }), DispatcherPriority.Loaded);

                return await result.Task;
            }
            finally
            {
                owner.PreviewKeyDown -= ownerPreviewKeyDown;
                owner.Closed -= ownerClosed;
                CloseDialog(host, layer, result, false);
            }
        }

        private static async Task ExportCrashAsync(Button button, CrashReport report)
        {
            button.IsEnabled = false;
            try
            {
                string defaultName = "MoonLauncher-crash-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip";
                string path = await new FilePickerService().SaveFileAsync(defaultName);
                if (string.IsNullOrEmpty(path))
                {
                    button.IsEnabled = true;
                    return;
                }

                string launcherLog = null;
                try { launcherLog = CrashLogExporter.ReadTail(AppPaths.LogFile, 128 * 1024); } catch (Exception) { }
                await Task.Run(() => CrashLogExporter.ExportZip(path, report, launcherLog));
                button.Content = L.Crash.ExportedButton;
            }
            catch (Exception ex)
            {
                Log.Warn("export crash bundle failed: " + ex.Message);
                button.Content = L.SettingsUi.OperationFailed;
                button.IsEnabled = true;
            }
        }

        private static void PlayOpenAnimation(Grid layer, Border dialog, TranslateTransform translate)
        {
            var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
            layer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.14)));
            dialog.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.15)));
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, TimeSpan.FromSeconds(0.15)) { EasingFunction = easing });
        }

        private static void CloseDialog(Grid host, Grid layer, TaskCompletionSource<bool> result, bool value)
        {
            result.TrySetResult(value);
            if (layer != null && host.Children.Contains(layer))
            {
                host.Children.Remove(layer);
            }

            host.IsHitTestVisible = host.Children.Count > 0;
        }

        private static Button FooterButton(Window owner, string text, bool primary)
        {
            return new Button
            {
                Style = Resource<Style>(owner, primary ? "Overlay.PrimaryButton" : "Overlay.Button"),
                Content = text,
            };
        }

        private static Path Icon(Window owner, string key)
        {
            return new Path
            {
                Style = Resource<Style>(owner, key),
                Width = 13,
                Height = 13,
                Stroke = Resource<Brush>(owner, "Brush.TextTertiary"),
            };
        }

        private static T Resource<T>(Window owner, string key) where T : class
        {
            return owner.TryFindResource(key) as T;
        }
    }
}
