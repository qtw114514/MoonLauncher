using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Ui.Plugins;

namespace MoonLauncher.Avalonia.Controls
{
    public static class HomeWidgetInteraction
    {
        private const string WidgetCardFormat = "MoonLauncher.WidgetCard";
        private const double MoveThresholdPixels = 6.0;
        private const double ResizeMaxFallback = 1200.0;
        private const double ResizeMaxPadding = 16.0;
        private const double MinCardWidth = 180.0;
        private const double MinCardHeight = 100.0;
        private const double MaxCardHeight = 900.0;

        public static readonly AttachedProperty<bool> IsDropZoneProperty =
            AvaloniaProperty.RegisterAttached<Control, bool>("IsDropZone", typeof(HomeWidgetInteraction));

        public static readonly AttachedProperty<string> DropPositionProperty =
            AvaloniaProperty.RegisterAttached<Control, string>("DropPosition", typeof(HomeWidgetInteraction));

        public static readonly AttachedProperty<bool> IsMoveHandleProperty =
            AvaloniaProperty.RegisterAttached<Control, bool>("IsMoveHandle", typeof(HomeWidgetInteraction));

        public static readonly AttachedProperty<bool> IsResizeHandleProperty =
            AvaloniaProperty.RegisterAttached<Control, bool>("IsResizeHandle", typeof(HomeWidgetInteraction));

        public static readonly AttachedProperty<bool> IsResetTriggerProperty =
            AvaloniaProperty.RegisterAttached<Button, bool>("IsResetTrigger", typeof(HomeWidgetInteraction));

        private static readonly AttachedProperty<IBrush> OriginalBorderBrushProperty =
            AvaloniaProperty.RegisterAttached<Border, IBrush>("OriginalBorderBrush", typeof(HomeWidgetInteraction));

        private static readonly AttachedProperty<Thickness> OriginalBorderThicknessProperty =
            AvaloniaProperty.RegisterAttached<Border, Thickness>("OriginalBorderThickness", typeof(HomeWidgetInteraction));

        private static readonly AttachedProperty<MoveDragState> MoveStateProperty =
            AvaloniaProperty.RegisterAttached<Control, MoveDragState>("MoveState", typeof(HomeWidgetInteraction));

        private static readonly AttachedProperty<ResizeDragState> ResizeStateProperty =
            AvaloniaProperty.RegisterAttached<Control, ResizeDragState>("ResizeState", typeof(HomeWidgetInteraction));

        static HomeWidgetInteraction()
        {
            IsDropZoneProperty.Changed.AddClassHandler<Control>(OnIsDropZoneChanged);
            IsMoveHandleProperty.Changed.AddClassHandler<Control>(OnIsMoveHandleChanged);
            IsResizeHandleProperty.Changed.AddClassHandler<Control>(OnIsResizeHandleChanged);
            IsResetTriggerProperty.Changed.AddClassHandler<Button>(OnIsResetTriggerChanged);
        }

        public static bool GetIsDropZone(AvaloniaObject element) => element.GetValue(IsDropZoneProperty);
        public static void SetIsDropZone(AvaloniaObject element, bool value) => element.SetValue(IsDropZoneProperty, value);
        public static string GetDropPosition(AvaloniaObject element) => element.GetValue(DropPositionProperty);
        public static void SetDropPosition(AvaloniaObject element, string value) => element.SetValue(DropPositionProperty, value);
        public static bool GetIsMoveHandle(AvaloniaObject element) => element.GetValue(IsMoveHandleProperty);
        public static void SetIsMoveHandle(AvaloniaObject element, bool value) => element.SetValue(IsMoveHandleProperty, value);
        public static bool GetIsResizeHandle(AvaloniaObject element) => element.GetValue(IsResizeHandleProperty);
        public static void SetIsResizeHandle(AvaloniaObject element, bool value) => element.SetValue(IsResizeHandleProperty, value);
        public static bool GetIsResetTrigger(AvaloniaObject element) => element.GetValue(IsResetTriggerProperty);
        public static void SetIsResetTrigger(AvaloniaObject element, bool value) => element.SetValue(IsResetTriggerProperty, value);

        private static void OnIsDropZoneChanged(Control control, AvaloniaPropertyChangedEventArgs args)
        {
            bool enabled = args.NewValue is bool flag && flag;
            DragDrop.SetAllowDrop(control, enabled);
            if (enabled)
            {
                control.AddHandler(DragDrop.DragEnterEvent, OnDropZoneDragEnter);
                control.AddHandler(DragDrop.DragOverEvent, OnDropZoneDragOver);
                control.AddHandler(DragDrop.DragLeaveEvent, OnDropZoneDragLeave);
                control.AddHandler(DragDrop.DropEvent, OnDropZoneDrop);
            }
            else
            {
                control.RemoveHandler(DragDrop.DragEnterEvent, OnDropZoneDragEnter);
                control.RemoveHandler(DragDrop.DragOverEvent, OnDropZoneDragOver);
                control.RemoveHandler(DragDrop.DragLeaveEvent, OnDropZoneDragLeave);
                control.RemoveHandler(DragDrop.DropEvent, OnDropZoneDrop);
                if (control is Border border)
                {
                    RestoreBorder(border);
                }
            }
        }

        private static bool HasCardData(DragEventArgs e) =>
            e.Data != null && (e.Data.Contains(WidgetCardFormat) || e.Data.Get(WidgetCardFormat) is WidgetCardViewModel);

        private static void OnDropZoneDragEnter(object sender, DragEventArgs e)
        {
            if (sender is Border border && HasCardData(e))
            {
                ApplyHighlight(border);
            }
        }

        private static void OnDropZoneDragOver(object sender, DragEventArgs e)
        {
            bool canMove = HasCardData(e);
            e.DragEffects = canMove ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
            if (sender is Border border)
            {
                if (canMove)
                {
                    ApplyHighlight(border);
                }
                else
                {
                    RestoreBorder(border);
                }
            }
        }

        private static void OnDropZoneDragLeave(object sender, DragEventArgs e)
        {
            if (sender is Border border)
            {
                RestoreBorder(border);
            }
        }

        private static void OnDropZoneDrop(object sender, DragEventArgs e)
        {
            if (sender is Border border)
            {
                RestoreBorder(border);
            }

            string position = sender is Control control ? GetDropPosition(control) : null;
            var card = e.Data?.Get(WidgetCardFormat) as WidgetCardViewModel;

            if (card?.Host != null && !string.IsNullOrEmpty(position))
            {
                card.Host.MoveHomeCard(card.PluginId, card.WidgetId, position);
                e.DragEffects = DragDropEffects.Move;
            }
            else
            {
                e.DragEffects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private static void ApplyHighlight(Border border)
        {
            if (!GetIsHighlighted(border))
            {
                border.SetValue(OriginalBorderBrushProperty, border.BorderBrush);
                border.SetValue(OriginalBorderThicknessProperty, border.BorderThickness);
                SetIsHighlighted(border, true);
            }
            if (border.TryFindResource("Brush.Accent", out object resource) && resource is IBrush brush)
            {
                border.BorderBrush = brush;
            }
            border.BorderThickness = new Thickness(2);
        }

        private static readonly AttachedProperty<bool> IsHighlightedProperty =
            AvaloniaProperty.RegisterAttached<Border, bool>("IsHighlighted", typeof(HomeWidgetInteraction));

        private static bool GetIsHighlighted(Border border) => border.GetValue(IsHighlightedProperty);
        private static void SetIsHighlighted(Border border, bool value) => border.SetValue(IsHighlightedProperty, value);

        private static void RestoreBorder(Border border)
        {
            if (GetIsHighlighted(border))
            {
                border.BorderBrush = border.GetValue(OriginalBorderBrushProperty);
                border.BorderThickness = border.GetValue(OriginalBorderThicknessProperty);
                SetIsHighlighted(border, false);
            }
        }

        private static void OnIsMoveHandleChanged(Control control, AvaloniaPropertyChangedEventArgs args)
        {
            bool enabled = args.NewValue is bool flag && flag;
            if (enabled)
            {
                control.AddHandler(InputElement.PointerPressedEvent, OnMovePointerPressed);
                control.AddHandler(InputElement.PointerMovedEvent, OnMovePointerMoved);
                control.AddHandler(InputElement.PointerReleasedEvent, OnMovePointerReleased);
                control.AddHandler(InputElement.PointerCaptureLostEvent, OnMoveCaptureLost);
            }
            else
            {
                control.RemoveHandler(InputElement.PointerPressedEvent, OnMovePointerPressed);
                control.RemoveHandler(InputElement.PointerMovedEvent, OnMovePointerMoved);
                control.RemoveHandler(InputElement.PointerReleasedEvent, OnMovePointerReleased);
                control.RemoveHandler(InputElement.PointerCaptureLostEvent, OnMoveCaptureLost);
            }
        }

        private static void OnMovePointerPressed(object sender, PointerPressedEventArgs e)
        {
            if (sender is not Control control || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
            {
                return;
            }
            var card = FindCard(control);
            if (card == null)
            {
                return;
            }
            e.Pointer.Capture(control);
            control.SetValue(MoveStateProperty, new MoveDragState
            {
                Pointer = e.Pointer,
                StartPoint = e.GetPosition(control),
                Card = card,
                Dragging = false
            });
            e.Handled = true;
        }

        private static async void OnMovePointerMoved(object sender, PointerEventArgs e)
        {
            if (sender is not Control control)
            {
                return;
            }
            var state = control.GetValue(MoveStateProperty);
            if (state == null || state.Dragging || e.Pointer != state.Pointer)
            {
                return;
            }
            Point current = e.GetPosition(control);
            double dx = current.X - state.StartPoint.X;
            double dy = current.Y - state.StartPoint.Y;
            if (Math.Sqrt(dx * dx + dy * dy) < MoveThresholdPixels)
            {
                return;
            }

            state.Dragging = true;
            e.Pointer.Capture(null);
            var data = new DataObject();
            data.Set(WidgetCardFormat, state.Card);
            control.ClearValue(MoveStateProperty);
            e.Handled = true;
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
        }

        private static void OnMovePointerReleased(object sender, PointerReleasedEventArgs e)
        {
            ClearMoveState(sender as Control, e.Pointer);
        }

        private static void OnMoveCaptureLost(object sender, PointerCaptureLostEventArgs e)
        {
            if (sender is Control control)
            {
                control.ClearValue(MoveStateProperty);
            }
        }

        private static void ClearMoveState(Control control, IPointer pointer)
        {
            if (control == null)
            {
                return;
            }
            var state = control.GetValue(MoveStateProperty);
            if (state != null && ReferenceEquals(state.Pointer, pointer))
            {
                control.ClearValue(MoveStateProperty);
            }
            pointer.Capture(null);
        }

        private static void OnIsResizeHandleChanged(Control control, AvaloniaPropertyChangedEventArgs args)
        {
            bool enabled = args.NewValue is bool flag && flag;
            if (enabled)
            {
                control.AddHandler(InputElement.PointerPressedEvent, OnResizePointerPressed);
                control.AddHandler(InputElement.PointerMovedEvent, OnResizePointerMoved);
                control.AddHandler(InputElement.PointerReleasedEvent, OnResizePointerReleased);
                control.AddHandler(InputElement.PointerCaptureLostEvent, OnResizeCaptureLost);
            }
            else
            {
                control.RemoveHandler(InputElement.PointerPressedEvent, OnResizePointerPressed);
                control.RemoveHandler(InputElement.PointerMovedEvent, OnResizePointerMoved);
                control.RemoveHandler(InputElement.PointerReleasedEvent, OnResizePointerReleased);
                control.RemoveHandler(InputElement.PointerCaptureLostEvent, OnResizeCaptureLost);
            }
        }

        private static void OnResizePointerPressed(object sender, PointerPressedEventArgs e)
        {
            if (sender is not Control control || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
            {
                return;
            }
            var card = FindCard(control);
            if (card == null || card.Host == null)
            {
                return;
            }
            Control origin = (Control)TopLevel.GetTopLevel(control) ?? control;
            Border cardBorder = FindCardBorder(control);
            double initialWidth = !double.IsNaN(card.Width) && card.Width > 0
                ? card.Width
                : cardBorder?.Bounds.Width ?? control.Bounds.Width;
            double initialHeight = !double.IsNaN(card.Height) && card.Height > 0
                ? card.Height
                : cardBorder?.Bounds.Height ?? MinCardHeight;

            e.Pointer.Capture(control);
            control.SetValue(ResizeStateProperty, new ResizeDragState
            {
                Pointer = e.Pointer,
                Origin = origin,
                StartPoint = e.GetPosition(origin),
                InitialWidth = initialWidth,
                InitialHeight = initialHeight,
                Card = card
            });
            e.Handled = true;
        }

        private static void OnResizePointerMoved(object sender, PointerEventArgs e)
        {
            if (sender is not Control control)
            {
                return;
            }
            var state = control.GetValue(ResizeStateProperty);
            if (state == null || e.Pointer != state.Pointer)
            {
                return;
            }
            Point current = e.GetPosition(state.Origin);
            double maxWidth = ResizeMaxFallback;
            foreach (var ancestor in control.GetVisualAncestors())
            {
                if (ancestor is Border dropZone && GetIsDropZone(dropZone) && dropZone.Bounds.Width > 0)
                {
                    maxWidth = dropZone.Bounds.Width - ResizeMaxPadding;
                    break;
                }
            }
            double newWidth = Math.Clamp(state.InitialWidth + (current.X - state.StartPoint.X), MinCardWidth, Math.Max(MinCardWidth, maxWidth));
            double newHeight = Math.Clamp(state.InitialHeight + (current.Y - state.StartPoint.Y), MinCardHeight, MaxCardHeight);
            state.Card.Host.ResizeHomeCard(state.Card.PluginId, state.Card.WidgetId, newWidth, newHeight);
            e.Handled = true;
        }

        private static void OnResizePointerReleased(object sender, PointerReleasedEventArgs e)
        {
            ClearResizeState(sender as Control, e.Pointer);
        }

        private static void OnResizeCaptureLost(object sender, PointerCaptureLostEventArgs e)
        {
            if (sender is Control control)
            {
                control.ClearValue(ResizeStateProperty);
            }
        }

        private static void ClearResizeState(Control control, IPointer pointer)
        {
            if (control == null)
            {
                return;
            }
            var state = control.GetValue(ResizeStateProperty);
            if (state != null && ReferenceEquals(state.Pointer, pointer))
            {
                control.ClearValue(ResizeStateProperty);
            }
            pointer.Capture(null);
        }

        private static void OnIsResetTriggerChanged(Button button, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.NewValue is bool flag && flag)
            {
                button.Click += OnResetClick;
            }
            else
            {
                button.Click -= OnResetClick;
            }
        }

        private static void OnResetClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is WidgetCardViewModel card && card.Host != null)
            {
                card.Host.ResetHomeCardLayout(card.PluginId, card.WidgetId);
                e.Handled = true;
            }
        }

        private static WidgetCardViewModel FindCard(Control start)
        {
            if (start.DataContext is WidgetCardViewModel direct)
            {
                return direct;
            }
            foreach (var ancestor in start.GetVisualAncestors())
            {
                if (ancestor is Control control && control.DataContext is WidgetCardViewModel card)
                {
                    return card;
                }
            }
            return null;
        }

        private static Border FindCardBorder(Control start)
        {
            foreach (var ancestor in start.GetVisualAncestors())
            {
                if (ancestor is Border border && border.Classes.Contains("widget-card"))
                {
                    return border;
                }
            }
            return null;
        }

        private sealed class MoveDragState
        {
            public IPointer Pointer { get; set; }
            public Point StartPoint { get; set; }
            public WidgetCardViewModel Card { get; set; }
            public bool Dragging { get; set; }
        }

        private sealed class ResizeDragState
        {
            public IPointer Pointer { get; set; }
            public Control Origin { get; set; }
            public Point StartPoint { get; set; }
            public double InitialWidth { get; set; }
            public double InitialHeight { get; set; }
            public WidgetCardViewModel Card { get; set; }
        }
    }
}
