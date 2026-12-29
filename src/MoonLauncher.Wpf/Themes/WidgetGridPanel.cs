using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MoonLauncher.ViewModels.Ui.Plugins;

namespace MoonLauncher.Wpf.Themes
{
    public sealed class WidgetGridPanel : Panel
    {
        private const double DragThreshold = 8.0;
        private const double DraggedScale = 1.035;
        private const int DraggedZIndex = 100;

        public static readonly DependencyProperty ColumnSpanProperty =
            DependencyProperty.RegisterAttached(
                "ColumnSpan",
                typeof(int),
                typeof(WidgetGridPanel),
                new FrameworkPropertyMetadata(2, FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.AffectsParentArrange));

        public static readonly DependencyProperty RowSpanProperty =
            DependencyProperty.RegisterAttached(
                "RowSpan",
                typeof(int),
                typeof(WidgetGridPanel),
                new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.AffectsParentArrange));

        public static readonly DependencyProperty IsDraggingProperty =
            DependencyProperty.RegisterAttached(
                "IsDragging",
                typeof(bool),
                typeof(WidgetGridPanel),
                new FrameworkPropertyMetadata(false));

        public static readonly DependencyProperty ReorderCommandProperty =
            DependencyProperty.Register(
                "ReorderCommand",
                typeof(ICommand),
                typeof(WidgetGridPanel),
                new PropertyMetadata(null));

        public static readonly DependencyProperty IsMotionReducedProperty =
            DependencyProperty.Register(
                "IsMotionReduced",
                typeof(bool),
                typeof(WidgetGridPanel),
                new PropertyMetadata(false));

        private readonly Dictionary<object, WidgetCardMotionState> _motionStates = new Dictionary<object, WidgetCardMotionState>();
        private readonly Stopwatch _frameWatch = new Stopwatch();
        private WidgetGridResult _baseLayout;
        private List<WidgetGridSpan> _dragSpans;
        private double _lastWidth = WidgetGridLayout.FourColumnThreshold;
        private double _previewHeight;
        private bool _pointerPressed;
        private bool _isDragging;
        private int _dragIndex = -1;
        private int _targetIndex = -1;
        private Point _pressPoint;
        private UIElement _draggedChild;
        private object _draggedKey;
        private object _settlingKey;
        private bool _renderingHooked;
        private double _lastFrameSeconds;

        public WidgetGridPanel()
        {
            Background = Brushes.Transparent;
            Unloaded += OnUnloaded;
        }

        public ICommand ReorderCommand
        {
            get { return (ICommand)GetValue(ReorderCommandProperty); }
            set { SetValue(ReorderCommandProperty, value); }
        }

        public bool IsMotionReduced
        {
            get { return (bool)GetValue(IsMotionReducedProperty); }
            set { SetValue(IsMotionReducedProperty, value); }
        }

        public static int GetColumnSpan(DependencyObject element)
        {
            return (int)element.GetValue(ColumnSpanProperty);
        }

        public static void SetColumnSpan(DependencyObject element, int value)
        {
            element.SetValue(ColumnSpanProperty, value);
        }

        public static int GetRowSpan(DependencyObject element)
        {
            return (int)element.GetValue(RowSpanProperty);
        }

        public static void SetRowSpan(DependencyObject element, int value)
        {
            element.SetValue(RowSpanProperty, value);
        }

        public static bool GetIsDragging(DependencyObject element)
        {
            return (bool)element.GetValue(IsDraggingProperty);
        }

        public static void SetIsDragging(DependencyObject element, bool value)
        {
            element.SetValue(IsDraggingProperty, value);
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

            for (int i = 0; i < InternalChildren.Count && i < layout.Placements.Count; i++)
            {
                UIElement child = InternalChildren[i];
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
            if (_isDragging && _baseLayout != null && _baseLayout.Placements.Count == InternalChildren.Count)
            {
                for (int i = 0; i < InternalChildren.Count; i++)
                {
                    WidgetGridPlacement placement = _baseLayout.Placements[i];
                    InternalChildren[i].Arrange(new Rect(placement.X, placement.Y, placement.Width, placement.Height));
                }

                double height = Math.Max(finalSize.Height, Math.Max(_baseLayout.TotalHeight, _previewHeight));
                return new Size(finalSize.Width, height);
            }

            if (_isDragging)
            {
                CancelDragAndSnap();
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

            for (int i = 0; i < InternalChildren.Count && i < layout.Placements.Count; i++)
            {
                UIElement child = InternalChildren[i];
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
                        Panel.SetZIndex(child, 0);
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
                            Panel.SetZIndex(child, DraggedZIndex);
                        }
                    }
                    else
                    {
                        motion.OffsetX.Snap(0.0);
                        motion.OffsetY.Snap(0.0);
                        motion.Scale.Snap(1.0);
                        if (_settlingKey != null && ReferenceEquals(key, _settlingKey))
                        {
                            Panel.SetZIndex(child, 0);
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

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (InternalChildren.Count <= 1 || _baseLayout == null)
            {
                return;
            }

            DependencyObject source = e.OriginalSource as DependencyObject;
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

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_pointerPressed)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                HandleDragCancelled();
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

                if (_dragIndex < 0 || _dragIndex >= InternalChildren.Count || _baseLayout == null || _baseLayout.Placements.Count != InternalChildren.Count)
                {
                    CancelDragAndSnap();
                    return;
                }

                ClearSettlingZIndex();
                _isDragging = true;
                _draggedChild = InternalChildren[_dragIndex];
                _draggedKey = GetChildKey(_draggedChild);
                _dragSpans = CollectSpans();
                _previewHeight = _baseLayout.TotalHeight;
                Panel.SetZIndex(_draggedChild, DraggedZIndex);
                SetIsDragging(_draggedChild, true);
                CaptureMouse();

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

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!_pointerPressed)
            {
                return;
            }

            bool wasDragging = _isDragging;
            int from = _dragIndex;
            int to = _targetIndex;
            UIElement releasedChild = _draggedChild;
            object releasedKey = _draggedKey;

            ReleaseDragCapture();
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

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            HandleDragCancelled();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            StopAnimationLoop();
            CancelDragAndSnap();
        }

        private void HandleDragCancelled()
        {
            if (!_pointerPressed && !_isDragging)
            {
                return;
            }

            bool wasDragging = _isDragging;
            UIElement releasedChild = _draggedChild;
            object releasedKey = _draggedKey;
            ReleaseDragCapture();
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

            for (int i = 0; i < InternalChildren.Count && i < _baseLayout.Placements.Count && i < preview.Placements.Count; i++)
            {
                if (i == _dragIndex)
                {
                    continue;
                }

                UIElement child = InternalChildren[i];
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

        private void ReturnAllCardsToBase(UIElement releasedChild)
        {
            bool instant = IsMotionReduced;
            bool anyActive = false;

            for (int i = 0; i < InternalChildren.Count; i++)
            {
                UIElement child = InternalChildren[i];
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
                Panel.SetZIndex(releasedChild, 0);
                _settlingKey = null;
            }
        }

        private void ReleaseDragCapture()
        {
            if (_draggedChild != null)
            {
                SetIsDragging(_draggedChild, false);
            }

            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
            }

            _pointerPressed = false;
            _isDragging = false;
            _dragIndex = -1;
            _targetIndex = -1;
            _draggedChild = null;
            _draggedKey = null;
            _dragSpans = null;
        }

        private void CancelDragAndSnap()
        {
            UIElement previous = _draggedChild;
            ReleaseDragCapture();
            if (previous != null)
            {
                Panel.SetZIndex(previous, 0);
            }

            ClearSettlingZIndex();
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                WidgetCardMotionState motion;
                if (_motionStates.TryGetValue(GetChildKey(InternalChildren[i]), out motion))
                {
                    motion.OffsetX.Snap(0.0);
                    motion.OffsetY.Snap(0.0);
                    motion.Scale.Snap(1.0);
                    ApplyTransform(InternalChildren[i], motion);
                }
            }
        }

        private void ClearSettlingZIndex()
        {
            if (_settlingKey == null)
            {
                return;
            }

            for (int i = 0; i < InternalChildren.Count; i++)
            {
                if (ReferenceEquals(GetChildKey(InternalChildren[i]), _settlingKey))
                {
                    Panel.SetZIndex(InternalChildren[i], 0);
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
                StopAnimationLoop();
                return;
            }

            if (_renderingHooked)
            {
                return;
            }

            _renderingHooked = true;
            _frameWatch.Restart();
            _lastFrameSeconds = 0.0;
            CompositionTarget.Rendering += OnCompositionTargetRendering;
        }

        private void StopAnimationLoop()
        {
            if (!_renderingHooked)
            {
                return;
            }

            CompositionTarget.Rendering -= OnCompositionTargetRendering;
            _renderingHooked = false;
            _frameWatch.Stop();
        }

        private void OnCompositionTargetRendering(object sender, EventArgs e)
        {
            double now = _frameWatch.Elapsed.TotalSeconds;
            double dt = now - _lastFrameSeconds;
            if (dt <= 0.0)
            {
                return;
            }

            _lastFrameSeconds = now;
            bool instant = IsMotionReduced;
            bool anyActive = false;
            bool anySizeChanged = false;

            for (int i = 0; i < InternalChildren.Count; i++)
            {
                UIElement child = InternalChildren[i];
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
                    Panel.SetZIndex(child, 0);
                    _settlingKey = null;
                }
            }

            if (anySizeChanged)
            {
                InvalidateMeasure();
            }

            if (!anyActive)
            {
                StopAnimationLoop();
            }
        }

        private void SnapAllToTargets()
        {
            bool anySizeChanged = false;
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                UIElement child = InternalChildren[i];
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
                    Panel.SetZIndex(child, 0);
                    _settlingKey = null;
                }
            }

            if (anySizeChanged)
            {
                InvalidateMeasure();
            }
        }

        private WidgetCardMotionState GetOrCreateMotion(UIElement child, int index)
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

        private static void ApplyTransform(UIElement child, WidgetCardMotionState motion)
        {
            child.RenderTransformOrigin = new Point(0.5, 0.5);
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

        private static object GetChildKey(UIElement child)
        {
            FrameworkElement fe = child as FrameworkElement;
            if (fe != null && fe.DataContext != null)
            {
                return fe.DataContext;
            }

            return child;
        }

        private bool IsInteractiveSource(DependencyObject source)
        {
            DependencyObject current = source;
            while (current != null && !ReferenceEquals(current, this))
            {
                if (current is ButtonBase
                    || current is TextBoxBase
                    || current is ScrollBar
                    || current is MenuItem)
                {
                    return true;
                }

                current = GetParentObject(current);
            }

            return false;
        }

        private int FindDirectChildIndex(DependencyObject source)
        {
            DependencyObject current = source;
            while (current != null)
            {
                DependencyObject parent = GetParentObject(current);
                if (ReferenceEquals(parent, this))
                {
                    UIElement child = current as UIElement;
                    return child == null ? -1 : InternalChildren.IndexOf(child);
                }

                current = parent;
            }

            return -1;
        }

        private static DependencyObject GetParentObject(DependencyObject child)
        {
            if (child is Visual || child is System.Windows.Media.Media3D.Visual3D)
            {
                DependencyObject visualParent = VisualTreeHelper.GetParent(child);
                if (visualParent != null)
                {
                    return visualParent;
                }
            }

            return LogicalTreeHelper.GetParent(child);
        }

        private List<WidgetGridSpan> CollectSpans()
        {
            var spans = new List<WidgetGridSpan>(InternalChildren.Count);
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                UIElement child = InternalChildren[i];
                spans.Add(new WidgetGridSpan(GetColumnSpan(child), GetRowSpan(child)));
            }

            return spans;
        }
    }
}
