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
            if (!enabled && control is Border border)
            {
                RestoreBorder(border);
            }
        }

        private static Border FindDropZoneAt(Control source, Control origin, Point point)
        {
            foreach (var descendant in source.GetVisualDescendants())
            {
                if (descendant is Border zone && GetIsDropZone(zone) && zone.Bounds.Width > 0 && zone.Bounds.Height > 0)
                {
                    Point? topLeft = zone.TranslatePoint(new Point(0, 0), origin);
                    if (topLeft.HasValue)
                    {
                        var rect = new Rect(topLeft.Value.X, topLeft.Value.Y, zone.Bounds.Width, zone.Bounds.Height);
                        if (rect.Contains(point))
                        {
                            return zone;
                        }
                    }
                }
            }
            return null;
        }

        private static void RefreshDropHighlights(Control source, Control origin, Point point)
        {
            Border matched = FindDropZoneAt(source, origin, point);
            foreach (var descendant in source.GetVisualDescendants())
            {
                if (descendant is Border zone && GetIsDropZone(zone))
                {
                    if (ReferenceEquals(zone, matched))
                    {
                        ApplyHighlight(zone);
                    }
                    else
                    {
                        RestoreBorder(zone);
                    }
                }
            }
        }

        private static void ClearDropHighlights(Control source)
        {
            foreach (var descendant in source.GetVisualDescendants())
            {
                if (descendant is Border zone && GetIsDropZone(zone))
                {
                    RestoreBorder(zone);
                }
            }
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
                control.AddHandler(InputElement.PointerPressedEvent, OnMovePointerPressed, RoutingStrategies.Bubble, true);
                control.AddHandler(InputElement.PointerMovedEvent, OnMovePointerMoved, RoutingStrategies.Bubble, true);
                control.AddHandler(InputElement.PointerReleasedEvent, OnMovePointerReleased, RoutingStrategies.Bubble, true);
                control.AddHandler(InputElement.PointerCaptureLostEvent, OnMoveCaptureLost, RoutingStrategies.Bubble, true);
            }
            else
            {
                control.RemoveHandler(InputElement.PointerPressedEvent, OnMovePointerPressed);
                control.RemoveHandler(InputElement.PointerMovedEvent, OnMovePointerMoved);
                control.RemoveHandler(InputElement.PointerReleasedEvent, OnMovePointerReleased);
                control.RemoveHandler(InputElement.PointerCaptureLostEvent, OnMoveCaptureLost);
            }
        }

        private static bool StartsOnInnerButton(object source, Control boundary)
        {
            global::Avalonia.Visual current = source as global::Avalonia.Visual;
            while (current != null && !ReferenceEquals(current, boundary))
            {
                if (current is Button || GetIsResizeHandle(current))
                {
                    return true;
                }
                current = current.GetVisualParent();
            }
            return false;
        }

        private static void OnMovePointerPressed(object sender, PointerPressedEventArgs e)
        {
            if (sender is not Control control || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
            {
                return;
            }
            if (StartsOnInnerButton(e.Source, control))
            {
                return;
            }
            var card = FindCard(control);
            var origin = TopLevel.GetTopLevel(control) as Control ?? control;
            if (card == null)
            {
                return;
            }
            e.Pointer.Capture(control);
            control.SetValue(MoveStateProperty, new MoveDragState
            {
                Pointer = e.Pointer,
                Origin = origin,
                StartPoint = e.GetPosition(origin),
                Card = card,
                Dragging = false
            });
            e.Handled = true;
        }

        private static void OnMovePointerMoved(object sender, PointerEventArgs e)
        {
            if (sender is not Control control)
            {
                return;
            }
            var state = control.GetValue(MoveStateProperty);
            if (state == null || e.Pointer != state.Pointer)
            {
                return;
            }
            Point current = e.GetPosition(state.Origin);
            if (!state.Dragging)
            {
                double dx = current.X - state.StartPoint.X;
                double dy = current.Y - state.StartPoint.Y;
                if (Math.Sqrt(dx * dx + dy * dy) < MoveThresholdPixels)
                {
                    return;
                }
                state.Dragging = true;
            }

            Control root = state.Origin;
            RefreshDropHighlights(root, state.Origin, current);
            e.Handled = true;
        }

        private static void OnMovePointerReleased(object sender, PointerReleasedEventArgs e)
        {
            if (sender is Control control)
            {
                var state = control.GetValue(MoveStateProperty);
                if (state != null && state.Dragging)
                {
                    Point current = e.GetPosition(state.Origin);
                    Border target = FindDropZoneAt(state.Origin, state.Origin, current);
                    if (target != null && state.Card != null && state.Card.Host != null)
                    {
                        string position = GetDropPosition(target);
                        state.Card.Host.MoveHomeCard(state.Card.PluginId, state.Card.WidgetId, position);
                    }
                }
            }
            ClearMoveState(sender as Control, e.Pointer);
        }

        private static void OnMoveCaptureLost(object sender, PointerCaptureLostEventArgs e)
        {
            if (sender is Control control)
            {
                var state = control.GetValue(MoveStateProperty);
                Control root = state?.Origin ?? TopLevel.GetTopLevel(control) as Control ?? control;
                ClearDropHighlights(root);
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
            if (state != null)
            {
                ClearDropHighlights(state.Origin);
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
            if (state != null)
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
            public Control Origin { get; set; }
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
