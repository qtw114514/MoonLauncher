using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using System;
using Avalonia.Animation;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.Animation.Easings;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Styling;
using Avalonia.Layout;
using Avalonia.Media;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class DialogService : IDialogService
    {
        public Task ShowMessageAsync(string title, string message)
        {
            return ShowAsync(title, message, false);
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
            // 启动游戏后启动器常被最小化，弹崩溃报告前必须还原激活，否则玩家看不到
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                Window owner = App.MainWindow;
                if (owner == null)
                {
                    return;
                }

                if (owner.WindowState == WindowState.Minimized)
                {
                    owner.WindowState = WindowState.Normal;
                }

                owner.Activate();
            });

            var text = new StringBuilder();
            if (report != null)
            {
                for (int i = 0; i < report.Causes.Count; i++)
                {
                    CrashCause cause = report.Causes[i];
                    text.AppendLine("• " + cause.Message);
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
                        text.AppendLine("• " + report.Suggestions[i]);
                    }
                }
            }

            await ShowAsync(report == null ? L.Crash.Title : report.Title, text.ToString(), false);
        }

        private static async Task<bool> ShowAsync(string title, string message, bool confirm, string retryText = null)
        {
            Window owner = App.MainWindow;
            if (owner == null)
            {
                return false;
            }

            if (!Dispatcher.UIThread.CheckAccess())
            {
                var marshaled = new TaskCompletionSource<bool>();
                Dispatcher.UIThread.Post(async () =>
                {
                    try
                    {
                        marshaled.TrySetResult(await ShowAsync(title, message, confirm, retryText));
                    }
                    catch (Exception ex)
                    {
                        marshaled.TrySetException(ex);
                    }
                });
                return await marshaled.Task;
            }

            Grid host = owner.FindControl<Grid>("SystemDialogHost");
            if (host == null)
            {
                return false;
            }

            var result = new TaskCompletionSource<bool>();
            var dialog = new Border
            {
                Classes = { "dl-dialog" },
                Width = 560,
                MaxHeight = Math.Max(320, owner.Bounds.Height - 120),
                Background = Brush("Brush.DrawerBackground"),
                BorderBrush = Brush("Brush.ToastBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                BoxShadow = Shadows("Shadow.Dialog"),
                ClipToBounds = true,
            };

            var translate = new TranslateTransform();
            Grid layer = null;
            var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };

            var head = new Grid
            {
                Margin = new Thickness(20, 18, 20, 0),
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            };
            var titleText = new TextBlock
            {
                Text = title ?? string.Empty,
                FontSize = 16.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush("Brush.DlTitle"),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var close = new Button
            {
                Classes = { "dl-x" },
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            };
            close.Content = new Path
            {
                Data = Geometry("Icon.Close"),
                Stretch = Stretch.Uniform,
                Fill = Brushes.Transparent,
                Stroke = Brush("Brush.TextFaint"),
                StrokeThickness = 1.8,
                StrokeLineCap = PenLineCap.Round,
                Width = 13,
                Height = 13,
            };
            close.Click += (sender, args) => CloseDialog(host, layer, dialog, translate, result, false);
            Grid.SetColumn(close, 1);
            head.Children.Add(titleText);
            head.Children.Add(close);

            var body = new SelectableTextBlock
            {
                Text = message ?? string.Empty,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                LineHeight = 21,
                Foreground = Brush("Brush.TextSecondary"),
            };
            body.MaxHeight = 380;
            var bodyScroll = new Border
            {
                Child = body,
                Padding = new Thickness(20, 16, 20, 20),
            };
            Grid.SetRow(bodyScroll, 1);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Margin = new Thickness(20, 0, 20, 20),
            };
            Grid.SetRow(buttons, 2);

            if (confirm)
            {
                Button cancel = FooterButton(L.Ui.CommonCancel, false);
                cancel.Click += (sender, args) => CloseDialog(host, layer, dialog, translate, result, false);
                buttons.Children.Add(cancel);
            }
            else if (retryText != null)
            {
                Button closeButton = FooterButton(L.Ui.CommonClose, false);
                closeButton.Click += (sender, args) => CloseDialog(host, layer, dialog, translate, result, false);
                buttons.Children.Add(closeButton);
            }

            // 重试模式：关闭返回 false，重试按钮返回 true
            Button ok = FooterButton(retryText != null ? retryText : (confirm ? L.Ui.CommonOk : L.Ui.CommonClose), true);
            ok.Click += (sender, args) => CloseDialog(host, layer, dialog, translate, result, true);
            buttons.Children.Add(ok);

            root.Children.Add(head);
            root.Children.Add(bodyScroll);
            root.Children.Add(buttons);
            dialog.Child = root;
            layer = new Grid
            {
                Background = Brush("Brush.DialogScrim"),
                Children = { dialog },
            };
            dialog.HorizontalAlignment = HorizontalAlignment.Center;
            dialog.VerticalAlignment = VerticalAlignment.Center;
            dialog.RenderTransform = translate;
            dialog.Opacity = 0;
            dialog.KeyDown += (sender, args) =>
            {
                if (args.Key == Key.Escape)
                {
                    args.Handled = true;
                    CloseDialog(host, layer, dialog, translate, result, false);
                }
            };

            EventHandler ownerClosed = (sender, args) => CloseDialog(host, layer, dialog, translate, result, false);
            owner.Closed += ownerClosed;
            host.Children.Add(layer);
            host.IsHitTestVisible = true;

            Dispatcher.UIThread.Post(() =>
            {
                PlayOpenAnimation(layer, dialog, translate);
                ok.Focus();
            }, DispatcherPriority.Loaded);

            bool value = await result.Task;
            owner.Closed -= ownerClosed;
            return value;
        }

        private static async void PlayOpenAnimation(Grid layer, Border dialog, TranslateTransform translate)
        {
            var easing = new SplineEasing(0.32, 0.94, 0.36, 1);
            layer.Opacity = 0;
            var scrimFade = new Animation
            {
                Duration = TimeSpan.FromSeconds(0.2),
                Easing = easing,
                FillMode = FillMode.Forward,
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(Visual.OpacityProperty, 0.0) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(Visual.OpacityProperty, 1.0) } },
                },
            };
            var fade = new Animation
            {
                Duration = TimeSpan.FromSeconds(0.22),
                Easing = easing,
                FillMode = FillMode.Forward,
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(Visual.OpacityProperty, 0.0) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(Visual.OpacityProperty, 1.0) } },
                },
            };
            translate.Transitions = new Transitions
            {
                new DoubleTransition { Property = TranslateTransform.YProperty, Duration = TimeSpan.FromSeconds(0.26), Easing = easing },
            };
            translate.Y = 10;
            translate.Y = 0;
            try
            {
                await Task.WhenAll(scrimFade.RunAsync(layer), fade.RunAsync(dialog));
            }
            catch (Exception)
            {
            }
        }

        private static void CloseDialog(Grid host, Grid layer, Border dialog, TranslateTransform translate,
            TaskCompletionSource<bool> result, bool value)
        {
            result.TrySetResult(value);
            if (layer == null && dialog != null)
            {
                layer = dialog.Parent as Grid;
            }

            if (layer != null && host.Children.Contains(layer))
            {
                host.Children.Remove(layer);
            }

            host.IsHitTestVisible = host.Children.Count > 0;
        }

        private static Button FooterButton(string text, bool primary)
        {
            var button = new Button
            {
                Content = text,
                Height = 36,
                MinHeight = 0,
                Padding = new Thickness(16, 0, 16, 0),
                CornerRadius = new CornerRadius(9),
                FontSize = 12,
                FontWeight = FontWeight.Medium,
            };
            if (primary)
            {
                button.Classes.Add("dl-btn");
                button.Classes.Add("dl-btn-primary");
            }
            else
            {
                button.Classes.Add("dl-btn");
            }

            return button;
        }

        private static IBrush Brush(string key)
        {
            object value;
            Application app = Application.Current;
            if (app != null && app.Resources.TryGetResource(key, app.ActualThemeVariant, out value) && value is IBrush brush)
            {
                return brush;
            }

            return Brushes.Transparent;
        }

        private static Geometry Geometry(string key)
        {
            object value;
            Application app = Application.Current;
            if (app != null && app.Resources.TryGetResource(key, app.ActualThemeVariant, out value) && value is Geometry geometry)
            {
                return geometry;
            }

            return null;
        }

        private static BoxShadows Shadows(string key)
        {
            object value;
            Application app = Application.Current;
            if (app != null && app.Resources.TryGetResource(key, app.ActualThemeVariant, out value) && value is BoxShadows shadows)
            {
                return shadows;
            }

            return default(BoxShadows);
        }
    }
}
