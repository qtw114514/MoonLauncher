using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using MoonLauncher.Avalonia.Services.Motion;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class DialogService : IDialogService
    {
        private static readonly ConditionalWeakTable<Grid, DialogMotionState> MotionStates =
            new ConditionalWeakTable<Grid, DialogMotionState>();

        private sealed class DialogMotionState
        {
            public readonly CancellationTokenSource OpenCancellation = new CancellationTokenSource();
            public bool Closing;
        }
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

            await ShowAsync(report == null ? L.Crash.Title : report.Title, CrashLogExporter.BuildReportText(report), false, crashReport: report);
        }

        private static async Task<bool> ShowAsync(string title, string message, bool confirm, string retryText = null, CrashReport crashReport = null)
        {
            Window owner = App.MainWindow;
            if (owner == null)
            {
                return false;
            }

            if (!Dispatcher.UIThread.CheckAccess())
            {
                var marshaled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Dispatcher.UIThread.Post(async () =>
                {
                    try
                    {
                        marshaled.TrySetResult(await ShowAsync(title, message, confirm, retryText, crashReport));
                    }
                    catch (Exception ex)
                    {
                        marshaled.TrySetException(ex);
                    }
                });
                return await marshaled.Task;
            }

            owner = App.MainWindow;
            if (owner == null)
            {
                return false;
            }

            Grid host = owner.FindControl<Grid>("SystemDialogHost");
            if (host == null)
            {
                return false;
            }

            bool reducedMotion = owner.Classes.Contains("reduced-motion");
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var dialog = new Border
            {
                Classes = { "dl-dialog" },
                Width = 520,
                MaxHeight = Math.Max(320, owner.Bounds.Height - 120),
                Background = Brush("Brush.Dialog"),
                BorderBrush = Brush("Brush.LineStrong"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                BoxShadow = Shadows("Shadow.Dialog"),
                ClipToBounds = true,
            };

            var translate = new TranslateTransform();
            Grid layer = null;
            var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };

            var head = new Grid
            {
                Margin = new Thickness(20, 16, 16, 0),
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            };
            var titleText = new TextBlock
            {
                Text = title ?? string.Empty,
                FontSize = 15.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush("Brush.TextPrimary"),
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
                Fill = Brush("Brush.TextTertiary"),
                Width = 13,
                Height = 13,
            };
            close.Click += (sender, args) => CloseDialog(host, layer, dialog, result, false);
            Grid.SetColumn(close, 1);
            head.Children.Add(titleText);
            head.Children.Add(close);

            var body = new SelectableTextBlock
            {
                Text = message ?? string.Empty,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                LineHeight = 20,
                Foreground = Brush("Brush.TextSecondary"),
            };
            var bodyScroll = new ScrollViewer
            {
                Content = body,
                MaxHeight = 380,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(20, 14, 20, 18),
            };
            Grid.SetRow(bodyScroll, 1);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
            };

            if (confirm)
            {
                Button cancel = FooterButton(L.Ui.CommonCancel, false);
                cancel.Click += (sender, args) => CloseDialog(host, layer, dialog, result, false);
                buttons.Children.Add(cancel);
            }
            else if (retryText != null)
            {
                Button closeButton = FooterButton(L.Ui.CommonClose, false);
                closeButton.Click += (sender, args) => CloseDialog(host, layer, dialog, result, false);
                buttons.Children.Add(closeButton);
            }

            Button ok = FooterButton(retryText != null ? retryText : (confirm ? L.Ui.CommonOk : L.Ui.CommonClose), true);
            ok.Click += (sender, args) => CloseDialog(host, layer, dialog, result, true);
            buttons.Children.Add(ok);

            Control footer = buttons;
            if (crashReport != null)
            {
                var footerGrid = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    Margin = new Thickness(20, 0, 20, 18),
                };
                var export = FooterButton(L.Crash.ExportButton, false);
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
            layer = new Grid
            {
                Background = Brush("Brush.Scrim"),
                Children = { dialog },
            };
            dialog.HorizontalAlignment = HorizontalAlignment.Center;
            dialog.VerticalAlignment = VerticalAlignment.Center;
            dialog.RenderTransform = translate;
            dialog.Opacity = reducedMotion ? 1 : 0;
            layer.Opacity = reducedMotion ? 1 : 0;
            translate.Y = reducedMotion ? 0 : ThemeTokens.DialogEnterOffsetY;
            var motionState = new DialogMotionState();
            MotionStates.Add(layer, motionState);
            EventHandler<KeyEventArgs> ownerPreviewKeyDown = (sender, args) =>
            {
                if (args.Key == Key.Escape
                    && host.Children.Count > 0
                    && ReferenceEquals(host.Children[host.Children.Count - 1], layer))
                {
                    args.Handled = true;
                    CloseDialog(host, layer, dialog, result, false);
                }
            };

            EventHandler ownerClosed = (sender, args) => CloseDialog(host, layer, dialog, result, false);
            owner.AddHandler(InputElement.KeyDownEvent, ownerPreviewKeyDown, RoutingStrategies.Tunnel);
            owner.Closed += ownerClosed;
            host.Children.Add(layer);
            host.IsHitTestVisible = true;

            try
            {
                Dispatcher.UIThread.Post(async () =>
                {
                    if (motionState.Closing)
                    {
                        return;
                    }

                    bool isReduced = owner.Classes.Contains("reduced-motion");
                    if (!isReduced)
                    {
                        await PlayOpenAnimationAsync(layer, dialog, translate, motionState.OpenCancellation.Token);
                    }
                    else
                    {
                        layer.Opacity = 1;
                        dialog.Opacity = 1;
                        translate.Y = 0;
                    }

                    if (!motionState.Closing)
                    {
                        ok.Focus();
                    }
                }, DispatcherPriority.Loaded);

                return await result.Task;
            }
            finally
            {
                owner.RemoveHandler(InputElement.KeyDownEvent, ownerPreviewKeyDown);
                owner.Closed -= ownerClosed;
                CloseDialog(host, layer, dialog, result, false);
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

        private static async Task PlayOpenAnimationAsync(Grid layer, Border dialog, TranslateTransform translate, CancellationToken token)
        {
            var controlEasing = new SplineEasing(
                ThemeTokens.EaseControlX1,
                ThemeTokens.EaseControlY1,
                ThemeTokens.EaseControlX2,
                ThemeTokens.EaseControlY2);
            var springEasing = new PhysicsSpringEasing(
                ThemeTokens.SpringResponseStandardSeconds,
                ThemeTokens.SpringDampingStandard);
            TimeSpan fadeDuration = TimeSpan.FromSeconds(ThemeTokens.DurationControlSeconds);
            TimeSpan riseDuration = springEasing.Duration;
            double startY = translate.Y;
            var scrimFade = BuildDoubleAnimation(Visual.OpacityProperty, fadeDuration, controlEasing, layer.Opacity, 1.0);
            var fade = BuildDoubleAnimation(Visual.OpacityProperty, fadeDuration, controlEasing, dialog.Opacity, 1.0);
            var rise = BuildDoubleAnimation(TranslateTransform.YProperty, riseDuration, springEasing, startY, 0.0);
            layer.Opacity = 1;
            dialog.Opacity = 1;
            translate.Y = 0;
            try
            {
                await Task.WhenAll(
                    scrimFade.RunAsync(layer, token),
                    fade.RunAsync(dialog, token),
                    rise.RunAsync(translate, token));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
        }

        private static void CloseDialog(Grid host, Grid layer, Border dialog, TaskCompletionSource<bool> result, bool value)
        {
            if (layer == null && dialog != null)
            {
                layer = dialog.Parent as Grid;
            }

            DialogMotionState state = null;
            if (layer != null)
            {
                MotionStates.TryGetValue(layer, out state);
            }

            if (state != null && state.Closing)
            {
                return;
            }

            if (state != null)
            {
                state.Closing = true;
            }

            result.TrySetResult(value);
            if (layer == null || !host.Children.Contains(layer))
            {
                host.IsHitTestVisible = host.Children.Count > 0;
                return;
            }

            bool reducedMotion = App.MainWindow != null && App.MainWindow.Classes.Contains("reduced-motion");
            if (reducedMotion || TopLevel.GetTopLevel(host) == null)
            {
                if (state != null)
                {
                    state.OpenCancellation.Cancel();
                }

                RemoveLayer(host, layer);
                return;
            }

            layer.IsHitTestVisible = false;
            _ = CloseLayerAsync(host, layer, dialog, state);
        }

        private static async Task CloseLayerAsync(Grid host, Grid layer, Border dialog, DialogMotionState state)
        {
            double dialogOpacity = dialog.Opacity;
            double layerOpacity = layer.Opacity;
            TranslateTransform translate = dialog.RenderTransform as TranslateTransform;
            double offsetY = translate != null ? translate.Y : ThemeTokens.DialogExitOffsetY;
            try
            {
                state.OpenCancellation.Cancel();
            }
            catch (Exception)
            {
            }

            var easing = new SplineEasing(
                ThemeTokens.EaseControlX1,
                ThemeTokens.EaseControlY1,
                ThemeTokens.EaseControlX2,
                ThemeTokens.EaseControlY2);
            var exitSpring = new PhysicsSpringEasing(
                ThemeTokens.SpringResponseExitSeconds,
                ThemeTokens.SpringDampingExit);
            TimeSpan duration = TimeSpan.FromSeconds(ThemeTokens.DurationDialogExitSeconds);
            dialog.Opacity = 0;
            layer.Opacity = 0;
            var tasks = new List<Task>
            {
                BuildDoubleAnimation(Visual.OpacityProperty, duration, easing, dialogOpacity, 0.0).RunAsync(dialog),
                BuildDoubleAnimation(Visual.OpacityProperty, duration, easing, layerOpacity, 0.0).RunAsync(layer),
            };
            if (translate != null)
            {
                translate.Y = ThemeTokens.DialogExitOffsetY;
                tasks.Add(BuildDoubleAnimation(TranslateTransform.YProperty, exitSpring.Duration, exitSpring, offsetY, ThemeTokens.DialogExitOffsetY).RunAsync(translate));
            }

            try
            {
                await Task.WhenAll(tasks);
            }
            catch (Exception)
            {
            }
            finally
            {
                RemoveLayer(host, layer);
            }
        }

        private static void RemoveLayer(Grid host, Grid layer)
        {
            if (host.Children.Contains(layer))
            {
                host.Children.Remove(layer);
            }

            host.IsHitTestVisible = host.Children.Count > 0;
        }

        private static Animation BuildDoubleAnimation(AvaloniaProperty property, TimeSpan duration, Easing easing, double from, double to)
        {
            return new Animation
            {
                Duration = duration,
                Easing = easing,
                FillMode = FillMode.None,
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(property, from) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(property, to) } },
                },
            };
        }

        private static Button FooterButton(string text, bool primary)
        {
            var button = new Button
            {
                Content = text,
                Height = 32,
                MinHeight = 0,
                Padding = new Thickness(16, 0, 16, 0),
                CornerRadius = new CornerRadius(6),
                FontSize = 12.5,
                FontWeight = FontWeight.Medium,
            };
            button.Classes.Add("dl-btn");
            if (primary)
            {
                button.Classes.Add("dl-btn-primary");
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
