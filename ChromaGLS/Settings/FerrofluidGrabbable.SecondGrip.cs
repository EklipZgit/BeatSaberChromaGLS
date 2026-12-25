using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGrabbable
    {
        private const float SecondaryGripFrequency = 6f;
        private const float GrabRecoverySeconds = 0.25f;

        private GripRecovery _primaryGripRecovery;
        private GripRecovery _secondaryGripRecovery;

        private Transform? _secondaryAttachTransform;
        private Vector3 _secondaryBodyAnchor;
        private Vector3 _secondaryGrabOffset;
        private Vector3 _secondarySmoothedTarget;
        private Vector3 _secondaryPreviousTarget;
        private Vector3 _secondaryRawTarget;
        private Vector3 _secondaryPreviousPivotTarget;
        private Vector3 _secondaryPreviousPivotTargetVelocity;
        private float _secondarySampleTime;
        private float _secondarySampleDeltaTime;
        private float _secondaryDepthInput;
        private float _secondaryDepthHeldTime;
        private Vector3 _sharedPrimaryOffset;
        private Vector3 _sharedSecondaryOffset;
        private FerrofluidGrabTargetHistory _secondaryHistory = new FerrofluidGrabTargetHistory();

        internal bool HasSecondaryGrip => _secondaryAttachTransform != null;

        // A second grip preserves the primary grip and motion. Resolve its anchor
        // in the physical pose so an older rendered pose cannot displace the grip.
        private void AcquireSecondary(Transform attachTransform, Vector3 worldGrabPoint)
        {
            _secondaryAttachTransform = attachTransform;
            _secondaryBodyAnchor = transform.InverseTransformPoint(worldGrabPoint);
            _sharedPrimaryOffset = Vector3.zero;
            _sharedSecondaryOffset = Vector3.zero;

            Vector3 actualPoint = _body.position + (_body.rotation * Vector3.Scale(_secondaryBodyAnchor, _body.transform.lossyScale));
            Vector3 primaryPoint = _body.position
                + (_body.rotation * Vector3.Scale(_bodyAnchor, _body.transform.lossyScale));

            // Both desired grips share the existing drive's tracking error on acquisition.
            Vector3 desiredPoint = actualPoint + (_previousPivotTarget - primaryPoint);
            _secondaryGrabOffset = attachTransform.InverseTransformPoint(desiredPoint);
            _secondaryGripRecovery.Begin(_secondaryGrabOffset - attachTransform.InverseTransformPoint(worldGrabPoint));
            _secondarySmoothedTarget = desiredPoint;
            _secondaryPreviousTarget = desiredPoint;
            _secondaryRawTarget = desiredPoint;
            _secondaryPreviousPivotTarget = desiredPoint;
            _secondaryPreviousPivotTargetVelocity = Vector3.zero;
            _secondarySampleTime = Time.unscaledTime;
            _secondarySampleDeltaTime = 0f;
            _secondaryDepthInput = 0f;
            _secondaryDepthHeldTime = 0f;
            _secondaryHistory.Clear();
        }

        internal void SetSecondaryGrabDepthInput(float input)
            => FerrofluidGrabPhysics.UpdateGrabDepthInput(input, ref _secondaryDepthInput, ref _secondaryDepthHeldTime);

        private void ClearSecondaryGrip()
        {
            _secondaryAttachTransform = null;
            _secondaryGripRecovery = default;
            _secondaryDepthInput = 0f;
            _secondaryDepthHeldTime = 0f;
            _sharedPrimaryOffset = Vector3.zero;
            _sharedSecondaryOffset = Vector3.zero;
        }

        // Releases exactly the grip attached to the passed controller transform. Releasing the
        // primary while a second grip remains promotes that grip to primary, moving the point
        // drive to its own anchor without changing the body's pose or momentum.
        internal void ReleaseGrip(Transform attachTransform)
        {
            if (ReferenceEquals(attachTransform, _secondaryAttachTransform))
            {
                _primaryGripRecovery.Add(_attachTransform!.InverseTransformVector(_sharedPrimaryOffset));
                TranslatePrimaryGrabTarget(_sharedPrimaryOffset);
                ClearSecondaryGrip();
                return;
            }

            if (!ReferenceEquals(attachTransform, _attachTransform))
                return;

            if (_secondaryAttachTransform == null)
            {
                Release();
                return;
            }

            Transform promotedAttach = _secondaryAttachTransform;
            _secondaryGripRecovery.Add(promotedAttach.InverseTransformVector(_sharedSecondaryOffset));
            TranslateSecondaryGrabTarget(_sharedSecondaryOffset);
            GripRecovery recovery = _secondaryGripRecovery;
            Vector3 localAnchor = _secondaryBodyAnchor;
            Vector3 grabOffset = _secondaryGrabOffset;
            Vector3 smoothedTarget = _secondarySmoothedTarget;
            Vector3 previousTarget = _secondaryPreviousTarget;
            Vector3 rawTarget = _secondaryRawTarget;
            float sampleTime = _secondarySampleTime;
            float sampleDeltaTime = _secondarySampleDeltaTime;
            float depthInput = _secondaryDepthInput;
            float depthHeldTime = _secondaryDepthHeldTime;
            Vector3 previousPivotTarget = _secondaryPreviousPivotTarget;
            Vector3 previousPivotTargetVelocity = _secondaryPreviousPivotTargetVelocity;
            Vector2 forceStick = _forceStick;
            Vector2 spinStick = _spinStick;
            FerrofluidGrabTargetHistory promotedHistory = _secondaryHistory;
            FerrofluidGrabTargetHistory previousHistory = _grabHistory;
            Vector3 heldSurfaceVelocity = _heldSurfaceVelocity;
            Vector3 heldSurfaceAngularVelocity = _heldSurfaceAngularVelocity;
            Vector3 heldPositionCorrection = _heldPositionCorrection;
            bool heldSurfaceMotionValid = _heldSurfaceMotionValid;
            ClearSecondaryGrip();
            Release();
            AcquirePivot(promotedAttach, localAnchor);
            _primaryGripRecovery = recovery;
            _heldPositionCorrection = heldPositionCorrection;
            if (heldSurfaceMotionValid)
            {
                _heldSurfaceVelocity = heldSurfaceVelocity;
                _heldSurfaceAngularVelocity = heldSurfaceAngularVelocity;
                _heldSurfaceMotionValid = true;
            }

            // Keep the surviving grip's samples and reuse the cleared primary history for
            // the next secondary grip.
            _grabHistory = promotedHistory;
            _secondaryHistory = previousHistory;

            // The promoted grip keeps its own pointer offset and filtered target history so the
            // tracker resumes where it was; held depth continues instead of restarting its ramp.
            _grabOffset = grabOffset;
            _smoothedGrabPosition = smoothedTarget;
            _previousGrabTarget = previousTarget;
            _rawGrabTarget = rawTarget;
            _grabSampleTime = sampleTime;
            _grabSampleDeltaTime = sampleDeltaTime;
            _grabDepthInput = depthInput;
            _grabDepthHeldTime = depthHeldTime;
            _forceStick = forceStick;
            _spinStick = spinStick;

            // UpdateGrabAnchor differentiates the desired target history; the promoted grip's
            // tracked desired position/velocity continue without a false acceleration kick.
            _previousPivotTarget = previousPivotTarget;
            _previousPivotTargetVelocity = previousPivotTargetVelocity;
        }

        private void SampleSecondaryGrabTarget(
            Vector3 rawTarget,
            Vector3 driveOffset,
            float rebase,
            float deltaTime,
            float sampleTime)
        {
            _secondaryRawTarget = rawTarget;
            Vector3 driveTarget = rawTarget + driveOffset;
            if (rebase > 0f)
            {
                _secondarySmoothedTarget = Vector3.LerpUnclamped(_secondarySmoothedTarget, driveTarget, rebase);
                _secondaryHistory.BlendToward(driveTarget, rebase);
            }

            _secondaryPreviousTarget = _secondarySmoothedTarget;
            _secondarySmoothedTarget = FerrofluidGrabPhysics.TrackGrabTarget(_secondaryPreviousTarget, driveTarget, deltaTime);
            _secondarySampleTime = sampleTime;
            _secondarySampleDeltaTime = deltaTime;
            _secondaryHistory.Record(_secondaryPreviousTarget, _secondarySmoothedTarget, sampleTime, deltaTime);
        }

        private Vector3 CalculateSecondaryTarget(float sampleTime)
        {
            return _secondaryHistory.Sample(sampleTime, _secondarySmoothedTarget);
        }

        private void AdvanceSecondaryGrabDepth(float deltaTime)
        {
            if (_secondaryAttachTransform == null || _secondaryDepthInput == 0f)
                return;

            Vector3 forward = _secondaryAttachTransform.forward;
            float depth = Mathf.Max(
                0f,
                Vector3.Dot(_secondaryAttachTransform.TransformPoint(_secondaryGrabOffset) - _secondaryAttachTransform.position, forward));
            float delta = FerrofluidGrabPhysics.EvaluateGrabDepthDelta(
                depth,
                _secondaryDepthInput,
                _secondaryDepthHeldTime,
                deltaTime);
            _secondaryDepthHeldTime = Mathf.Min(_secondaryDepthHeldTime + deltaTime, 0.5f);
            if (delta == 0f)
                return;

            TranslateSecondaryGrabTarget(forward * delta);
        }

        private void AdvanceGripRecovery(float deltaTime)
        {
            Vector3 primary = _primaryGripRecovery.Advance(deltaTime);
            if (primary != Vector3.zero)
                TranslatePrimaryGrabTarget(_attachTransform!.TransformVector(primary));

            Vector3 secondary = _secondaryGripRecovery.Advance(deltaTime);
            if (secondary != Vector3.zero)
                TranslateSecondaryGrabTarget(_secondaryAttachTransform!.TransformVector(secondary));
        }

        private void TranslatePrimaryGrabTarget(Vector3 worldShift)
        {
            _grabOffset += _attachTransform!.InverseTransformVector(worldShift);
            _smoothedGrabPosition += worldShift;
            _previousGrabTarget += worldShift;
            _rawGrabTarget += worldShift;
            _grabHistory.Translate(worldShift);
        }

        private void TranslateSecondaryGrabTarget(Vector3 worldShift)
        {
            _secondaryGrabOffset += _secondaryAttachTransform!.InverseTransformVector(worldShift);
            _secondarySmoothedTarget += worldShift;
            _secondaryPreviousTarget += worldShift;
            _secondaryRawTarget += worldShift;
            _secondaryHistory.Translate(worldShift);
        }

        // The second grip applies a bounded tangential force pair about the primary pivot: a
        // spring toward its own target, damped by the point's actual velocity. The component
        // along the grip-to-grip line is removed so hands never fight over spacing, and twist
        // about that line is left free by construction.
        private void UpdateSecondaryGrip(float sampleTime, float deltaTime)
        {
            // UpdateGrabAnchor projects both targets before this angular drive runs.
            Vector3 desired = CalculateSecondaryTarget(sampleTime) + _sharedSecondaryOffset;
            Vector3 targetVelocity = (desired - _secondaryPreviousPivotTarget) / deltaTime;
            _secondaryPreviousPivotTarget = desired;
            _secondaryPreviousPivotTargetVelocity = targetVelocity;

            Vector3 scale = _body.transform.lossyScale;
            Vector3 lever = _body.rotation * (Vector3.Scale(_secondaryBodyAnchor, scale) - Vector3.Scale(_bodyAnchor, scale));

            // Use relative grip motion so a common translation cannot create a damping torque.
            // The primary grip constrains rotation around its anchor, not around the free center of mass.
            Vector3 pivotToCenter = _freeCenterOfMass - Vector3.Scale(_bodyAnchor, scale);
            float offsetSquared = pivotToCenter.sqrMagnitude;
            float axial = _freeInertiaTensor.y;
            float transverse = axial + (_body.mass * offsetSquared);
            Quaternion pivotInertiaRotation = offsetSquared > .0000000001f
                ? Quaternion.FromToRotation(Vector3.up, pivotToCenter / Mathf.Sqrt(offsetSquared))
                : Quaternion.identity;
            Vector3 torque = FerrofluidGrabPhysics.EvaluateSecondaryGripTorque(
                lever,
                desired - _previousPivotTarget - lever,
                targetVelocity - _previousPivotTargetVelocity,
                Vector3.Cross(_body.angularVelocity, lever),
                new Vector3(transverse, axial, transverse),
                _body.rotation,
                pivotInertiaRotation,
                deltaTime,
                _body.mass,
                SecondaryGripFrequency);
            if (torque != Vector3.zero)
                _body.AddTorque(torque, ForceMode.Force);
        }

        private struct GripRecovery
        {
            private Vector3 _offset;
            private float _progress;

            internal void Begin(Vector3 offset)
            {
                _offset = offset;
                _progress = 0f;
            }

            internal void Add(Vector3 offset)
            {
                if (offset != Vector3.zero)
                    Begin((_offset * (1f - Mathf.SmoothStep(0f, 1f, _progress))) + offset);
            }

            internal Vector3 Advance(float deltaTime)
            {
                if (_offset == Vector3.zero)
                    return Vector3.zero;

                float previous = Mathf.SmoothStep(0f, 1f, _progress);
                _progress = Mathf.Min(1f, _progress + (deltaTime / GrabRecoverySeconds));
                Vector3 shift = _offset * (previous - Mathf.SmoothStep(0f, 1f, _progress));
                if (_progress >= 1f)
                    _offset = Vector3.zero;

                return shift;
            }
        }
    }
}
