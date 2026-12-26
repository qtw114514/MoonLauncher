using System;
using Avalonia.Animation.Easings;

namespace MoonLauncher.Avalonia.Services.Motion
{
    public sealed class PhysicsSpringEasing : Easing
    {
        private const int SampleCount = 256;
        private const double SampleRateHz = 240;
        private const double SettlePositionEpsilon = 0.0004;
        private const double SettleVelocityEpsilon = 0.002;
        private const double MaxDurationMultiplier = 4;
        private const double MinDurationSeconds = 0.08;

        private readonly double[] _samples = new double[SampleCount + 1];

        public PhysicsSpringEasing(double responseSeconds, double dampingFraction, double maxDurationSeconds = 0)
        {
            ResponseSeconds = responseSeconds;
            DampingFraction = dampingFraction;
            double omega = 2 * Math.PI / responseSeconds;
            double dt = 1 / SampleRateHz;
            double duration = responseSeconds * MaxDurationMultiplier;
            double stepTime = 0;
            while (stepTime < duration)
            {
                double x = Evaluate(stepTime, omega, dampingFraction);
                double dx = Math.Abs(1 - x) / dt;
                stepTime += dt;
                if (Math.Abs(1 - x) <= SettlePositionEpsilon && dx * responseSeconds <= SettleVelocityEpsilon * 40)
                {
                    duration = stepTime;
                    break;
                }
            }

            if (maxDurationSeconds > 0)
            {
                duration = Math.Min(duration, maxDurationSeconds);
            }

            DurationSeconds = Math.Max(MinDurationSeconds, duration);
            for (int i = 0; i <= SampleCount; i++)
            {
                double t = DurationSeconds * i / SampleCount;
                _samples[i] = Evaluate(t, omega, dampingFraction) / Evaluate(DurationSeconds, omega, dampingFraction);
            }

            _samples[0] = 0;
            _samples[SampleCount] = 1;
        }

        public double ResponseSeconds { get; }

        public double DampingFraction { get; }

        public double DurationSeconds { get; }

        public override double Ease(double progress)
        {
            if (progress <= 0)
            {
                return 0;
            }

            if (progress >= 1)
            {
                return 1;
            }

            double position = progress * SampleCount;
            int index = (int)position;
            if (index >= SampleCount)
            {
                return 1;
            }

            double fraction = position - index;
            return _samples[index] + (_samples[index + 1] - _samples[index]) * fraction;
        }

        public TimeSpan Duration
        {
            get { return TimeSpan.FromSeconds(DurationSeconds); }
        }

        private static double Evaluate(double time, double omega, double damping)
        {
            if (damping < 1)
            {
                double omegaD = omega * Math.Sqrt(1 - damping * damping);
                double envelope = Math.Exp(-damping * omega * time);
                return 1 - envelope * (Math.Cos(omegaD * time) + (damping * omega / omegaD) * Math.Sin(omegaD * time));
            }

            return 1 - Math.Exp(-omega * time) * (1 + omega * time);
        }
    }
}
