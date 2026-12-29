using System;
using System.Collections.Generic;

namespace MoonLauncher.ViewModels.Ui.Plugins
{
    public sealed class WidgetReorderRequest
    {
        public WidgetReorderRequest(int fromIndex, int toIndex)
        {
            FromIndex = fromIndex;
            ToIndex = toIndex;
        }

        public int FromIndex { get; private set; }

        public int ToIndex { get; private set; }
    }

    public sealed class WidgetGridSpan
    {
        public WidgetGridSpan(int columnSpan, int rowSpan)
        {
            ColumnSpan = columnSpan;
            RowSpan = rowSpan;
        }

        public int ColumnSpan { get; private set; }

        public int RowSpan { get; private set; }
    }

    public sealed class WidgetGridPlacement
    {
        public WidgetGridPlacement(
            int row,
            int column,
            double x,
            double y,
            double width,
            double height,
            double bodyHeight,
            double labelHeight)
        {
            Row = row;
            Column = column;
            X = x;
            Y = y;
            Width = width;
            Height = height;
            BodyHeight = bodyHeight;
            LabelHeight = labelHeight;
        }

        public int Row { get; private set; }

        public int Column { get; private set; }

        public double X { get; private set; }

        public double Y { get; private set; }

        public double Width { get; private set; }

        public double Height { get; private set; }

        public double BodyHeight { get; private set; }

        public double LabelHeight { get; private set; }
    }

    public sealed class WidgetGridResult
    {
        public WidgetGridResult(
            int columns,
            double cellSize,
            double offsetX,
            double totalWidth,
            double totalHeight,
            IList<WidgetGridPlacement> placements)
        {
            Columns = columns;
            CellSize = cellSize;
            OffsetX = offsetX;
            TotalWidth = totalWidth;
            TotalHeight = totalHeight;
            Placements = placements;
        }

        public int Columns { get; private set; }

        public double CellSize { get; private set; }

        public double OffsetX { get; private set; }

        public double TotalWidth { get; private set; }

        public double TotalHeight { get; private set; }

        public IList<WidgetGridPlacement> Placements { get; private set; }
    }

    public static class WidgetGridLayout
    {
        public const double MinCellWidth = 172;
        public const double MaxCellWidth = 220;
        public const double Gutter = 16;
        public const double LabelGap = 6;
        public const double LabelHeight = 20;
        public const double LabelSlotHeight = LabelGap + LabelHeight;
        public const double FourColumnThreshold = 740;
        public const double ThreeColumnThreshold = 560;

        public static int ResolveColumns(double availableWidth)
        {
            if (availableWidth >= FourColumnThreshold)
            {
                return 4;
            }

            if (availableWidth >= ThreeColumnThreshold)
            {
                return 3;
            }

            return 2;
        }

        public static WidgetGridResult Compute(double availableWidth, IList<WidgetGridSpan> items)
        {
            double width = double.IsNaN(availableWidth) || double.IsInfinity(availableWidth) || availableWidth < 0
                ? 0
                : availableWidth;
            int columns = ResolveColumns(width);
            double rawCell = width <= 0
                ? MinCellWidth
                : (width - (columns - 1) * Gutter) / columns;
            double cellSize = rawCell > MaxCellWidth
                ? MaxCellWidth
                : (rawCell >= MinCellWidth ? rawCell : Math.Max(1, rawCell));
            double totalWidth = columns * cellSize + (columns - 1) * Gutter;
            double offsetX = width > totalWidth ? (width - totalWidth) / 2.0 : 0;
            double rowPitch = cellSize + LabelSlotHeight + Gutter;

            var placements = new List<WidgetGridPlacement>();
            if (items == null || items.Count == 0)
            {
                return new WidgetGridResult(columns, cellSize, offsetX, totalWidth, 0, placements);
            }

            var occupied = new List<bool[]>();
            int maxRow = 0;

            for (int i = 0; i < items.Count; i++)
            {
                WidgetGridSpan span = items[i] ?? new WidgetGridSpan(2, 1);
                int colSpan = Math.Max(1, Math.Min(columns, span.ColumnSpan));
                int rowSpan = Math.Max(1, span.RowSpan);

                int placedRow = 0;
                int placedCol = 0;
                bool placed = false;

                for (int r = 0; !placed; r++)
                {
                    EnsureRows(occupied, r + rowSpan, columns);
                    for (int c = 0; c <= columns - colSpan; c++)
                    {
                        if (CanPlace(occupied, r, c, rowSpan, colSpan))
                        {
                            MarkOccupied(occupied, r, c, rowSpan, colSpan);
                            placedRow = r;
                            placedCol = c;
                            placed = true;
                            break;
                        }
                    }
                }

                if (placedRow + rowSpan > maxRow)
                {
                    maxRow = placedRow + rowSpan;
                }

                double x = offsetX + placedCol * (cellSize + Gutter);
                double y = placedRow * rowPitch;
                double itemWidth = colSpan * cellSize + (colSpan - 1) * Gutter;
                double bodyHeight = (rowSpan - 1) * rowPitch + cellSize;
                double itemHeight = bodyHeight + LabelSlotHeight;
                placements.Add(new WidgetGridPlacement(placedRow, placedCol, x, y, itemWidth, itemHeight, bodyHeight, LabelSlotHeight));
            }

            double totalHeight = maxRow <= 0 ? 0 : maxRow * rowPitch - Gutter;
            return new WidgetGridResult(columns, cellSize, offsetX, totalWidth, totalHeight, placements);
        }

        public static WidgetGridResult ComputePreview(
            double availableWidth,
            IList<WidgetGridSpan> items,
            int fromIndex,
            int toIndex)
        {
            if (items == null
                || items.Count == 0
                || fromIndex < 0
                || fromIndex >= items.Count
                || toIndex < 0
                || toIndex >= items.Count
                || fromIndex == toIndex)
            {
                return Compute(availableWidth, items);
            }

            int count = items.Count;
            var order = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                order.Add(i);
            }

            order.RemoveAt(fromIndex);
            order.Insert(toIndex, fromIndex);

            var permutedSpans = new List<WidgetGridSpan>(count);
            for (int i = 0; i < count; i++)
            {
                permutedSpans.Add(items[order[i]]);
            }

            WidgetGridResult permuted = Compute(availableWidth, permutedSpans);
            var mapped = new WidgetGridPlacement[count];
            for (int i = 0; i < count && i < permuted.Placements.Count; i++)
            {
                mapped[order[i]] = permuted.Placements[i];
            }

            return new WidgetGridResult(
                permuted.Columns,
                permuted.CellSize,
                permuted.OffsetX,
                permuted.TotalWidth,
                permuted.TotalHeight,
                mapped);
        }

        public static int ColumnSpanForSize(string size)
        {
            return string.Equals(size, "sm", StringComparison.Ordinal) ? 1 : 2;
        }

        public static int RowSpanForSize(string size)
        {
            return string.Equals(size, "lg", StringComparison.Ordinal) ? 2 : 1;
        }

        public static int FindDropIndex(WidgetGridResult layout, double x, double y)
        {
            if (layout == null || layout.Placements == null || layout.Placements.Count == 0)
            {
                return -1;
            }

            IList<WidgetGridPlacement> placements = layout.Placements;
            for (int i = 0; i < placements.Count; i++)
            {
                WidgetGridPlacement placement = placements[i];
                if (x >= placement.X
                    && x <= placement.X + placement.Width
                    && y >= placement.Y
                    && y <= placement.Y + placement.Height)
                {
                    return i;
                }
            }

            int nearest = 0;
            double bestDistance = double.MaxValue;
            for (int i = 0; i < placements.Count; i++)
            {
                WidgetGridPlacement placement = placements[i];
                double cx = placement.X + placement.Width / 2.0;
                double cy = placement.Y + placement.Height / 2.0;
                double dx = x - cx;
                double dy = y - cy;
                double dist = dx * dx + dy * dy;
                if (dist < bestDistance)
                {
                    bestDistance = dist;
                    nearest = i;
                }
            }

            return nearest;
        }

        private static void EnsureRows(List<bool[]> grid, int requiredRows, int columns)
        {
            while (grid.Count < requiredRows)
            {
                grid.Add(new bool[columns]);
            }
        }

        private static bool CanPlace(List<bool[]> grid, int row, int col, int rowSpan, int colSpan)
        {
            for (int r = row; r < row + rowSpan; r++)
            {
                for (int c = col; c < col + colSpan; c++)
                {
                    if (grid[r][c])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static void MarkOccupied(List<bool[]> grid, int row, int col, int rowSpan, int colSpan)
        {
            for (int r = row; r < row + rowSpan; r++)
            {
                for (int c = col; c < col + colSpan; c++)
                {
                    grid[r][c] = true;
                }
            }
        }
    }

    public sealed class WidgetSpringScalar
    {
        private const double MaxStepSeconds = 0.05;

        public WidgetSpringScalar(double initialValue = 0.0)
        {
            Value = initialValue;
            Target = initialValue;
        }

        public double Value { get; set; }

        public double Velocity { get; set; }

        public double Target { get; set; }

        public void Snap(double value)
        {
            Value = value;
            Target = value;
            Velocity = 0.0;
        }

        public bool Step(
            double deltaSeconds,
            double responseSeconds,
            double dampingRatio,
            double valueEpsilon,
            double velocityEpsilon)
        {
            double displacement = Value - Target;
            if (Math.Abs(displacement) <= valueEpsilon && Math.Abs(Velocity) <= velocityEpsilon)
            {
                Value = Target;
                Velocity = 0.0;
                return false;
            }

            double dt = deltaSeconds < 0.0 ? 0.0 : (deltaSeconds > MaxStepSeconds ? MaxStepSeconds : deltaSeconds);
            if (dt <= 0.0)
            {
                return true;
            }

            double omega = (2.0 * Math.PI) / Math.Max(0.05, responseSeconds);
            double zeta = Math.Max(0.1, dampingRatio);
            double nextDisplacement;
            double nextVelocity;

            if (zeta < 1.0)
            {
                double omegaD = omega * Math.Sqrt(1.0 - zeta * zeta);
                double decay = Math.Exp(-zeta * omega * dt);
                double cos = Math.Cos(omegaD * dt);
                double sin = Math.Sin(omegaD * dt);
                double c1 = displacement;
                double c2 = (Velocity + zeta * omega * displacement) / omegaD;
                nextDisplacement = decay * (c1 * cos + c2 * sin);
                nextVelocity = decay * ((c2 * omegaD - c1 * zeta * omega) * cos - (c1 * omegaD + c2 * zeta * omega) * sin);
            }
            else
            {
                double decay = Math.Exp(-omega * dt);
                double c1 = displacement;
                double c2 = Velocity + omega * displacement;
                nextDisplacement = decay * (c1 + c2 * dt);
                nextVelocity = decay * (c2 - omega * (c1 + c2 * dt));
            }

            Value = Target + nextDisplacement;
            Velocity = nextVelocity;

            if (Math.Abs(Value - Target) <= valueEpsilon && Math.Abs(Velocity) <= velocityEpsilon)
            {
                Value = Target;
                Velocity = 0.0;
                return false;
            }

            return true;
        }
    }

    public sealed class WidgetCardMotionState
    {
        public const double PositionResponseSeconds = 0.30;
        public const double PositionDampingRatio = 0.88;
        public const double PositionValueEpsilon = 0.25;
        public const double PositionVelocityEpsilon = 2.0;

        public const double ScaleResponseSeconds = 0.22;
        public const double ScaleDampingRatio = 0.86;
        public const double ScaleValueEpsilon = 0.001;
        public const double ScaleVelocityEpsilon = 0.01;

        public WidgetCardMotionState()
        {
            OffsetX = new WidgetSpringScalar(0.0);
            OffsetY = new WidgetSpringScalar(0.0);
            Scale = new WidgetSpringScalar(1.0);
            Width = new WidgetSpringScalar(0.0);
            Height = new WidgetSpringScalar(0.0);
        }

        public double LastArrangedX { get; set; }

        public double LastArrangedY { get; set; }

        public int LastColumnSpan { get; set; }

        public int LastRowSpan { get; set; }

        public bool HasArranged { get; set; }

        public WidgetSpringScalar OffsetX { get; private set; }

        public WidgetSpringScalar OffsetY { get; private set; }

        public WidgetSpringScalar Scale { get; private set; }

        public WidgetSpringScalar Width { get; private set; }

        public WidgetSpringScalar Height { get; private set; }

        public double VisualX
        {
            get { return LastArrangedX + OffsetX.Value; }
        }

        public double VisualY
        {
            get { return LastArrangedY + OffsetY.Value; }
        }

        public bool IsTransformActive
        {
            get
            {
                return Math.Abs(OffsetX.Value - OffsetX.Target) > PositionValueEpsilon
                    || Math.Abs(OffsetY.Value - OffsetY.Target) > PositionValueEpsilon
                    || Math.Abs(Scale.Value - Scale.Target) > ScaleValueEpsilon
                    || Math.Abs(OffsetX.Velocity) > PositionVelocityEpsilon
                    || Math.Abs(OffsetY.Velocity) > PositionVelocityEpsilon
                    || Math.Abs(Scale.Velocity) > ScaleVelocityEpsilon;
            }
        }

        public bool IsSizeActive
        {
            get
            {
                return Math.Abs(Width.Value - Width.Target) > PositionValueEpsilon
                    || Math.Abs(Height.Value - Height.Target) > PositionValueEpsilon
                    || Math.Abs(Width.Velocity) > PositionVelocityEpsilon
                    || Math.Abs(Height.Velocity) > PositionVelocityEpsilon;
            }
        }

        public bool IsAnyActive
        {
            get { return IsTransformActive || IsSizeActive; }
        }

        public void SyncSizeTarget(double targetWidth, double targetHeight, int columnSpan, int rowSpan, bool instant)
        {
            bool spanChanged = HasArranged && (LastColumnSpan != columnSpan || LastRowSpan != rowSpan);
            LastColumnSpan = columnSpan;
            LastRowSpan = rowSpan;

            if (instant || !HasArranged || Width.Value <= 0.0 || Height.Value <= 0.0)
            {
                Width.Snap(targetWidth);
                Height.Snap(targetHeight);
                return;
            }

            if (spanChanged || IsSizeActive)
            {
                Width.Target = targetWidth;
                Height.Target = targetHeight;
            }
            else
            {
                Width.Snap(targetWidth);
                Height.Snap(targetHeight);
            }
        }

        public bool StepTransform(double deltaSeconds, bool instant)
        {
            if (instant)
            {
                OffsetX.Snap(OffsetX.Target);
                OffsetY.Snap(OffsetY.Target);
                Scale.Snap(Scale.Target);
                return false;
            }

            bool activeX = OffsetX.Step(deltaSeconds, PositionResponseSeconds, PositionDampingRatio, PositionValueEpsilon, PositionVelocityEpsilon);
            bool activeY = OffsetY.Step(deltaSeconds, PositionResponseSeconds, PositionDampingRatio, PositionValueEpsilon, PositionVelocityEpsilon);
            bool activeScale = Scale.Step(deltaSeconds, ScaleResponseSeconds, ScaleDampingRatio, ScaleValueEpsilon, ScaleVelocityEpsilon);
            return activeX || activeY || activeScale;
        }

        public bool StepSize(double deltaSeconds, bool instant, out bool changed)
        {
            double prevW = Width.Value;
            double prevH = Height.Value;
            if (instant)
            {
                Width.Snap(Width.Target);
                Height.Snap(Height.Target);
                changed = Math.Abs(Width.Value - prevW) > 0.01 || Math.Abs(Height.Value - prevH) > 0.01;
                return false;
            }

            bool activeW = Width.Step(deltaSeconds, PositionResponseSeconds, PositionDampingRatio, PositionValueEpsilon, PositionVelocityEpsilon);
            bool activeH = Height.Step(deltaSeconds, PositionResponseSeconds, PositionDampingRatio, PositionValueEpsilon, PositionVelocityEpsilon);
            changed = Math.Abs(Width.Value - prevW) > 0.01 || Math.Abs(Height.Value - prevH) > 0.01;
            return activeW || activeH;
        }

        public bool Step(double deltaSeconds, bool instant)
        {
            bool transformActive = StepTransform(deltaSeconds, instant);
            bool sizeChanged;
            bool sizeActive = StepSize(deltaSeconds, instant, out sizeChanged);
            return transformActive || sizeActive;
        }
    }
}
