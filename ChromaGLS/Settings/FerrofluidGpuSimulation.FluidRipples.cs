using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGpuSimulation
    {
        private const float FluidRippleSpacing = 0.15f;
        private const float FluidRippleTravelRate = 1.075f;
        private const float FluidRippleLaunchFront = 0.047f;
        private const float FluidRippleTravelLaps = 1.625f;
        private const float FluidRippleLifetimeSeconds = (2f * FluidRippleTravelLaps) / FluidRippleTravelRate;
        private const float FluidRippleMaximumWidthScale = 5f;
        private const int FluidRippleHistoryCapacity = 16;
        private const float FluidRippleHeightMultiplier = 3.3f;
        private const float FluidRippleMaximumAmplitude = 0.009f;
        private const float FluidRippleMinimumContactSpeed = 0.12f;
        private const float FluidRippleFullContactSpeed = 2.2f;
        private const float FluidGroundSpinRippleAmplitude = 0.0021f;
        private const float FluidGroundSpinInitialSpread = 0.5f;
        private const float FluidGroundSpinRippleLifetimeSeconds = 1.1f;
        private const float FluidWakeSpeedFraction = 0.12f;

        private static readonly int FluidRippleAId = Shader.PropertyToID("_FluidRippleA");
        private static readonly int FluidRippleBId = Shader.PropertyToID("_FluidRippleB");
        private static readonly int FluidRippleFrontsId = Shader.PropertyToID("_FluidRippleFronts");
        private static readonly int FluidRippleWidthsId = Shader.PropertyToID("_FluidRippleWidths");
        private static readonly int FluidRippleHistoryId = Shader.PropertyToID("_FluidRippleHistory");
        private static readonly int FluidRippleHistoryCountId = Shader.PropertyToID("_FluidRippleHistoryCount");
        private static readonly int FluidSpinWakeId = Shader.PropertyToID("_FluidSpinWake");

        private FluidRipple _latestFluidRipple;
        private FluidRipple _previousFluidRipple;
        private readonly FluidRipple[]? _fluidRippleHistory;
        private readonly Vector4[]? _fluidRippleHistoryUniforms;
        private int _fluidRippleHistoryCount;
        private Vector3? _pendingFluidContact;
        private Vector3 _pendingGroundSpinRipple;
        private Vector3 _fluidWakeWorldDirection;

        internal void RecordFluidContact(Vector3? contact) => _pendingFluidContact = contact;

        internal void RecordGroundSpinRipple(Vector3 direction) => _pendingGroundSpinRipple = direction;

        private void AdvanceFluidImpactRipples(Quaternion rotation, float scale, float deltaTime)
        {
            bool fromContact = _pendingFluidContact.HasValue;
            Vector3 kick = _pendingFluidContact ?? _pendingLinearKick;
            Vector3 groundSpinDirection = _pendingGroundSpinRipple;
            _pendingFluidContact = null;
            _pendingLinearKick = Vector3.zero;
            _pendingGroundSpinRipple = Vector3.zero;
            float impactSquared = kick.sqrMagnitude;
            float minimumSpeed = fromContact ? FluidRippleMinimumContactSpeed : 0.08f;
            bool startsRipple = impactSquared > minimumSpeed * minimumSpeed;
            bool groundSpin = !startsRipple && groundSpinDirection != Vector3.zero
                && _fluidRippleHistoryCount < FluidRippleHistoryCapacity - 2;
            bool hadHistory = _fluidRippleHistoryCount != 0;
            if (!_latestFluidRipple.IsActive && !_previousFluidRipple.IsActive && !hadHistory && !startsRipple && !groundSpin)
                return;

            // One unit of front travel spans half the circumference of the nominal fluid sphere.
            float spacing = FluidRippleSpacing / (0.5f * Mathf.PI * scale);
            _latestFluidRipple.Advance(deltaTime);
            _previousFluidRipple.Advance(deltaTime);
            if (hadHistory)
                AdvanceFluidRippleHistory(deltaTime);

            if (startsRipple || groundSpin)
            {
                float speed = groundSpin ? 0f : Mathf.Sqrt(impactSquared);
                Vector3 direction = Quaternion.Inverse(rotation) * (groundSpin ? groundSpinDirection : kick / speed);
                float amplitude = groundSpin ? FluidGroundSpinRippleAmplitude : Mathf.Min(FluidRippleMaximumAmplitude, 0.004f * (speed - minimumSpeed));
                float inverseWidthScale = 1f;
                if (fromContact && !groundSpin)
                {
                    float strength = Mathf.Pow(Mathf.InverseLerp(FluidRippleMinimumContactSpeed, FluidRippleFullContactSpeed, speed), 1.35f);
                    amplitude = FluidRippleMaximumAmplitude * strength;
                    inverseWidthScale = 1f / Mathf.Lerp(1.5f, 1f, strength);
                }

                fromContact |= groundSpin;
                if (_latestFluidRipple.IsActive && _latestFluidRipple.Age < 0.036f
                    && _latestFluidRipple.FromContact == fromContact
                    && _latestFluidRipple.GroundSpin == groundSpin
                    && Vector3.Dot(_latestFluidRipple.Direction, direction) > 0.8f)
                {
                    // HELL YEA BROTHERRRRRRRRRRRRR
                    if (!fromContact)
                    {
                        _latestFluidRipple.Amplitude = Mathf.Min(FluidRippleMaximumAmplitude, _latestFluidRipple.Amplitude + amplitude);
                    }
                    else if (amplitude > _latestFluidRipple.Amplitude)
                    {
                        _latestFluidRipple.Amplitude = amplitude;
                        _latestFluidRipple.InverseWidthScale = inverseWidthScale;
                    }
                }
                else if (TryRetainPreviousFluidRipple())
                {
                    _previousFluidRipple = _latestFluidRipple;
                    _latestFluidRipple = new FluidRipple
                    {
                        Direction = direction,
                        Amplitude = amplitude,
                        FromContact = fromContact,
                        GroundSpin = groundSpin,
                        InverseWidthScale = inverseWidthScale,
                    };
                }
            }

            SetFluidRippleVector(FluidRippleAId, _latestFluidRipple.GetField(scale, out float latestWidth));
            SetFluidRippleVector(FluidRippleBId, _previousFluidRipple.GetField(scale, out float previousWidth));
            SetFluidRippleVector(FluidRippleWidthsId, new Vector4(latestWidth, previousWidth, 0f, 0f));
            SetFluidRippleVector(FluidRippleFrontsId, new Vector4(
                _latestFluidRipple.Front,
                _previousFluidRipple.Front,
                spacing,
                1f / spacing));

            if (hadHistory || _fluidRippleHistoryCount != 0)
                PublishFluidRippleHistory(scale);
        }

        private bool TryRetainPreviousFluidRipple()
        {
            if (!_previousFluidRipple.IsActive || !_previousFluidRipple.FromContact)
                return true;

            // Preserve active contact waves even when rapid impacts fill the available history.
            if (_fluidRippleHistoryCount == FluidRippleHistoryCapacity)
                return false;

            _fluidRippleHistory![_fluidRippleHistoryCount++] = _previousFluidRipple;
            return true;
        }

        private void AdvanceFluidRippleHistory(float deltaTime)
        {
            FluidRipple[] history = _fluidRippleHistory!;
            int survivors = 0;
            for (int i = 0; i < _fluidRippleHistoryCount; i++)
            {
                FluidRipple ripple = history[i];
                ripple.Advance(deltaTime);
                if (ripple.IsActive)
                    history[survivors++] = ripple;
            }

            _fluidRippleHistoryCount = survivors;
        }

        private void PublishFluidRippleHistory(float scale)
        {
            FluidRipple[] history = _fluidRippleHistory!;
            Vector4[] uniforms = _fluidRippleHistoryUniforms!;
            for (int i = 0; i < _fluidRippleHistoryCount; i++)
            {
                FluidRipple ripple = history[i];
                uniforms[2 * i] = ripple.GetField(scale, out float inverseWidth);
                uniforms[(2 * i) + 1] = new Vector4(ripple.Front, inverseWidth, 0f, 0f);
            }

            if (_fluidRippleHistoryCount != 0)
                _surfaceMaterial.SetVectorArray(FluidRippleHistoryId, uniforms);

            _surfaceMaterial.SetFloat(FluidRippleHistoryCountId, _fluidRippleHistoryCount);
            RecordSnapshotFloat(_surfaceMaterial, FluidRippleHistoryCountId, _fluidRippleHistoryCount);
        }

        private void AdvanceFluidWake(Quaternion rotation, float scale, float deltaTime)
        {
            if (_fluidSpinFraction <= 0f)
            {
                if (_fluidWakeWorldDirection != Vector3.zero)
                {
                    _fluidWakeWorldDirection = Vector3.zero;
                    SetFluidRippleVector(FluidSpinWakeId, Vector4.zero);
                }

                return;
            }

            Vector3 axis = rotation * _fluidSpinAxis;
            Vector3 crest = Vector3.ProjectOnPlane(_fluidWakeWorldDirection, axis);
            if (crest.sqrMagnitude < 0.000001f)
                crest = Vector3.Cross(Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right, axis);

            // A slow traveling pattern stays readable even when the body itself turns many
            // degrees per display frame. Transport the crest when the spin axis changes.
            float turn = Vector3.Dot(_pendingPrimitiveAngularVelocity, axis) * FluidWakeSpeedFraction * deltaTime;
            _fluidWakeWorldDirection = Quaternion.AngleAxis(turn * Mathf.Rad2Deg, axis) * crest.normalized;
            Vector3 local = Quaternion.Inverse(rotation) * _fluidWakeWorldDirection;
            float amplitude = 0.0085f * scale * Mathf.Sqrt(_fluidSpinFraction);
            SetFluidRippleVector(FluidSpinWakeId, new Vector4(local.x, local.y, local.z, amplitude));
        }

        private void SetFluidRippleVector(int id, Vector4 value)
        {
            _surfaceMaterial.SetVector(id, value);
            RecordSnapshotVector(_surfaceMaterial, id, value);
        }

        private struct FluidRipple
        {
            internal Vector3 Direction;
            internal float Amplitude;
            internal float Age;
            internal float InverseWidthScale;
            internal bool FromContact;
            internal bool GroundSpin;

            internal bool IsActive => Amplitude > 0f;

            // Start clear of the contact patch so the first frame already shows a crest.
            internal float Front => FluidRippleLaunchFront + (Age * FluidRippleTravelRate);

            private float Lifetime => GroundSpin ? FluidGroundSpinRippleLifetimeSeconds : FluidRippleLifetimeSeconds;

            internal void Advance(float deltaTime)
            {
                if (!IsActive)
                    return;

                Age += deltaTime;
                if (Age >= Lifetime)
                    this = default;
            }

            internal Vector4 GetField(float scale, out float inverseWidth)
            {
                inverseWidth = InverseWidthScale;
                if (!IsActive)
                    return Vector4.zero;

                float progress = Age / Lifetime;
                float spread = GroundSpin ? Mathf.Lerp(FluidGroundSpinInitialSpread, 1f, progress) : progress;
                float width = Mathf.Lerp(1f, FluidRippleMaximumWidthScale * inverseWidth, spread);
                inverseWidth /= width;

                // Spread the crest's height over its wider profile before tapering the residual motion.
                float tail = Mathf.Min(1f, (1f - progress) * 4f);
                float height = Amplitude * scale * FluidRippleHeightMultiplier * tail * tail * (3f - (2f * tail)) / width;
                return new Vector4(Direction.x, Direction.y, Direction.z, height);
            }
        }
    }
}
