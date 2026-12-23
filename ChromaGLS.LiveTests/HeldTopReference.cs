using System;
using UnityEngine;

namespace ChromaGLS.LiveTests
{
    internal sealed class AxisMotion
    {
        private readonly Vector3 initial;
        private Vector3 previous;
        internal float PeakAngle { get; private set; }
        internal float PeakRate { get; private set; }
        internal float Path { get; private set; }

        internal AxisMotion(Vector3 spin) => initial = previous = spin.normalized;

        internal void Sample(Vector3 spin, float dt)
        {
            Vector3 direction = spin.normalized;
            float angle = Angle(previous, direction);
            PeakAngle = Mathf.Max(PeakAngle, Angle(initial, direction));
            PeakRate = Mathf.Max(PeakRate, angle / dt);
            Path += angle;
            previous = direction;
        }

        private static float Angle(Vector3 a, Vector3 b)
            => Mathf.Atan2(Vector3.Cross(a, b).magnitude, Vector3.Dot(a, b)) * Mathf.Rad2Deg;
    }

    internal static class HeldTopReference
    {
        internal const float SweepDistance = 0.35f;
        internal const float SettleSeconds = 0.35f;
        internal const float ComplianceMargin = 1.25f;

        internal static float Position(float t, float duration)
            => 0.5f * SweepDistance * (1f - Mathf.Cos(2f * Mathf.PI * Mathf.Clamp01(t / duration)));

        internal static AxisMotion Calculate(float mass, float inertia, Vector3 lever, Vector3 spin, float gravity, float duration, float step)
        {
            float radiusSquared = lever.sqrMagnitude;
            float transverseInertia = inertia + mass * radiusSquared;
            Vector3 radialSpin = ProjectOnLever(spin, lever);
            Vector3 momentum = inertia * radialSpin + transverseInertia * (spin - radialSpin);
            var motion = new AxisMotion(spin);
            int steps = Mathf.CeilToInt((duration + SettleSeconds) / step);
            for (int i = 0; i < steps; i++)
            {
                float time = i * step;
                // Evaluate the forcing on one side of the acceleration discontinuities.
                bool sweeping = time + step * 0.5f < duration;
                var a = Derivative(time, lever, momentum, sweeping);
                var b = Derivative(time + step * 0.5f, lever + a.Lever * (step * 0.5f), momentum + a.Momentum * (step * 0.5f), sweeping);
                var c = Derivative(time + step * 0.5f, lever + b.Lever * (step * 0.5f), momentum + b.Momentum * (step * 0.5f), sweeping);
                var d = Derivative(time + step, lever + c.Lever * step, momentum + c.Momentum * step, sweeping);
                lever += (a.Lever + 2f * (b.Lever + c.Lever) + d.Lever) * (step / 6f);
                momentum += (a.Momentum + 2f * (b.Momentum + c.Momentum) + d.Momentum) * (step / 6f);
                motion.Sample(AngularVelocity(lever, momentum), step);
            }
            return motion;

            Vector3 ProjectOnLever(Vector3 value, Vector3 r)
                => r * (Vector3.Dot(value, r) / radiusSquared);

            Vector3 AngularVelocity(Vector3 r, Vector3 h)
            {
                Vector3 parallel = ProjectOnLever(h, r);
                return parallel / inertia + (h - parallel) / transverseInertia;
            }

            (Vector3 Lever, Vector3 Momentum) Derivative(float t, Vector3 r, Vector3 h, bool sweeping)
            {
                float frequency = 2f * Mathf.PI / duration;
                float acceleration = sweeping ? SweepDistance * 0.5f * frequency * frequency * Mathf.Cos(frequency * t) : 0f;
                // About the translating pivot, gravity and the frame's inertial force act at the COM.
                Vector3 effectiveGravity = new Vector3(-acceleration, -gravity, 0f);
                return (Vector3.Cross(AngularVelocity(r, h), r), mass * Vector3.Cross(r, effectiveGravity));
            }
        }
    }
}
