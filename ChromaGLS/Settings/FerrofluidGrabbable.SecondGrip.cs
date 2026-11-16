using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGrabbable
    {
        private const float SecondaryGripFrequency = 6f;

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
        private int _secondaryDepthInput;
        private float _secondaryDepthHeldTime;
        private FerrofluidGrabTargetHistory _secondaryHistory = new FerrofluidGrabTargetHistory();

        internal bool HasSecondaryGrip => _secondaryAttachTransform != null;

        // A second hand grips the same body at its own anchor. The primary mass frame, pose,
        // velocity, and inputs are untouched; the grip adds only a torque about the pivot.
        private void AcquireSecondary(Transform attachTransform, Vector3 worldGrabPoint)
        {
            _secondaryAttachTransform = attachTransform;
            _secondaryBodyAnchor = transform.InverseTransformPoint(worldGrabPoint);

            // The pointer offset references the body's physical anchor point, not the rendered
            // grab position, so a stale render pose never displaces the grip.
            Vector3 actualPoint = _body.position + (_body.rotation * Vector3.Scale(_secondaryBodyAnchor, _body.transform.lossyScale));
            _secondaryGrabOffset = attachTransform.InverseTransformPoint(actualPoint);
            _secondarySmoothedTarget = actualPoint;
            _secondaryPreviousTarget = actualPoint;
            _secondaryRawTarget = actualPoint;
            _secondaryPreviousPivotTarget = actualPoint;
            _secondaryPreviousPivotTargetVelocity = Vector3.zero;
            _secondarySampleTime = Time.unscaledTime;
            _secondarySampleDeltaTime = 0f;
            _secondaryDepthInput = 0;
            _secondaryDepthHeldTime = 0f;
            _secondaryHistory.Clear();
        }

        internal void SetSecondaryGrabDepthInput(int direction)
        {
            direction = Mathf.Clamp(direction, -1, 1);
            if (direction != _secondaryDepthInput)
            {
                _secondaryDepthInput = direction;
                _secondaryDepthHeldTime = 0f;
            }
        }

        private void ClearSecondaryGrip()
        {
            _secondaryAttachTransform = null;
            _secondaryDepthInput = 0;
            _secondaryDepthHeldTime = 0f;
        }

        // Releases exactly the grip attached to the passed controller transform. Releasing the
        // primary while a second grip remains promotes that grip to primary, re-establishing the
        // pivot mass frame at its own anchor so the body keeps its pose and momentum.
        internal void ReleaseGrip(Transform attachTransform)
        {
            if (ReferenceEquals(attachTransform, _secondaryAttachTransform))
            {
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
            Vector3 localAnchor = _secondaryBodyAnchor;
            Vector3 grabOffset = _secondaryGrabOffset;
            Vector3 smoothedTarget = _secondarySmoothedTarget;
            Vector3 previousTarget = _secondaryPreviousTarget;
            Vector3 rawTarget = _secondaryRawTarget;
            float sampleTime = _secondarySampleTime;
            float sampleDeltaTime = _secondarySampleDeltaTime;
            int depthInput = _secondaryDepthInput;
            float depthHeldTime = _secondaryDepthHeldTime;
            Vector3 previousPivotTarget = _secondaryPreviousPivotTarget;
            Vector3 previousPivotTargetVelocity = _secondaryPreviousPivotTargetVelocity;
            Vector2 forceStick = _forceStick;
            Vector2 spinStick = _spinStick;
            FerrofluidGrabTargetHistory promotedHistory = _secondaryHistory;
            FerrofluidGrabTargetHistory previousHistory = _grabHistory;
            ClearSecondaryGrip();
            Release();
            AcquirePivot(promotedAttach, localAnchor);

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

        private void SampleSecondaryGrabTarget(float deltaTime, float sampleTime)
        {
            _secondaryRawTarget = _secondaryAttachTransform!.TransformPoint(_secondaryGrabOffset);
            _secondaryPreviousTarget = _secondarySmoothedTarget;
            _secondarySmoothedTarget = FerrofluidGrabPhysics.TrackGrabTarget(_secondaryPreviousTarget, _secondaryRawTarget, deltaTime);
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
            if (_secondaryAttachTransform == null || _secondaryDepthInput == 0)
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

            Vector3 worldShift = forward * delta;
            _secondaryGrabOffset += _secondaryAttachTransform.InverseTransformVector(worldShift);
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
            Vector3 desired = CalculateSecondaryTarget(sampleTime);
            Vector3 targetVelocity = (desired - _secondaryPreviousPivotTarget) / deltaTime;
            _secondaryPreviousPivotTarget = desired;
            _secondaryPreviousPivotTargetVelocity = targetVelocity;

            Vector3 scale = _body.transform.lossyScale;
            Vector3 lever = _body.rotation * (Vector3.Scale(_secondaryBodyAnchor, scale) - Vector3.Scale(_bodyAnchor, scale));
            Vector3 actualPoint = _body.position + (_body.rotation * Vector3.Scale(_secondaryBodyAnchor, scale));

            // The primary drive writes linear velocity before gravity integrates. Damping must
            // use relative grip motion, not that intermediate velocity.
            Vector3 torque = FerrofluidGrabPhysics.EvaluateSecondaryGripTorque(
                lever,
                desired - actualPoint,
                targetVelocity - _previousPivotTargetVelocity,
                Vector3.Cross(_body.angularVelocity, lever),
                _body.inertiaTensor,
                _body.rotation,
                _body.inertiaTensorRotation,
                deltaTime,
                _body.mass,
                SecondaryGripFrequency);
            if (torque != Vector3.zero)
                _body.AddTorque(torque, ForceMode.Force);
        }
    }
}
