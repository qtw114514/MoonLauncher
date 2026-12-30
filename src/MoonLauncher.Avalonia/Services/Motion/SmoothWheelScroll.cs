using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Services.Motion
{
    public static class SmoothWheelScroll
    {
        private const double NotchThreshold = 8;
        private const double MaxDeltaTimeSeconds = 0.05;
        private const double StopPositionEpsilon = 0.4;
        private const double ExternalOffsetTolerance = 2;
        private const double BoundaryTolerance = 0.5;

        private sealed class WheelState
        {
            public ScrollViewer ScrollViewer;
            public double Target;
            public double? LastWritten;
            public TimeSpan LastTime;
            public bool HasLastTime;
            public int Generation;
            public bool Running;
        }

        private static readonly Dictionary<Window, WheelState> ActiveStates = new Dictionary<Window, WheelState>();

        public static void Attach(Window window)
        {
            if (window == null || ActiveStates.ContainsKey(window))
            {
                return;
            }

            ActiveStates.Add(window, new WheelState());
            window.AddHandler(InputElement.PointerWheelChangedEvent, OnPointerWheelChanged, RoutingStrategies.Tunnel, true);
            window.Closed += (sender, args) => ActiveStates.Remove(window);
        }

        private static void OnPointerWheelChanged(object sender, PointerWheelEventArgs e)
        {
            Window window = sender as Window;
            if (window == null || e.Handled || e.KeyModifiers != KeyModifiers.None || window.Classes.Contains("reduced-motion"))
            {
                return;
            }

            Visual source = e.Source as Visual;
            ScrollViewer scrollViewer = source as ScrollViewer ?? (source == null ? null : FindScrollViewer(source));
            if (scrollViewer == null)
            {
                return;
            }

            double maxOffset = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
            if (maxOffset < 1)
            {
                return;
            }

            double deltaPixels = ComputeDeltaPixels(e.Delta.Y);
            if (Math.Abs(deltaPixels) < 0.01)
            {
                return;
            }

            WheelState state = ActiveStates[window];
            double currentOffset = scrollViewer.Offset.Y;
            double nextTarget;
            if (!ReferenceEquals(state.ScrollViewer, scrollViewer))
            {
                state.ScrollViewer = scrollViewer;
                state.LastWritten = null;
                nextTarget = currentOffset + deltaPixels;
            }
            else
            {
                double remaining = state.Target - currentOffset;
                double baseTarget = remaining * deltaPixels < 0 ? currentOffset : state.Target;

                nextTarget = baseTarget + deltaPixels;
            }

            nextTarget = Math.Max(0, Math.Min(maxOffset, nextTarget));
            bool movingOutwardAtBoundary = (nextTarget <= BoundaryTolerance && deltaPixels < 0)
                || (maxOffset - nextTarget <= BoundaryTolerance && deltaPixels > 0);
            if (movingOutwardAtBoundary)
            {
                return;
            }

            e.Handled = true;
            state.Target = nextTarget;
            state.Generation++;
            state.Running = true;
            state.HasLastTime = false;
            int generation = state.Generation;
            window.RequestAnimationFrame(timestamp => Tick(window, state, generation, timestamp));
        }

        private static void Tick(Window window, WheelState state, int generation, TimeSpan timestamp)
        {
            ScrollViewer scrollViewer = state.ScrollViewer;
            if (generation != state.Generation || scrollViewer == null || !state.Running
                || window.Classes.Contains("reduced-motion"))
            {
                return;
            }

            double maxOffset = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
            state.Target = Math.Max(0, Math.Min(maxOffset, state.Target));

            if (state.LastWritten.HasValue
                && Math.Abs(scrollViewer.Offset.Y - state.LastWritten.Value) > ExternalOffsetTolerance)
            {
                state.Running = false;
                state.LastWritten = null;
                return;
            }

            double dt = 1 / 120.0;
            if (state.HasLastTime)
            {
                dt = Math.Min(MaxDeltaTimeSeconds, Math.Max(0.001, (timestamp - state.LastTime).TotalSeconds));
            }

            state.HasLastTime = true;
            state.LastTime = timestamp;
            double position = state.LastWritten ?? scrollViewer.Offset.Y;
            double alpha = 1 - Math.Exp(-dt / ThemeTokens.WheelSmoothTimeConstantSeconds);
            position += (state.Target - position) * alpha;

            if (Math.Abs(state.Target - position) <= StopPositionEpsilon)
            {
                position = state.Target;
                state.LastWritten = null;
                state.Running = false;
                state.HasLastTime = false;
                scrollViewer.Offset = new Vector(0, position);
                return;
            }

            state.LastWritten = position;
            scrollViewer.Offset = new Vector(0, position);
            window.RequestAnimationFrame(next => Tick(window, state, generation, next));
        }

        private static double ComputeDeltaPixels(double rawDelta)
        {
            double magnitude = Math.Abs(rawDelta) <= NotchThreshold
                ? ThemeTokens.WheelLinePixels
                : ThemeTokens.WheelImpulsePixels;
            return -rawDelta * magnitude;
        }

        private static ScrollViewer FindScrollViewer(Visual source)
        {
            foreach (Visual ancestor in source.GetVisualAncestors())
            {
                ScrollViewer viewer = ancestor as ScrollViewer;
                if (viewer != null)
                {
                    return viewer;
                }
            }

            return null;
        }
    }
}
