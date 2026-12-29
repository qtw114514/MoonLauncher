using System;
using System.Collections.Generic;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Ui.Plugins;

namespace MoonLauncher.Avalonia.Themes
{
    public sealed class WidgetGridPanel : Panel
    {
        private const string DraggingClass = "dragging";
        private const double DragThreshold = 8.0;
        private const double DraggedScale = 1.035;
        private const int DraggedZIndex = 100;
        private const double DefaultFrameDeltaSeconds = 1.0 / 60.0;

        public static readonly AttachedProperty<int> ColumnSpanProperty =
            AvaloniaProperty.RegisterAttached<WidgetGridPanel, Control, int>("ColumnSpan", 2);

        public static readonly AttachedProperty<int> RowSpanProperty =
            AvaloniaProperty.RegisterAttached<WidgetGridPanel, Control, int>("RowSpan", 1);

        public static readonly StyledProperty<ICommand> ReorderCommandProperty =
            AvaloniaProperty.Register<WidgetGridPanel, ICommand>("ReorderCommand");

        public static readonly StyledProperty<bool> IsMotionReducedProperty =
            AvaloniaProperty.Register<WidgetGridPanel, bool>("IsMotionReduced");

        private readonly Dictionary<object, WidgetCardMotionState> _motionStates = new Dictionary<object, WidgetCardMotionState>();
        private WidgetGridResult _baseLayout;
        private List<WidgetGridSpan> _dragSpans;
        private double _lastWidth = WidgetGridLayout.FourColumnThreshold;
        private double _previewHeight;
        private bool _pointerPressed;
        private bool _isDragging;
        private int _dragIndex = -1;
        private int _targetIndex = -1;
        private Point _pressPoint;
        private Control _draggedChild;
        private object _draggedKey;
        private object _settlingKey;
        private bool _animationPending;
        private TimeSpan _lastFrameTime;

        static WidgetGridPanel()
        {
            AffectsParentMeasure<WidgetGridPanel>(ColumnSpanProperty, RowSpanProperty);
            AffectsParentArrange<WidgetGridPanel>(ColumnSpanProperty, RowSpanProperty);
        }

        public WidgetGridPanel()
        {
            Background = Brushes.Transparent;
        }

        public ICommand ReorderCommand
        {
            get { return GetValue(ReorderCommandProperty); }
            set { SetValue(ReorderCommandProperty, value); }
        }

        public bool IsMotionReduced
        {
            get { return GetValue(IsMotionReducedProperty); }
            set { SetValue(IsMotionReducedProperty, value); }
        }

        public static int GetColumnSpan(Control element)
        {
            return element.GetValue(ColumnSpanProperty);
        }

        public static void SetColumnSpan(Control element, int value)
        {
            element.SetValue(ColumnSpanProperty, value);
        }

        public static int GetRowSpan(Control element)
        {
            return element.GetValue(RowSpanProperty);
        }

        public static void SetRowSpan(Control element, int value)
        {
            element.SetValue(RowSpanProperty, value);
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            _animationPending = false;
            CancelDragAndSnap(null);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double width = double.IsInfinity(availableSize.Width) || double.IsNaN(availableSize.Width)
                ? WidgetGridLayout.FourColumnThreshold
                : availableSize.Width;
            List<WidgetGridSpan> spans = CollectSpans();
            WidgetGridResult layout = WidgetGridLayout.Compute(width, spans);
            bool instant = IsMotionReduced;
            double maxBottom = layout.TotalHeight;

            for (int i = 0; i < Children.Count && i < layout.Placements.Count; i++)
            {
                Control child = Children[i];
                WidgetGridPlacement placement = layout.Placements[i];
                double measureWidth = placement.Width;
                double measureHeight = placement.Height;

                WidgetCardMotionState motion;
                if (!_isDragging && _motionStates.TryGetValue(GetChildKey(child), out motion))
                {
                    motion.SyncSizeTarget(placement.Width, placement.Height, spans[i].ColumnSpan, spans[i].RowSpan, instant);
                    measureWidth = Math.Max(1.0, motion.Width.Value);
                    measureHeight = Math.Max(1.0, motion.Height.Value);
                    maxBottom = Math.Max(maxBottom, placement.Y + measureHeight);
                }

                child.Measure(new Size(measureWidth, measureHeight));
            }

            double desiredWidth = double.IsInfinity(availableSize.Width) ? layout.TotalWidth : availableSize.Width;
            double desiredHeight = _isDragging ? Math.Max(layout.TotalHeight, _previewHeight) : maxBottom;
            return new Size(desiredWidth, desiredHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_isDragging && _baseLayout != null && _baseLayout.Placements.Count == Children.Count)
            {
                for (int i = 0; i < Children.Count; i++)
                {
                    WidgetGridPlacement placement = _baseLayout.Placements[i];
                    Children[i].Arrange(new Rect(placement.X, placement.Y, placement.Width, placement.Height));
                }

                double height = Math.Max(finalSize.Height, Math.Max(_baseLayout.TotalHeight, _previewHeight));
                return new Size(finalSize.Width, height);
            }

            if (_isDragging)
            {
                CancelDragAndSnap(null);
            }

            _lastWidth = finalSize.Width;
            List<WidgetGridSpan> spans = CollectSpans();
            WidgetGridResult layout = WidgetGridLayout.Compute(finalSize.Width, spans);
            _baseLayout = layout;
            _previewHeight = layout.TotalHeight;

            var activeKeys = new HashSet<object>();
            bool instant = IsMotionReduced;
            bool anyActive = false;
            double maxBottom = layout.TotalHeight;

            for (int i = 0; i < Children.Count && i < layout.Placements.Count; i++)
            {
                Control child = Children[i];
                WidgetGridPlacement placement = layout.Placements[i];
                WidgetGridSpan span = spans[i];

                object key = GetChildKey(child);
                activeKeys.Add(key);
                WidgetCardMotionState motion;
                if (!_motionStates.TryGetValue(key, out motion))
                {
                    motion = new WidgetCardMotionState
                    {
                        LastArrangedX = placement.X,
                        LastArrangedY = placement.Y,
                        LastColumnSpan = span.ColumnSpan,
                        LastRowSpan = span.RowSpan,
                        HasArranged = true,
                    };
                    motion.Width.Snap(placement.Width);
                    motion.Height.Snap(placement.Height);
                    _motionStates[key] = motion;
                    child.Arrange(new Rect(placement.X, placement.Y, placement.Width, placement.Height));
                    ApplyTransform(child, motion);
                    continue;
                }

                motion.SyncSizeTarget(placement.Width, placement.Height, span.ColumnSpan, span.RowSpan, instant);
                double arrangeWidth = Math.Max(1.0, motion.Width.Value);
                double arrangeHeight = Math.Max(1.0, motion.Height.Value);
                maxBottom = Math.Max(maxBottom, placement.Y + arrangeHeight);
                child.Arrange(new Rect(placement.X, placement.Y, arrangeWidth, arrangeHeight));

                double deltaX = motion.HasArranged ? motion.VisualX - placement.X : 0.0;
                double deltaY = motion.HasArranged ? motion.VisualY - placement.Y : 0.0;
                motion.LastArrangedX = placement.X;
                motion.LastArrangedY = placement.Y;
                motion.HasArranged = true;

                if (instant)
                {
                    motion.OffsetX.Snap(0.0);
                    motion.OffsetY.Snap(0.0);
                    motion.Scale.Snap(1.0);
                    motion.Width.Snap(placement.Width);
                    motion.Height.Snap(placement.Height);
                    if (_settlingKey != null && ReferenceEquals(key, _settlingKey))
                    {
                        child.ZIndex = 0;
                        _settlingKey = null;
                    }
                }
                else
                {
                    motion.OffsetX.Value = deltaX;
                    motion.OffsetX.Target = 0.0;
                    motion.OffsetY.Value = deltaY;
                    motion.OffsetY.Target = 0.0;
                    motion.Scale.Target = 1.0;

                    if (motion.IsAnyActive)
                    {
                        anyActive = true;
                        if (_settlingKey != null && ReferenceEquals(key, _settlingKey))
                        {
                            child.ZIndex = DraggedZIndex;
                        }
                    }
                    else
                    {
                        motion.OffsetX.Snap(0.0);
                        motion.OffsetY.Snap(0.0);
                        motion.Scale.Snap(1.0);
                        if (_settlingKey != null && ReferenceEquals(key, _settlingKey))
                        {
                            child.ZIndex = 0;
                            _settlingKey = null;
                        }
                    }
                }

                ApplyTransform(child, motion);
            }

            PruneStaleMotionStates(activeKeys);
            if (anyActive)
            {
                EnsureAnimationLoop();
            }

            return new Size(finalSize.Width, Math.Max(finalSize.Height, maxBottom));
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (Children.Count <= 1 || _baseLayout == null)
            {
                return;
            }

            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            Visual source = e.Source as Visual;
            if (IsInteractiveSource(source))
            {
                return;
            }

            int index = FindDirectChildIndex(source);
            if (index < 0 || index >= _baseLayout.Placements.Count)
            {
                return;
            }

            _pointerPressed = true;
            _isDragging = false;
            _dragIndex = index;
            _targetIndex = index;
            _pressPoint = e.GetPosition(this);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_pointerPressed)
            {
                return;
            }

            Point current = e.GetPosition(this);
            double dx = current.X - _pressPoint.X;
            double dy = current.Y - _pressPoint.Y;
            if (!_isDragging)
            {
                if (dx * dx + dy * dy < DragThreshold * DragThreshold)
                {
                    return;
                }

                if (_dragIndex < 0 || _dragIndex >= Children.Count || _baseLayout == null || _baseLayout.Placements.Count != Children.Count)
                {
                    CancelDragAndSnap(e.Pointer);
                    return;
                }

                ClearSettlingZIndex();
                _isDragging = true;
                _draggedChild = Children[_dragIndex];
                _draggedKey = GetChildKey(_draggedChild);
                _dragSpans = CollectSpans();
                _previewHeight = _baseLayout.TotalHeight;
                _draggedChild.ZIndex = DraggedZIndex;
                _draggedChild.Classes.Add(DraggingClass);
                e.Pointer.Capture(this);

                WidgetCardMotionState dragStartMotion = GetOrCreateMotion(_draggedChild, _dragIndex);
                if (IsMotionReduced)
                {
                    dragStartMotion.Scale.Snap(1.0);
                }
                else
                {
                    dragStartMotion.Scale.Target = DraggedScale;
                    EnsureAnimationLoop();
                }
            }

            if (_draggedChild != null)
            {
                WidgetCardMotionState dragMotion = GetOrCreateMotion(_draggedChild, _dragIndex);
                dragMotion.OffsetX.Snap(dx);
                dragMotion.OffsetY.Snap(dy);
                ApplyTransform(_draggedChild, dragMotion);
            }

            int nextTarget = WidgetGridLayout.FindDropIndex(_baseLayout, current.X, current.Y);
            if (nextTarget >= 0 && nextTarget != _targetIndex)
            {
                _targetIndex = nextTarget;
                UpdateLiveReflowTargets();
            }

            e.Handled = true;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!_pointerPressed)
            {
                return;
            }

            bool wasDragging = _isDragging;
            int from = _dragIndex;
            int to = _targetIndex;
            Control releasedChild = _draggedChild;
            object releasedKey = _draggedKey;

            ReleaseDragCapture(e.Pointer);
            if (!wasDragging)
            {
                return;
            }

            e.Handled = true;
            _settlingKey = releasedKey;

            if (from >= 0 && to >= 0 && from != to)
            {
                ICommand command = ReorderCommand;
                var request = new WidgetReorderRequest(from, to);
                if (command != null && command.CanExecute(request))
                {
                    command.Execute(request);
                    return;
                }
            }

            ReturnAllCardsToBase(releasedChild);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (!_pointerPressed && !_isDragging)
            {
                return;
            }

            bool wasDragging = _isDragging;
            Control releasedChild = _draggedChild;
            object releasedKey = _draggedKey;
            ReleaseDragCapture(null);
            if (wasDragging)
            {
                _settlingKey = releasedKey;
                ReturnAllCardsToBase(releasedChild);
            }
        }

        private void UpdateLiveReflowTargets()
        {
            if (_baseLayout == null || _dragSpans == null)
            {
                return;
            }

            WidgetGridResult preview = WidgetGridLayout.ComputePreview(_lastWidth, _dragSpans, _dragIndex, _targetIndex);
            _previewHeight = preview.TotalHeight;
            bool instant = IsMotionReduced;
            bool anyActive = false;

            for (int i = 0; i < Children.Count && i < _baseLayout.Placements.Count && i < preview.Placements.Count; i++)
            {
                if (i == _dragIndex)
                {
                    continue;
                }

                Control child = Children[i];
                WidgetGridPlacement basePlacement = _baseLayout.Placements[i];
                WidgetGridPlacement targetPlacement = preview.Placements[i];
                double targetOffsetX = targetPlacement.X - basePlacement.X;
                double targetOffsetY = targetPlacement.Y - basePlacement.Y;

                WidgetCardMotionState motion = GetOrCreateMotion(child, i);
                if (instant)
                {
                    motion.OffsetX.Snap(targetOffsetX);
                    motion.OffsetY.Snap(targetOffsetY);
                    ApplyTransform(child, motion);
                }
                else
                {
                    motion.OffsetX.Target = targetOffsetX;
                    motion.OffsetY.Target = targetOffsetY;
                    if (motion.IsAnyActive)
                    {
                        anyActive = true;
                    }
                }
            }

            if (anyActive)
            {
                EnsureAnimationLoop();
            }
        }

        private void ReturnAllCardsToBase(Control releasedChild)
        {
            bool instant = IsMotionReduced;
            bool anyActive = false;

            for (int i = 0; i < Children.Count; i++)
            {
                Control child = Children[i];
                WidgetCardMotionState motion = GetOrCreateMotion(child, i);
                if (instant)
                {
                    motion.OffsetX.Snap(0.0);
                    motion.OffsetY.Snap(0.0);
                    motion.Scale.Snap(1.0);
                    ApplyTransform(child, motion);
                }
                else
                {
                    motion.OffsetX.Target = 0.0;
                    motion.OffsetY.Target = 0.0;
                    motion.Scale.Target = 1.0;
                    if (motion.IsAnyActive)
                    {
                        anyActive = true;
                    }
                    else
                    {
                        motion.OffsetX.Snap(0.0);
                        motion.OffsetY.Snap(0.0);
                        motion.Scale.Snap(1.0);
                        ApplyTransform(child, motion);
                    }
                }
            }

            if (anyActive)
            {
                EnsureAnimationLoop();
            }
            else if (releasedChild != null)
            {
                releasedChild.ZIndex = 0;
                _settlingKey = null;
            }
        }

        private void ReleaseDragCapture(IPointer pointer)
        {
            if (_draggedChild != null)
            {
                _draggedChild.Classes.Remove(DraggingClass);
            }

            if (pointer != null && ReferenceEquals(pointer.Captured, this))
            {
                pointer.Capture(null);
            }

            _pointerPressed = false;
            _isDragging = false;
            _dragIndex = -1;
            _targetIndex = -1;
            _draggedChild = null;
            _draggedKey = null;
            _dragSpans = null;
        }

        private void CancelDragAndSnap(IPointer pointer)
        {
            Control previous = _draggedChild;
            ReleaseDragCapture(pointer);
            if (previous != null)
            {
                previous.ZIndex = 0;
            }

            ClearSettlingZIndex();
            for (int i = 0; i < Children.Count; i++)
            {
                WidgetCardMotionState motion;
                if (_motionStates.TryGetValue(GetChildKey(Children[i]), out motion))
                {
                    motion.OffsetX.Snap(0.0);
                    motion.OffsetY.Snap(0.0);
                    motion.Scale.Snap(1.0);
                    ApplyTransform(Children[i], motion);
                }
            }
        }

        private void ClearSettlingZIndex()
        {
            if (_settlingKey == null)
            {
                return;
            }

            for (int i = 0; i < Children.Count; i++)
            {
                if (ReferenceEquals(GetChildKey(Children[i]), _settlingKey))
                {
                    Children[i].ZIndex = 0;
                    break;
                }
            }

            _settlingKey = null;
        }

        private void EnsureAnimationLoop()
        {
            if (IsMotionReduced)
            {
                SnapAllToTargets();
                return;
            }

            if (_animationPending)
            {
                return;
            }

            TopLevel topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null)
            {
                SnapAllToTargets();
                return;
            }

            _animationPending = true;
            _lastFrameTime = TimeSpan.Zero;
            topLevel.RequestAnimationFrame(OnAnimationFrame);
        }

        private void OnAnimationFrame(TimeSpan timestamp)
        {
            _animationPending = false;
            TopLevel topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null)
            {
                return;
            }

            double dt = _lastFrameTime == TimeSpan.Zero
                ? DefaultFrameDeltaSeconds
                : (timestamp - _lastFrameTime).TotalSeconds;
            _lastFrameTime = timestamp;

            bool instant = IsMotionReduced;
            bool anyActive = false;
            bool anySizeChanged = false;

            for (int i = 0; i < Children.Count; i++)
            {
                Control child = Children[i];
                object key = GetChildKey(child);
                WidgetCardMotionState motion;
                if (!_motionStates.TryGetValue(key, out motion))
                {
                    continue;
                }

                bool active;
                if (_isDragging && ReferenceEquals(child, _draggedChild))
                {
                    if (instant)
                    {
                        motion.Scale.Snap(motion.Scale.Target);
                        active = false;
                    }
                    else
                    {
                        active = motion.Scale.Step(
                            dt,
                            WidgetCardMotionState.ScaleResponseSeconds,
                            WidgetCardMotionState.ScaleDampingRatio,
                            WidgetCardMotionState.ScaleValueEpsilon,
                            WidgetCardMotionState.ScaleVelocityEpsilon);
                    }
                }
                else
                {
                    bool transformActive = motion.StepTransform(dt, instant);
                    bool sizeChanged = false;
                    bool sizeActive = _isDragging ? false : motion.StepSize(dt, instant, out sizeChanged);
                    if (sizeChanged)
                    {
                        anySizeChanged = true;
                    }

                    active = transformActive || sizeActive;
                }

                ApplyTransform(child, motion);

                if (active)
                {
                    anyActive = true;
                }
                else if (!_isDragging && _settlingKey != null && ReferenceEquals(key, _settlingKey))
                {
                    child.ZIndex = 0;
                    _settlingKey = null;
                }
            }

            if (anySizeChanged)
            {
                InvalidateMeasure();
            }

            if (anyActive)
            {
                _animationPending = true;
                topLevel.RequestAnimationFrame(OnAnimationFrame);
            }
        }

        private void SnapAllToTargets()
        {
            bool anySizeChanged = false;
            for (int i = 0; i < Children.Count; i++)
            {
                Control child = Children[i];
                object key = GetChildKey(child);
                WidgetCardMotionState motion;
                if (_motionStates.TryGetValue(key, out motion))
                {
                    motion.StepTransform(0.0, true);
                    bool sizeChanged;
                    motion.StepSize(0.0, true, out sizeChanged);
                    if (sizeChanged)
                    {
                        anySizeChanged = true;
                    }

                    ApplyTransform(child, motion);
                }

                if (!_isDragging && _settlingKey != null && ReferenceEquals(key, _settlingKey))
                {
                    child.ZIndex = 0;
                    _settlingKey = null;
                }
            }

            if (anySizeChanged)
            {
                InvalidateMeasure();
            }
        }

        private WidgetCardMotionState GetOrCreateMotion(Control child, int index)
        {
            object key = GetChildKey(child);
            WidgetCardMotionState motion;
            if (!_motionStates.TryGetValue(key, out motion))
            {
                bool hasPlacement = _baseLayout != null && index >= 0 && index < _baseLayout.Placements.Count;
                motion = new WidgetCardMotionState
                {
                    LastArrangedX = hasPlacement ? _baseLayout.Placements[index].X : 0.0,
                    LastArrangedY = hasPlacement ? _baseLayout.Placements[index].Y : 0.0,
                    LastColumnSpan = GetColumnSpan(child),
                    LastRowSpan = GetRowSpan(child),
                    HasArranged = hasPlacement,
                };
                if (hasPlacement)
                {
                    motion.Width.Snap(_baseLayout.Placements[index].Width);
                    motion.Height.Snap(_baseLayout.Placements[index].Height);
                }

                _motionStates[key] = motion;
            }

            return motion;
        }

        private void PruneStaleMotionStates(HashSet<object> activeKeys)
        {
            if (_motionStates.Count == activeKeys.Count)
            {
                return;
            }

            var stale = new List<object>();
            foreach (object key in _motionStates.Keys)
            {
                if (!activeKeys.Contains(key))
                {
                    stale.Add(key);
                }
            }

            for (int i = 0; i < stale.Count; i++)
            {
                _motionStates.Remove(stale[i]);
            }
        }

        private static void ApplyTransform(Control child, WidgetCardMotionState motion)
        {
            child.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
            TransformGroup group = child.RenderTransform as TransformGroup;
            ScaleTransform scale = null;
            TranslateTransform translate = null;
            if (group != null && group.Children.Count == 2)
            {
                scale = group.Children[0] as ScaleTransform;
                translate = group.Children[1] as TranslateTransform;
            }

            if (scale == null || translate == null)
            {
                scale = new ScaleTransform(1.0, 1.0);
                translate = new TranslateTransform(0.0, 0.0);
                group = new TransformGroup();
                group.Children.Add(scale);
                group.Children.Add(translate);
                child.RenderTransform = group;
            }

            scale.ScaleX = motion.Scale.Value;
            scale.ScaleY = motion.Scale.Value;
            translate.X = motion.OffsetX.Value;
            translate.Y = motion.OffsetY.Value;
        }

        private static object GetChildKey(Control child)
        {
            return child.DataContext ?? (object)child;
        }

        private bool IsInteractiveSource(Visual source)
        {
            Visual current = source;
            while (current != null && !ReferenceEquals(current, this))
            {
                if (current is Button
                    || current is ToggleButton
                    || current is TextBox
                    || current is ScrollBar
                    || current is MenuItem)
                {
                    return true;
                }

                current = current.GetVisualParent();
            }

            return false;
        }

        private int FindDirectChildIndex(Visual source)
        {
            Visual current = source;
            while (current != null)
            {
                Visual parent = current.GetVisualParent();
                if (ReferenceEquals(parent, this))
                {
                    Control child = current as Control;
                    return child == null ? -1 : Children.IndexOf(child);
                }

                current = parent;
            }

            return -1;
        }

        private List<WidgetGridSpan> CollectSpans()
        {
            var spans = new List<WidgetGridSpan>(Children.Count);
            for (int i = 0; i < Children.Count; i++)
            {
                Control child = Children[i];
                spans.Add(new WidgetGridSpan(GetColumnSpan(child), GetRowSpan(child)));
            }

            return spans;
        }
    }
}
