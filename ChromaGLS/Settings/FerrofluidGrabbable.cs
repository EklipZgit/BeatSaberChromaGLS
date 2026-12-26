using System.Collections.Generic;
using UnityEngine;
#if PRE_V1_42_1
using FerroMaterial = UnityEngine.PhysicMaterial;
using FerroMaterialCombine = UnityEngine.PhysicMaterialCombine;
#else
using FerroMaterial = UnityEngine.PhysicsMaterial;
using FerroMaterialCombine = UnityEngine.PhysicsMaterialCombine;
#endif

namespace ChromaGLS.Settings
{
    // Drives one ferrofluid primitive as a dynamic rigidbody: pointer-trigger point-grab that hangs
    // and swings freely under gravity, release with retained motion, and the shared menu enclosure.
    internal sealed partial class FerrofluidGrabbable : MonoBehaviour
    {
        private const float GrabCorrectionStartDistance = 0.10f;
        private const float GrabCorrectionFullDistance = 1f;
        private const float GrabDriveJumpStartDistance = 0.20f;
        private const float GrabDriveJumpFullDistance = 0.25f;
        private const float SharedRepositionTolerance = 0.05f;
        private const float HeldSwingDampingRatio = 0.225f;
        private const float CubeFaceSettlingMaximumSpeed = 1.5f;
        private const float SupportContactGap = 0.002f;
        private const float GroundSpinRippleRadians = 8f * Mathf.PI;
        private const float GroundSpinRippleMinimumSpeed = 2f * Mathf.PI;
        private const float MaximumCubeCornerFriction = 0.05f;
        private const float MaximumCubeCornerSlidingGripMultiplier = 8f;
        private const float MaximumAngularSpeed = FerrofluidGrabPhysics.MaximumAngularSpeed;
        private const float SphereRollingDamping = 0.125f;
        private const float SphereFloorRollingDeceleration = .004f;

        private const float DefaultAngularDamping = 0f;
        private const float SphereWallRollingDamping = SphereRollingDamping;
        private const float SphereBounceTailStepRate = 240f;
        private const float SphereBounceTailDuration = 0.25f;
        private const float SphereBounceTailMaximumSpeed = 1.2f;
        private const float RollingContactGap = 0.01f;
        private const float FloorRestDuration = .25f;
        private const float FloorRestMaximumSpeed = .001f;
        private const float FloorRestMaximumSpin = .005f;
        private const float HeldSurfaceResponseSeconds = 0.045f;
        private const float MaxHeldSurfaceAcceleration = FerrofluidGrabPhysics.MaximumHeldSurfaceKick * 60f;

        private static readonly float CubeCornerFullGripSlipFraction = Mathf.Sin(8f * Mathf.Deg2Rad);

        private Rigidbody _body = null!;
        private FerrofluidGrabEnclosure _enclosure;
        private FerrofluidGrabShape _grabShape;
        private Transform? _attachTransform;
        private Rigidbody _anchorBody = null!;
        private ConfigurableJoint _joint = null!;
        private Vector3 _bodyAnchor;
        private Vector3 _freeCenterOfMass;
        private Vector3 _freeInertiaTensor;
        private Quaternion _freeInertiaRotation;
        private Vector3 _previousPivotTarget;
        private Vector3 _previousPivotTargetVelocity;
        private Vector3 _grabOffset;
        private Vector3 _smoothedGrabPosition;
        private Vector3 _previousGrabTarget;
        private Vector3 _rawGrabTarget;
        private Vector3 _previousGrabFramePosition;
        private Vector3 _grabFramePosition;
        private float _grabFrameDuration;
        private float _grabSampleTime;
        private float _grabSampleDeltaTime;
        private FerrofluidGrabTargetHistory _grabHistory = new FerrofluidGrabTargetHistory();
        private float _magnetHeightAmplification = 1f;
        private Vector2 _forceStick;
        private Vector2 _spinStick;
        private Quaternion _dominantPointerRotation = Quaternion.identity;
        private Vector3 _playerRight = Vector3.right;
        private float _spinRadius;
        private float _grabDepthInput;
        private float _grabDepthHeldTime;
        private float _heldSwingDampingForceScale;
        private float _gripMaximumForce;
        private FerrofluidGrabOwnership? _ownership;
        private Collider? _floorCollider;
        private BoxCollider _cubeCollider = null!;
        private FerroMaterial? _colliderMaterial;
        private FerroMaterial? _cornerMaterial;
        private FerroMaterial? _floorContactMaterial;
        private FerroMaterial? _sphereMaterial;
        private bool _cornerMaterialActive;
        private float _cubeFaceSlideFriction = FerrofluidGrabPhysics.DefaultCubeFloorFriction;
        private float _cubeFaceStaticFriction = FerrofluidGrabPhysics.DefaultCubeFloorStaticFriction;
        private float _baseCornerFriction = FerrofluidGrabPhysics.DefaultCubeCornerFriction;
        private float _appliedCornerFriction = FerrofluidGrabPhysics.DefaultCubeCornerFriction;
        private float _cubeSupportY = float.NegativeInfinity;
        private float _configuredRoundness = -1f;
        private float _incomingYVelocity;
        private float _incomingFloorContactYVelocity;
        private float _faceDampingStrength = FerrofluidGrabPhysics.DefaultCubeFaceDampingStrength;
        private float _faceDampingExponent = FerrofluidGrabPhysics.DefaultCubeFaceDampingExponent;
        private float _faceDampingStartAngle = FerrofluidGrabPhysics.DefaultCubeFaceDampingStartAngle;
        private bool _floorAssistanceEnabled = true;
        private float _sphereRestitution = FerrofluidGrabPhysics.SphereRestitution;
        private float _cubeRestitution = FerrofluidGrabPhysics.FloorRestitution;
        private float _wallRestitutionScale = FerrofluidGrabPhysics.DefaultWallRestitutionScale;
        private float _wallLockAngleDegrees = FerrofluidGrabPhysics.DefaultWallLockAngleDegrees;
        private float _wallFriction = FerrofluidGrabPhysics.WallFriction;
        private float _nativeBounceThreshold = 2f;
        private bool _pendingFloorContact;
        private bool _pendingFloorContactIsStay;
        private bool _otherUpwardSupport;
        private float _floorRestTime;
        private float _faceLandingStrength = FerrofluidGrabPhysics.DefaultCubeFaceLandingStrength;
        private SpinPhase _spinTestPhase = SpinPhase.Idle;
        private float _spinTestElapsed;
        private float _spinTestOmega;
        private GameObject? _spinAttach;
        private Vector3 _spinLiftStart;
        private Vector3 _spinLiftEnd;
        private GameObject? _physicsRoot;
        private GameObject? _colliderObject;
        private Collider? _bodyCollider;
        private FerrofluidPhysicsWorld? _world;
        private bool _worldRegistered;
        private float _physicsDeltaTime;
        private float _sphereBounceTailTime;
        private float _incomingSphereFloorGap;
#if !V1_29_1
        private volatile bool _skipSphereFloorContacts;
#endif
        private readonly List<PhysicsRenderPose> _physicsPoseHistory = new(24);
        private PhysicsRenderPose _renderPosePredecessor;
        private float _renderPredecessorDt;
        private bool _hasRenderPosePredecessor;
        private Vector3 _renderedBodyVelocity;
        private Vector3 _renderedBodyAngularVelocity;
        private Vector3 _surfaceLinearKick;
        private float _surfaceFluidGravity;
        private Vector3 _surfaceAngularKick;
        private Vector3 _queuedRippleContact;
        private Vector3 _groundSpinSupportNormal;
        private Vector3 _queuedGroundSpinRipple;
        private float _groundSpinRippleAngle;
        private bool _rippleContactThisStep;
        private bool _carriedRippleContact;
        private Vector3 _renderedCubeLinearKick;
        private Vector3 _renderedCubeAngularKick;
        private Vector3 _heldSurfaceTurn;
        private Vector3 _heldPositionCorrection;
        private Vector3 _heldSurfaceVelocity;
        private Vector3 _heldSurfaceAngularVelocity;
        private bool _heldSurfaceMotionValid;

        private enum SpinPhase : byte
        {
            Idle,
            Active,
        }

        internal bool IsHeld => _attachTransform != null;

        internal bool TrackRippleContacts { get; set; }

        internal float BoundingRadius => _grabShape.BoundingRadius;

        internal bool IsSpinTesting => _spinTestPhase != SpinPhase.Idle;

        internal bool UseHeldSurfaceMotion => IsHeld && !IsSpinTesting;

        private bool CanAssistSphereRebound => _floorAssistanceEnabled && _attachTransform == null && _spinTestPhase == SpinPhase.Idle;

        private bool HasBodyInput => _forceStick.sqrMagnitude > 0f || _spinStick.sqrMagnitude > 0f;

        // The desired pivot is filtered once per rendered frame, then resampled by physics.
        internal Vector3 GrabTarget => _smoothedGrabPosition;

        internal Vector3 LocalGrabAnchor => _bodyAnchor;

        internal float MagnetHeightAmplification => _magnetHeightAmplification;

        internal Vector3 BodyVelocity => _body.GetPointVelocity(_body.position);

        internal Vector3 BodyAngularVelocity => _body.angularVelocity;

        // Rendering consumes the interpolated velocities so the fluid sample aligns with the
        // interpolated pose. Physics keeps using the current body velocities above.
        internal Vector3 RenderedBodyVelocity => _world != null ? _renderedBodyVelocity : BodyVelocity;

        internal Vector3 RenderedBodyAngularVelocity => _world != null ? _renderedBodyAngularVelocity : BodyAngularVelocity;

        internal Vector3 SurfaceBodyVelocity => UseHeldSurfaceMotion ? _heldSurfaceVelocity : RenderedBodyVelocity;

        internal Vector3 SurfaceBodyAngularVelocity => UseHeldSurfaceMotion ? _heldSurfaceAngularVelocity : RenderedBodyAngularVelocity;

        internal float SurfaceFluidGravity => _surfaceFluidGravity;

        internal Rigidbody PhysicsBody => _body;

        internal Collider? BodyCollider => _bodyCollider;

        internal FerrofluidGrabShape GrabShape => _grabShape;

        internal bool OwnsColliderGameObject(GameObject candidate)
            => ReferenceEquals(candidate, _colliderObject);

        internal bool TryGetHandGrabPoint(Vector3 handPosition, out Vector3 grabPoint)
        {
            Vector3 localHand = transform.InverseTransformPoint(handPosition);
            Vector3 direction = localHand.sqrMagnitude > 0.00000001f
                ? -localHand.normalized
                : Vector3.forward;

            // Use the pointer's visible primitive surface, not the inset contact hull.
            FerrofluidSurfaceShape shape = _grabShape.IsSphere
                ? FerrofluidSurfaceShape.Sphere
                : FerrofluidSurfaceShape.RoundedCube;
            Vector3 localPoint = FerrofluidInteraction.EvaluateRayTarget(
                shape,
                localHand,
                direction,
                _configuredRoundness,
                out _);
            grabPoint = transform.TransformPoint(localPoint);
            return (grabPoint - handPosition).sqrMagnitude
                <= FerrofluidGrabPhysics.HandGrabDistance * FerrofluidGrabPhysics.HandGrabDistance;
        }

        internal void ConfigurePhysicsWorld(FerrofluidPhysicsWorld world)
            => _world = world;

        internal int EvaluatePhysicsSubsteps(float deltaTime)
        {
            int substeps = FerrofluidGrabPhysics.EvaluateTranslationalPhysicsSubsteps(BodyVelocity.magnitude, deltaTime);
            if (_grabShape.IsSphere)
            {
                // A spinning off-center grip needs smaller steps even though the sphere's collider does not.
                if (_attachTransform != null && _bodyAnchor != Vector3.zero)
                    return Mathf.Max(substeps, FerrofluidGrabPhysics.EvaluateCubePhysicsSubsteps(_body.angularVelocity.magnitude, deltaTime));

                if (!CanAssistSphereRebound)
                    return substeps;

                bool tailActive = _sphereBounceTailTime > 0f;
#if !V1_29_1
                if (!tailActive)
                {
                    float gap = _body.position.y - _enclosure.FloorY - _grabShape.Radius;
                    float incoming = BodyVelocity.y;
                    if (gap > 0f && incoming <= 0f && gap <= ((FerrofluidGrabPhysics.GravityMagnitude * deltaTime) - incoming) * deltaTime)
                    {
                        float impactSpeedSquared = FerrofluidGrabPhysics.EvaluateSphereFloorImpactSpeedSquared(incoming, gap);
                        float maxImpactSpeed = SphereBounceTailMaximumSpeed / FerrofluidGrabPhysics.SphereRestitution;
                        tailActive = impactSpeedSquared <= maxImpactSpeed * maxImpactSpeed;
                    }
                }
#endif
                return tailActive
                    ? Mathf.Max(substeps, Mathf.Max(1, Mathf.CeilToInt(deltaTime * SphereBounceTailStepRate)))
                    : substeps;
            }

            return Mathf.Max(substeps, FerrofluidGrabPhysics.EvaluateCubePhysicsSubsteps(_body.angularVelocity.magnitude, deltaTime));
        }

        internal void CapturePreviousPhysicsPose()
        {
            // A cube can still publish the last part of its contact kick as the render interval advances.
            _carriedRippleContact |= !_grabShape.IsSphere && _rippleContactThisStep;
            _rippleContactThisStep = false;
            PhysicsRenderPose previous = _physicsPoseHistory[_physicsPoseHistory.Count - 1];
            if (_world != null && !_grabShape.IsSphere)
            {
                // Any undisplayed part of the old interval is now behind the new render pose.
                AdvanceCubeSurfaceImpulse(previous.LinearSurfaceKick, previous.AngularSurfaceKick);
                _renderedCubeLinearKick = Vector3.zero;
                _renderedCubeAngularKick = Vector3.zero;
                previous.LinearSurfaceKick = Vector3.zero;
                previous.AngularSurfaceKick = Vector3.zero;
            }

            _hasRenderPosePredecessor = _attachTransform != null && _physicsPoseHistory.Count > 1;
            if (_hasRenderPosePredecessor)
            {
                _renderPosePredecessor = _physicsPoseHistory[_physicsPoseHistory.Count - 2];
                _renderPredecessorDt = _physicsDeltaTime;
            }

            _physicsPoseHistory.Clear();
            _physicsPoseHistory.Add(previous);
            _heldSurfaceTurn = Vector3.zero;
        }

        internal void CaptureCurrentPhysicsPose(float stepSeconds)
        {
            PhysicsRenderPose current = new(_body);
            if (TrackRippleContacts)
                AdvanceGroundSpinRipple(current.AngularVelocity, stepSeconds);

            PhysicsRenderPose previous = _physicsPoseHistory[_physicsPoseHistory.Count - 1];
            if (UseHeldSurfaceMotion)
            {
                // Accumulate actual rotation across substeps so a fast held turn cannot wrap at half a revolution.
                _heldSurfaceTurn += FerrofluidGrabPhysics.EvaluateAngularVelocity(previous.Rotation, current.Rotation, 1f);
            }
            else
            {
                Vector3 acceleration = (current.LinearVelocity - previous.LinearVelocity) / stepSeconds;
                Vector3 linearKick = -FerrofluidGpuSimulation.EvaluatePrimitiveFluidImpulseAcceleration(
                    acceleration,
                    out _surfaceFluidGravity) * stepSeconds;
                Vector3 angularKick = previous.AngularVelocity - current.AngularVelocity;
                if (_world != null && !_grabShape.IsSphere)
                {
                    current.LinearSurfaceKick = previous.LinearSurfaceKick + linearKick;
                    current.AngularSurfaceKick = previous.AngularSurfaceKick + angularKick;
                }
                else
                {
                    _surfaceLinearKick += linearKick;
                    _surfaceAngularKick += angularKick;
                }
            }

            _physicsPoseHistory.Add(current);
        }

        private void AdvanceCubeSurfaceImpulse(Vector3 linear, Vector3 angular)
        {
            _surfaceLinearKick += linear - _renderedCubeLinearKick;
            _surfaceAngularKick += angular - _renderedCubeAngularKick;
            _renderedCubeLinearKick = linear;
            _renderedCubeAngularKick = angular;
        }

        internal void CompleteSurfaceMotion(float stepSeconds)
        {
            if (!UseHeldSurfaceMotion)
            {
                _heldSurfaceMotionValid = false;
                _heldSurfaceVelocity = Vector3.zero;
                _heldSurfaceAngularVelocity = Vector3.zero;
                return;
            }

            // A held joint can briefly fight floor contact or another grip. Use the displacement
            // over the resolved step to distinguish a real swing from opposing solver impulses.
            Vector3 travel = _physicsPoseHistory[_physicsPoseHistory.Count - 1].Position - _physicsPoseHistory[0].Position;
            Vector3 velocity = (travel + _heldPositionCorrection) / stepSeconds;
            _heldPositionCorrection = Vector3.zero;
            Vector3 angularVelocity = _heldSurfaceTurn / stepSeconds;
            if (!_heldSurfaceMotionValid)
            {
                _heldSurfaceVelocity = velocity;
                _heldSurfaceAngularVelocity = angularVelocity;
                _heldSurfaceMotionValid = true;
                return;
            }

            float response = 1f - Mathf.Exp(-stepSeconds / HeldSurfaceResponseSeconds);
            Vector3 linearChange = (velocity - _heldSurfaceVelocity) * response;
            Vector3 angularChange = (angularVelocity - _heldSurfaceAngularVelocity) * response;
            FerrofluidGrabPhysics.LimitSurfaceVelocityChange(ref linearChange, ref angularChange, _spinRadius, MaxHeldSurfaceAcceleration * stepSeconds);
            _heldSurfaceVelocity += linearChange;
            _heldSurfaceAngularVelocity += angularChange;
            _surfaceLinearKick -= FerrofluidGpuSimulation.EvaluatePrimitiveFluidImpulseAcceleration(
                linearChange / stepSeconds,
                out _surfaceFluidGravity) * stepSeconds;
            _surfaceAngularKick -= angularChange;

            // Physics can run more than one step before the surface consumes the batch.
            FerrofluidGrabPhysics.LimitSurfaceVelocityChange(ref _surfaceLinearKick, ref _surfaceAngularKick, _spinRadius, FerrofluidGrabPhysics.MaximumHeldSurfaceKick);
        }

        internal bool TryTakeSurfaceImpulse(out Vector3 linear, out Vector3 angular)
        {
            linear = _surfaceLinearKick;
            angular = _surfaceAngularKick;
            _surfaceLinearKick = Vector3.zero;
            _surfaceAngularKick = Vector3.zero;
            return _world != null;
        }

        internal Vector3? TakeRippleContact()
        {
            Vector3 contact = _queuedRippleContact;
            bool touched = _rippleContactThisStep || _carriedRippleContact || contact != Vector3.zero;
            _queuedRippleContact = Vector3.zero;
            _carriedRippleContact = false;

            // Passive bodies get their waves from measured contacts. A rendered free-fall
            // velocity sample can otherwise launch a full-height wave before the floor is hit.
            bool driven = UseHeldSurfaceMotion || _forceStick.sqrMagnitude > 0f;
            return touched || !driven ? contact : null;
        }

        internal Vector3 TakeGroundSpinRipple()
        {
            Vector3 direction = _queuedGroundSpinRipple;
            _queuedGroundSpinRipple = Vector3.zero;
            return direction;
        }

        internal void RenderPhysicsPose(float alpha)
        {
            // Adjacent substep poses follow curved contact motion, and the captured angular
            // velocities keep the rotation direction correct when a single substep covers more
            // than a half turn, as a sphere at full spin does.
            float sample = alpha * (_physicsPoseHistory.Count - 1);
            int index = (int)sample;
            int next = Mathf.Min(index + 1, _physicsPoseHistory.Count - 1);
            float fraction = sample - index;
            PhysicsRenderPose from = _physicsPoseHistory[index];
            PhysicsRenderPose to = _physicsPoseHistory[next];
            if (!_grabShape.IsSphere)
            {
                // The tips receive each change in momentum at the same time as the displayed cube.
                AdvanceCubeSurfaceImpulse(
                    Vector3.LerpUnclamped(from.LinearSurfaceKick, to.LinearSurfaceKick, fraction),
                    Vector3.LerpUnclamped(from.AngularSurfaceKick, to.AngularSurfaceKick, fraction));
            }

            _renderedBodyVelocity = Vector3.LerpUnclamped(from.LinearVelocity, to.LinearVelocity, fraction);
            _renderedBodyAngularVelocity = Vector3.LerpUnclamped(from.AngularVelocity, to.AngularVelocity, fraction);
            Quaternion rotation = FerrofluidGrabPhysics.InterpolateSpinRotation(
                from.Rotation,
                to.Rotation,
                from.AngularVelocity,
                to.AngularVelocity,
                _physicsDeltaTime,
                fraction);
            Vector3 position = Vector3.LerpUnclamped(from.Position, to.Position, fraction);
            if (_attachTransform != null && fraction > 0f)
            {
                // Interpolate the grip point, not the origin of a swinging body.
                Vector3 anchor = Vector3.Scale(_bodyAnchor, _body.transform.lossyScale);
                Vector3 fromPivot = from.Position + (from.Rotation * anchor);
                Vector3 toPivot = to.Position + (to.Rotation * anchor);
                float travel = fraction;
                if (index > 0 || _hasRenderPosePredecessor)
                {
                    PhysicsRenderPose prior = index > 0
                        ? _physicsPoseHistory[index - 1]
                        : _renderPosePredecessor;
                    float timeRatio = index > 0
                        ? 1f
                        : _physicsDeltaTime / _renderPredecessorDt;
                    Vector3 priorPivot = prior.Position + (prior.Rotation * anchor);
                    Vector3 delta = toPivot - fromPivot;
                    float distanceSquared = delta.sqrMagnitude;
                    if (distanceSquared > .000000000001f)
                    {
                        // Use recent acceleration to vary the speed along the measured segment without overshooting it.
                        float bend = Mathf.Clamp(
                            .5f * Vector3.Dot(delta - ((fromPivot - priorPivot) * timeRatio), delta) / distanceSquared,
                            -1f,
                            1f);
                        travel += bend * fraction * (fraction - 1f);
                    }
                }

                position = Vector3.LerpUnclamped(fromPivot, toPivot, travel) - (rotation * anchor);
            }

            transform.SetPositionAndRotation(position, rotation);
        }

        private void RegisterPhysicsWorld()
        {
            if (_world == null || _worldRegistered)
                return;

            _world.Register(this);
            _worldRegistered = true;
        }

        private void UnregisterPhysicsWorld()
        {
            if (!_worldRegistered || _world == null)
                return;

            _world.Unregister(this);
            _worldRegistered = false;
        }

        internal void SampleGrabTarget(float deltaTime, float sampleTime)
        {
            if (_attachTransform == null || _spinTestPhase != SpinPhase.Idle)
                return;

            Vector3 previousRawTarget = _rawGrabTarget;
            _rawGrabTarget = _attachTransform.TransformPoint(_grabOffset);
            Vector3 bodyScale = _body.transform.lossyScale;
            Vector3 localAnchor = Vector3.Scale(_bodyAnchor, bodyScale);
            Quaternion rotation = _body.rotation;
            Vector3 bodyPosition = _body.position;
            Vector3 pivot = bodyPosition + (rotation * localAnchor);
            Vector3 gap = _rawGrabTarget - pivot;
            float correction = gap.sqrMagnitude > GrabCorrectionStartDistance * GrabCorrectionStartDistance
                ? Mathf.InverseLerp(GrabCorrectionStartDistance, GrabCorrectionFullDistance, gap.magnitude)
                : 0f;
            Transform? secondary = _secondaryAttachTransform;
            Vector3 secondaryTarget = Vector3.zero;
            if (secondary != null)
            {
                secondaryTarget = secondary.TransformPoint(_secondaryGrabOffset);
                if (correction > 0f)
                {
                    // Correct shared translation without pulling two conflicting grip targets through the joint.
                    Vector3 lever = rotation * Vector3.Scale(_secondaryBodyAnchor - _bodyAnchor, bodyScale);
                    Vector3 gapDifference = secondaryTarget - (_rawGrabTarget + lever);
                    correction *= 1f - Mathf.Clamp01(gapDifference.magnitude / SharedRepositionTolerance);
                }
            }

            Vector3 driveTarget = _rawGrabTarget;
            float rebase = 0f;
            if (correction > 0f)
            {
                // Keep regular hand motion in the joint. A large pointer jump and any gap
                // it leaves from an earlier sample close through the position correction.
                float jump = Vector3.Distance(_rawGrabTarget, previousRawTarget);
                float previousGap = Vector3.Distance(previousRawTarget, pivot);
                float jumpFraction = Mathf.InverseLerp(
                    GrabDriveJumpStartDistance,
                    GrabDriveJumpFullDistance,
                    Mathf.Max(jump, previousGap));
                Vector3 correctedPivot = CorrectGrabPosition(bodyPosition, rotation, localAnchor, gap, correction, sampleTime - _grabSampleTime);
                rebase = Mathf.SmoothStep(0f, 1f, jumpFraction);
                driveTarget = Vector3.LerpUnclamped(_rawGrabTarget, correctedPivot, rebase);
                if (rebase > 0f)
                {
                    _previousPivotTarget = Vector3.LerpUnclamped(_previousPivotTarget, driveTarget, rebase);
                    _previousPivotTargetVelocity *= 1f - rebase;
                    _smoothedGrabPosition = Vector3.LerpUnclamped(_smoothedGrabPosition, driveTarget, rebase);
                    _grabHistory.BlendToward(driveTarget, rebase);
                }
            }

            if (secondary != null)
                SampleSecondaryGrabTarget(secondaryTarget, driveTarget - _rawGrabTarget, rebase, deltaTime, sampleTime);

            _previousGrabTarget = _smoothedGrabPosition;
            _smoothedGrabPosition = FerrofluidGrabPhysics.TrackGrabTarget(_previousGrabTarget, driveTarget, deltaTime);
            if (sampleTime > _grabSampleTime)
            {
                _previousGrabFramePosition = _grabFramePosition;
                _grabFrameDuration = sampleTime - _grabSampleTime;
            }

            _grabFramePosition = transform.position;
            _grabSampleTime = sampleTime;
            _grabSampleDeltaTime = deltaTime;
            _grabHistory.Record(_previousGrabTarget, _smoothedGrabPosition, sampleTime, deltaTime);
        }

        private Vector3 CorrectGrabPosition(
            Vector3 bodyPosition,
            Quaternion rotation,
            Vector3 localAnchor,
            Vector3 gap,
            float correction,
            float frameSeconds)
        {
            Vector3 position = FerrofluidGrabPhysics.ClampEnclosurePosition(
                _enclosure,
                _grabShape,
                bodyPosition + (gap * correction),
                rotation);
            Vector3 shift = position - bodyPosition;
            Vector3 pivot = position + (rotation * localAnchor);

            Vector3 renderedPosition = CorrectRenderPosition(transform.position, transform.rotation);
            if (_world != null && frameSeconds > 0f && shift != Vector3.zero)
            {
                // The joint skips this distance. Sweep the collider before moving either end.
                Vector3 swingVelocity = (renderedPosition - _grabFramePosition) / frameSeconds;
                _world.TransferGrabSweep(this, bodyPosition, shift, swingVelocity, frameSeconds);
            }

            _body.position = position;
            _anchorBody.position = Vector3.LerpUnclamped(_anchorBody.position + shift, pivot, correction);

            if (_world == null)
                return pivot;

            // The stored poses move with the grip, so the fluid needs the skipped travel separately.
            _heldPositionCorrection += shift;

            // The render driver already ran this frame. Shift the visible grip and the poses
            // it interpolates, closing their remaining gap to the physical pivot as well.
            transform.position = renderedPosition;
            for (int i = 0; i < _physicsPoseHistory.Count; i++)
            {
                PhysicsRenderPose pose = _physicsPoseHistory[i];
                pose.Position = CorrectRenderPosition(pose.Position, pose.Rotation);
                _physicsPoseHistory[i] = pose;
            }

            if (_hasRenderPosePredecessor)
            {
                _renderPosePredecessor.Position = CorrectRenderPosition(
                    _renderPosePredecessor.Position,
                    _renderPosePredecessor.Rotation);
            }

            return pivot;

            Vector3 CorrectRenderPosition(Vector3 from, Quaternion orientation)
                => Vector3.LerpUnclamped(from + shift, pivot - (orientation * localAnchor), correction);
        }

        // Fixed substeps can precede the latest hand sample, so read the recorded trajectory
        // at the step's clock time instead of holding the newest target throughout the step.
        internal Vector3 CalculateGrabTarget(float sampleTime)
        {
            if (_spinTestPhase != SpinPhase.Idle)
                return _smoothedGrabPosition;

            return _grabHistory.Sample(sampleTime, _smoothedGrabPosition);
        }

        internal void Initialize(
            FerrofluidGrabEnclosure enclosure,
            bool sphere,
            FerroMaterial material,
            FerrofluidGrabOwnership? ownership = null)
        {
            _enclosure = enclosure;
            _ownership = ownership;

            // A managed world simulates proxy roots inside its own physics scene; the standalone
            // path keeps the body on this root so unmanaged validations behave as before.
            Transform physicsParent = transform;
            if (_world != null)
            {
                GameObject physicsRoot = new("ChromaGLS Ferrofluid Physics Body");
                physicsRoot.transform.SetPositionAndRotation(transform.position, transform.rotation);
                physicsRoot.transform.localScale = transform.lossyScale;
                _world.MoveRootToScene(physicsRoot);
                physicsRoot.AddComponent<CollisionRelay>().Initialize(this);
                _physicsRoot = physicsRoot;
                physicsParent = physicsRoot.transform;
            }

            _body = physicsParent.gameObject.AddComponent<Rigidbody>();
            _body.useGravity = false;
            _body.interpolation = _world != null
                ? RigidbodyInterpolation.None
                : RigidbodyInterpolation.Interpolate;

            // A 25 m/s throw tunnels through the static floor under ContinuousDynamic in native
            // validation; speculative contacts resolve it on the first contact step.
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _body.maxAngularVelocity = MaximumAngularSpeed;
#pragma warning disable CS0618 // Rigidbody.angularDrag spans every supported Unity version; angularDamping does not exist on the older game installs.
            _body.angularDrag = DefaultAngularDamping;
#pragma warning restore CS0618

            // The collider rides a child so the renderer's layer never has to change.
            GameObject colliderObject = new("ChromaGLS Ferrofluid Body Collider");
            colliderObject.layer = FerrofluidGrabPhysics.EnclosureLayer;
            colliderObject.transform.SetParent(physicsParent, false);
            colliderObject.transform.localPosition = Vector3.zero;
            colliderObject.transform.localRotation = Quaternion.identity;
            colliderObject.transform.localScale = Vector3.one;
            if (sphere)
            {
                // Maximum keeps the shared floor's lower bounce from averaging away the
                // sphere's rebound; friction still uses the original combine settings.
                _sphereMaterial = new FerroMaterial("ferrofluid sphere")
                {
                    dynamicFriction = material.dynamicFriction,
                    staticFriction = material.staticFriction,
                    frictionCombine = material.frictionCombine,
                    bounciness = FerrofluidGrabPhysics.SphereRestitution,
                    bounceCombine = FerroMaterialCombine.Maximum,
                    hideFlags = HideFlags.DontSave,
                };
                SphereCollider collider = colliderObject.AddComponent<SphereCollider>();
                _bodyCollider = collider;
                collider.radius = 0.5f;

                // The default skin can be thicker than a floor light and generate an early edge normal.
                collider.contactOffset = FerrofluidGrabPhysics.PrecisionContactOffset;
                collider.sharedMaterial = _sphereMaterial;

                _grabShape = FerrofluidGrabShape.ForSphere(0.5f * _body.transform.lossyScale.y);
            }
            else
            {
                _cubeCollider = colliderObject.AddComponent<BoxCollider>();
                _bodyCollider = _cubeCollider;
                _cubeCollider.sharedMaterial = material;
                SetCubeContactSize(0f);
                _colliderMaterial = material;
                _cornerMaterial = new FerroMaterial("ferrofluid cube corner")
                {
                    dynamicFriction = FerrofluidGrabPhysics.DefaultCubeCornerFriction,
                    staticFriction = FerrofluidGrabPhysics.DefaultCubeCornerFriction,
                    frictionCombine = FerroMaterialCombine.Minimum,
                    bounciness = FerrofluidGrabPhysics.FloorRestitution,
                    bounceCombine = FerroMaterialCombine.Average,
                    hideFlags = HideFlags.DontSave,
                };

                // Each cube owns its flat floor-contact material; the Multiply pair cancels the
                // floor coefficient so the slider value is the effective grip, letting face
                // slides exceed the shared Minimum cap without retuning shared materials.
                _floorContactMaterial = new FerroMaterial("ferrofluid cube floor")
                {
                    dynamicFriction = FerrofluidGrabPhysics.EvaluateCubeFloorMaterialFriction(FerrofluidGrabPhysics.DefaultCubeFloorFriction),
                    staticFriction = FerrofluidGrabPhysics.EvaluateCubeFloorMaterialFriction(FerrofluidGrabPhysics.DefaultCubeFloorStaticFriction),
                    frictionCombine = FerroMaterialCombine.Multiply,
                    bounciness = material.bounciness,
                    bounceCombine = material.bounceCombine,
                    hideFlags = HideFlags.DontSave,
                };
            }

            // A kinematic pivot body plus a free-rotation joint lets the clicked point hang under
            // gravity; the independent anchor never inherits the body's pose.
            GameObject anchorObject = new("ChromaGLS Ferrofluid Grab Anchor")
            {
                hideFlags = HideFlags.HideAndDontSave,
            };

            // Create the anchor's native body in its final scene so joint teardown and recreation stay safe.
            if (_world != null)
                _world.MoveRootToScene(anchorObject);
            _anchorBody = anchorObject.AddComponent<Rigidbody>();
            _anchorBody.useGravity = false;
            _anchorBody.isKinematic = true;
            _anchorBody.interpolation = RigidbodyInterpolation.None;
            _joint = physicsParent.gameObject.AddComponent<ConfigurableJoint>();
            _joint.autoConfigureConnectedAnchor = false;
            _joint.connectedBody = _anchorBody;

            // Let the drive act at the dynamic body's anchor even when the two anchors are apart.
            _joint.swapBodies = true;
            _joint.connectedAnchor = Vector3.zero;
            _joint.anchor = Vector3.zero;
            _joint.enableCollision = false;
            _joint.xMotion = ConfigurableJointMotion.Free;
            _joint.yMotion = ConfigurableJointMotion.Free;
            _joint.zMotion = ConfigurableJointMotion.Free;
            _joint.angularXMotion = ConfigurableJointMotion.Free;
            _joint.angularYMotion = ConfigurableJointMotion.Free;
            _joint.angularZMotion = ConfigurableJointMotion.Free;
            ClearPivotDrives();

            CaptureFreeMassProperties();
            _spinRadius = FerrofluidGrabPhysics.EvaluateSpinRadius(_grabShape);
            _colliderObject = colliderObject;
            _physicsDeltaTime = Time.fixedDeltaTime;
            _physicsPoseHistory.Clear();
            PhysicsRenderPose initial = new(_body);
            _physicsPoseHistory.Add(initial);
            _renderedBodyVelocity = initial.LinearVelocity;
            _renderedBodyAngularVelocity = initial.AngularVelocity;
#if !V1_29_1
            InitializeContactModification();
#endif

            RegisterPhysicsWorld();
        }

        // Exercise the first-use grip paths before input can see the new body. Do not advance physics.
        internal void WarmUpGrab()
        {
            Transform bodyTransform = transform;
            TryGetHandGrabPoint(bodyTransform.TransformPoint(Vector3.up), out Vector3 point);
            Vector3 anchorPosition = _anchorBody.position;
            Quaternion anchorRotation = _anchorBody.rotation;
            Acquire(bodyTransform, point);
            try
            {
                float deltaTime = Time.fixedDeltaTime;
                float sampleTime = Time.unscaledTime;
                SampleGrabTarget(deltaTime, sampleTime);
                AdvanceGrabDepth(deltaTime);
                AdvanceSecondaryGrabDepth(deltaTime);
                Vector3 grabOffset = _body.rotation * Vector3.Scale(_bodyAnchor, _body.transform.lossyScale);
                _ = ClampGrabPivot(CalculateGrabTarget(sampleTime), grabOffset);
            }
            finally
            {
                Release();
                _grabHistory.Clear();
                _joint.anchor = Vector3.zero;
                _anchorBody.position = anchorPosition;
                _anchorBody.rotation = anchorRotation;
            }
        }

        internal void SetMagnetHeightAmplification(float amplification) => _magnetHeightAmplification = amplification;

        internal void ConfigureFloorContact(Collider floorCollider)
        {
            _floorCollider = floorCollider;
#if !V1_29_1
            CacheFloorContactId(floorCollider);
#endif
        }

        internal void ConfigureContactPhysics(Config config)
        {
            _floorAssistanceEnabled = config.FerrofluidFloorAssistanceEnabled;
            _sphereRestitution = Mathf.Clamp01(config.FerrofluidSphereRestitution);
            _cubeRestitution = Mathf.Clamp01(config.FerrofluidCubeRestitution);
            _wallRestitutionScale = Mathf.Clamp(config.FerrofluidWallRestitutionScale, 0f, 1.5f);
            _wallLockAngleDegrees = Mathf.Clamp(config.FerrofluidWallLockAngle, 0f, 15f);
            _wallFriction = Mathf.Clamp01(config.FerrofluidWallFriction);
#if !V1_29_1
            CacheContactPhysicsValues();
#endif
            if (_grabShape.IsSphere)
            {
                if (_sphereMaterial != null)
                    _sphereMaterial.bounciness = _sphereRestitution;
                return;
            }

            if (_cornerMaterial != null)
                _cornerMaterial.bounciness = _cubeRestitution;
            if (_floorContactMaterial != null)
                _floorContactMaterial.bounciness = _cubeRestitution;

            _faceLandingStrength = Mathf.Clamp(config.FerrofluidCubeFaceLandingStrength, 0f, 1f);

            _faceDampingStrength = Mathf.Clamp(config.FerrofluidCubeFaceDampingStrength, 0f, 10f);
            _faceDampingExponent = Mathf.Clamp(config.FerrofluidCubeFaceDampingExponent, 0f, 6f);
            _faceDampingStartAngle = Mathf.Clamp(config.FerrofluidCubeFaceDampingStartAngle, 0f, 30f);

            // Cube-specific grip changes retune the owned materials without altering other bodies.
            _cubeFaceSlideFriction = Mathf.Clamp(config.FerrofluidCubeFloorFriction, 0f, FerrofluidGrabPhysics.MaximumCubeFloorFriction);
            _cubeFaceStaticFriction = Mathf.Clamp(config.FerrofluidCubeFloorStaticFriction, 0f, FerrofluidGrabPhysics.MaximumCubeFloorFriction);
            SetFaceFriction(1f);
#if !V1_29_1
            _cubeImpactRotationalResistance = config.FerrofluidCubeImpactRotationalResistance;
#if !PRE_V1_40_8
            _cubeImpactMaximumKickSpeed = config.FerrofluidCubeImpactMaximumKickSpeed;
#endif
#endif
            _baseCornerFriction = Mathf.Clamp(config.FerrofluidCubeCornerFriction, 0f, MaximumCubeCornerFriction);
            SetCornerFriction(_baseCornerFriction);
        }

        private void CaptureFreeMassProperties()
        {
            _freeCenterOfMass = _body.centerOfMass;
            _freeInertiaTensor = _body.inertiaTensor;
            _freeInertiaRotation = _body.inertiaTensorRotation;
            if (_grabShape.IsSphere)
                return;

            // Cubic symmetry makes the rounded shell isotropic at its center.
            _freeInertiaTensor = Vector3.one * FerrofluidGrabPhysics.EvaluateCubeShellInertia(_freeInertiaTensor);
            _freeInertiaRotation = Quaternion.identity;
            _body.inertiaTensor = _freeInertiaTensor;
            _body.inertiaTensorRotation = _freeInertiaRotation;
        }

        // The inset core has flat support faces and sharper corners than the surrounding liquid.
        internal void ConfigureCubeRoundness(float roundness)
        {
            if (_grabShape.IsSphere)
                return;
            if (_configuredRoundness == roundness)
                return;

            bool held = _attachTransform != null;
            Vector3 angularVelocity = _body.angularVelocity;
            Vector3 originVelocity = _body.GetPointVelocity(_body.position);

            SetCubeContactSize(roundness);
            _body.ResetInertiaTensor();
            CaptureFreeMassProperties();

            if (held)
            {
                float leverSquared = (_freeCenterOfMass - Vector3.Scale(_bodyAnchor, _body.transform.lossyScale)).sqrMagnitude;
                _heldSwingDampingForceScale = EvaluateHeldSwingForceScale(leverSquared);
            }

            _body.angularVelocity = angularVelocity;
#pragma warning disable CS0618 // Rigidbody.velocity spans every supported Unity version.
            _body.velocity = originVelocity - Vector3.Cross(angularVelocity, _body.position - _body.worldCenterOfMass);
#pragma warning restore CS0618
        }

        private void SetCubeContactSize(float roundness)
        {
            float halfExtent = FerrofluidContactGeometry.CalculateCubeCoreHalfExtent(roundness);
            _cubeCollider.size = Vector3.one * (2f * halfExtent);
            _configuredRoundness = roundness;
            _grabShape = FerrofluidGrabShape.ForBox(_body.transform.lossyScale * halfExtent);
        }

        private float EvaluateHeldSwingForceScale(float leverSquared)
        {
            float lever = Mathf.Sqrt(leverSquared);
            float inertiaCm = (_freeInertiaTensor.x + _freeInertiaTensor.y + _freeInertiaTensor.z) / 3f;
            float inertiaEffective = inertiaCm + (_body.mass * leverSquared);
            float gravitationalStiffness = _body.mass * FerrofluidGrabPhysics.GravityMagnitude * lever;
            float coefficient = 2f * HeldSwingDampingRatio * Mathf.Sqrt(inertiaEffective * gravitationalStiffness);
            return leverSquared > 0f ? coefficient / leverSquared : 0f;
        }

        // Corner tops keep low grip until an adjacent vertex reaches the floor.
        private void UpdateCornerContactMaterial(float deltaTime)
        {
            if (_grabShape.IsSphere)
                return;

            float supportY = Mathf.Max(_enclosure.FloorY, _cubeSupportY);
            _cubeSupportY = float.NegativeInfinity;
            bool held = _attachTransform != null;
            bool cornerTop = !held && _spinTestPhase == SpinPhase.Idle;
            FerroMaterial? flatContact = null;
            Vector3 bodyVelocity = BodyVelocity;
            if (cornerTop || held)
            {
                Quaternion inverse = Quaternion.Inverse(_body.rotation);
                float extent = FerrofluidGrabPhysics.EvaluateSupportExtentWithPoint(
                    _grabShape,
                    _body.rotation,
                    Vector3.down,
                    out Vector3 localSupportPoint);
                float gap = _body.position.y - _enclosure.FloorY - extent;
                float supportGap = _body.position.y - supportY - extent;

                // A grounded edge can sit nearly still while the center still moves fast, so the
                // quiet-landing gates read the support point's own incoming normal speed.
                Vector3 cornerLever = Vector3.Scale(localSupportPoint, _grabShape.HalfExtents * 2f);
                Vector3 worldCorner = _body.rotation * cornerLever;
                _incomingFloorContactYVelocity = bodyVelocity.y
                    + Vector3.Cross(_body.angularVelocity, worldCorner).y;
                if (cornerTop
                    && _floorAssistanceEnabled
                    && gap <= 0.002f
                    && _forceStick.sqrMagnitude == 0f
                    && _spinStick.sqrMagnitude == 0f
                    && Mathf.Abs(_incomingFloorContactYVelocity) <= 0.75f
                    && bodyVelocity.sqrMagnitude <= CubeFaceSettlingMaximumSpeed * CubeFaceSettlingMaximumSpeed)
                {
                    Vector3 candidate = FerrofluidGrabPhysics.EvaluateCubeFaceLandingAngularVelocity(
                        _body.rotation,
                        _body.angularVelocity,
                        deltaTime,
                        _faceLandingStrength);
                    if (candidate != _body.angularVelocity)
                        _body.angularVelocity = candidate;
                }

                Vector3 localUp = inverse * Vector3.up;
                float absX = Mathf.Abs(localUp.x);
                float absY = Mathf.Abs(localUp.y);
                float absZ = Mathf.Abs(localUp.z);
                Vector3 cornerClearances = 2f * Vector3.Scale(
                    new Vector3(absX, absY, absZ),
                    _grabShape.HalfExtents);
                Vector3 localSpin = inverse * _body.angularVelocity;
                cornerTop = cornerTop
                    && FerrofluidGrabPhysics.ShouldUseCubeCornerFriction(
                        _cornerMaterialActive,
                        supportGap,
                        cornerClearances,
                        localSpin);
                if (cornerTop)
                {
                    // Only spin that contributes to slip at the support raises the grip. Scale
                    // by tip speed so a fast, nearly aligned spin still travels on base grip.
                    Vector3 spinSlip = Vector3.ProjectOnPlane(Vector3.Cross(_body.angularVelocity, worldCorner), Vector3.up);
                    Vector3 slip = spinSlip + Vector3.ProjectOnPlane(bodyVelocity, Vector3.up);
                    float spinDrivenSlip = Mathf.Min(slip.magnitude, spinSlip.magnitude);
                    float fullGripSlip = localSpin.magnitude * _grabShape.BoundingRadius * CubeCornerFullGripSlipFraction;
                    float gripFraction = Mathf.Clamp01(spinDrivenSlip / fullGripSlip);
                    float sliding = gripFraction * gripFraction;
                    float grip = _baseCornerFriction * Mathf.Lerp(1f, MaximumCubeCornerSlidingGripMultiplier, sliding * sliding);
                    SetCornerFriction(Mathf.Min(grip, MaximumCubeCornerFriction));
                }

                bool heldEdge = held
                    && Mathf.Min(
                        cornerClearances.x,
                        Mathf.Min(cornerClearances.y, cornerClearances.z)) <= 0.004f;

                // Held faces and edges use the tuned floor grip. Free cubes keep the existing
                // near-flat condition so spinning corner tops retain their contact behavior.
                if (!cornerTop
                    && supportGap <= RollingContactGap
                    && (Mathf.Max(absX, Mathf.Max(absY, absZ)) >= 0.9848078f || heldEdge))
                {
                    // The higher face grip is for translation. Blend back to the existing grip
                    // when motion across the contact patch mainly comes from twisting in place.
                    float slideSpeedSquared = (bodyVelocity.x * bodyVelocity.x) + (bodyVelocity.z * bodyVelocity.z);
                    float twistSpeed = _body.angularVelocity.y * _grabShape.BoundingRadius;
                    float slideFraction = twistSpeed == 0f
                        ? 1f
                        : slideSpeedSquared / (slideSpeedSquared + (twistSpeed * twistSpeed));
                    SetFaceFriction(slideFraction);
                    flatContact = _floorContactMaterial;
                }
            }

            FerroMaterial? target = cornerTop
                ? _cornerMaterial
                : flatContact != null
                    ? flatContact
                    : _colliderMaterial;
            _cornerMaterialActive = cornerTop;
            if (_cubeCollider.sharedMaterial == target)
                return;

            _cubeCollider.sharedMaterial = target;
        }

        private void SetCornerFriction(float friction)
        {
            if (_appliedCornerFriction == friction)
                return;

            _cornerMaterial!.dynamicFriction = friction;
            _cornerMaterial.staticFriction = friction;
            _appliedCornerFriction = friction;
        }

        private void SetFaceFriction(float slideFraction)
        {
            FerroMaterial material = _floorContactMaterial!;
            float twist = FerrofluidGrabPhysics.CubeFaceTwistFriction;
            float dynamicFriction = FerrofluidGrabPhysics.EvaluateCubeFloorMaterialFriction(
                Mathf.Lerp(Mathf.Min(_cubeFaceSlideFriction, twist), _cubeFaceSlideFriction, slideFraction));
            float staticFriction = FerrofluidGrabPhysics.EvaluateCubeFloorMaterialFriction(
                Mathf.Lerp(Mathf.Min(_cubeFaceStaticFriction, twist), _cubeFaceStaticFriction, slideFraction));
            if (material.dynamicFriction != dynamicFriction)
                material.dynamicFriction = dynamicFriction;
            if (material.staticFriction != staticFriction)
                material.staticFriction = staticFriction;
        }

        private void OnCollisionEnter(Collision collision) => SnapFloorContact(collision, isStay: false);

        private void OnCollisionStay(Collision collision) => SnapFloorContact(collision, isStay: true);

        // Resolve owned-floor rebound and projection together after all supports are known.
        private void SnapFloorContact(Collision collision, bool isStay)
        {
#if FERROFLUID_CUBE_REPLAY && FERROFLUID_TWEAKS && V1_44_1
            CaptureCubeReplayContact(collision, isStay);
#endif
            if (TrackRippleContacts && collision.impulse.sqrMagnitude > 0f)
                SampleRippleContact(collision, isStay);

            bool held = _attachTransform != null;
            if (_spinTestPhase != SpinPhase.Idle || (_grabShape.IsSphere && (held || !_floorAssistanceEnabled)))
                return;

            // A quiet floor body must wake for an incoming rigidbody, even on a gentle side hit.
            if (!held
                && _floorAssistanceEnabled
                && _floorRestTime >= FloorRestDuration
                && collision.rigidbody != null
                && collision.relativeVelocity.sqrMagnitude > FloorRestMaximumSpeed * FloorRestMaximumSpeed)
            {
                _floorRestTime = 0f;
                _body.WakeUp();
            }

            bool configuredFloor = _floorCollider != null && collision.collider == _floorCollider;
            bool upward = false;
            for (int index = 0; index < collision.contactCount; index++)
            {
                ContactPoint contact = collision.GetContact(index);
                if (contact.normal.y <= 0.9f)
                    continue;

                upward = true;
                if (configuredFloor || _grabShape.IsSphere)
                    break;

                // Speculative contacts can be above an adjacent surface. Only a nearby upward
                // contact sets the support height for cube face and corner grip on the next step.
                if (contact.separation <= SupportContactGap)
                    _cubeSupportY = Mathf.Max(_cubeSupportY, contact.point.y);
            }

            if (!upward || held || !_floorAssistanceEnabled)
                return;
            if (!configuredFloor && _world != null)
                _otherUpwardSupport = true;
            if (!configuredFloor && (!_grabShape.IsSphere || collision.rigidbody != null))
                return;

            if (!configuredFloor)
            {
                RestoreSphereRebound(collision.collider);
                return;
            }

            if (_world != null)
            {
                _pendingFloorContact = true;
                _pendingFloorContactIsStay = isStay;
                return;
            }

            ResolveFloorContact(isStay);
        }

        private void SampleRippleContact(Collision collision, bool isStay)
        {
            float approach = isStay ? 0.35f : 0f;
            Vector3 impact = Vector3.zero;
            Vector3 relativeVelocity = collision.relativeVelocity;
            for (int index = 0; index < collision.contactCount; index++)
            {
                ContactPoint contact = collision.GetContact(index);
                Vector3 normal = contact.normal;
                if (normal.y > Mathf.Max(0.7f, _groundSpinSupportNormal.y) && contact.separation <= SupportContactGap)
                    _groundSpinSupportNormal = normal;

                float normalSpeed = Vector3.Dot(relativeVelocity, normal);
                if (normalSpeed <= approach)
                    continue;

                approach = normalSpeed;
                impact = -normal * approach;
            }

            RecordRippleContact(impact);
        }

        private void AdvanceGroundSpinRipple(Vector3 angularVelocity, float stepSeconds)
        {
            float speedSquared = angularVelocity.sqrMagnitude;
            if (speedSquared < GroundSpinRippleMinimumSpeed * GroundSpinRippleMinimumSpeed)
            {
                _groundSpinRippleAngle = 0f;
                return;
            }

            if (_groundSpinSupportNormal == Vector3.zero)
                return;

            _groundSpinRippleAngle += Mathf.Sqrt(speedSquared) * stepSeconds;
            if (_groundSpinRippleAngle < GroundSpinRippleRadians)
                return;

            _groundSpinRippleAngle -= GroundSpinRippleRadians;
            _queuedGroundSpinRipple = -_groundSpinSupportNormal;
        }

        private void RecordRippleContact(Vector3 impact)
        {
            _rippleContactThisStep = true;
            if (impact.sqrMagnitude > _queuedRippleContact.sqrMagnitude)
                _queuedRippleContact = impact;
        }

        private bool RestoreSphereRebound(Collider supportCollider)
        {
#pragma warning disable CS0618 // Rigidbody.velocity spans every supported Unity version.
            Vector3 velocity = _body.velocity;
#pragma warning restore CS0618
            float reboundVelocity;
#if !V1_29_1
            if (supportCollider == _floorCollider)
            {
                reboundVelocity = FerrofluidGrabPhysics.EvaluateSphereFloorReboundVelocity(
                    _incomingYVelocity,
                    velocity.y,
                    _incomingSphereFloorGap,
                    _nativeBounceThreshold,
                    _sphereRestitution);
            }
            else
#endif
            {
                FerroMaterial? supportMaterial = supportCollider.sharedMaterial;
                float restitution = supportMaterial != null
                    ? FerrofluidGrabPhysics.EvaluateSphereContactRestitution(supportMaterial.bounciness, _sphereRestitution)
                    : _sphereRestitution;
                reboundVelocity = FerrofluidGrabPhysics.EvaluateSphereSurfaceReboundVelocity(
                    _incomingYVelocity,
                    velocity.y,
                    _physicsDeltaTime,
                    _nativeBounceThreshold,
                    restitution);
            }

            if (reboundVelocity <= velocity.y)
                return false;

            velocity.y = reboundVelocity;
#pragma warning disable CS0618 // Rigidbody.velocity spans every supported Unity version.
            _body.velocity = velocity;
#pragma warning restore CS0618
            if (reboundVelocity <= SphereBounceTailMaximumSpeed)
                _sphereBounceTailTime = SphereBounceTailDuration;

            return true;
        }

        // Contact callbacks can arrive in either order. A light or another support
        // must not be penetrated by projecting the body down to the enclosure floor.
        internal void CompletePhysicsContacts()
        {
            if (_floorRestTime >= FloorRestDuration && _body.IsSleeping())
                return;

            if (_pendingFloorContact && !_otherUpwardSupport)
                ResolveFloorContact(_pendingFloorContactIsStay);
            else
                _floorRestTime = 0f;
        }

        private void ResolveFloorContact(bool isStay)
        {
#if !V1_29_1
            if (_skipSphereFloorContacts)
            {
                _floorRestTime = 0f;
                return;
            }
#endif
            if (_grabShape.IsSphere
                && _forceStick.sqrMagnitude == 0f
                && FerrofluidGrabPhysics.TryEvaluateSphereFloorStepRebound(
                    _incomingSphereFloorGap,
                    _incomingYVelocity,
                    _physicsDeltaTime,
                    _sphereRestitution,
                    out float reboundGap,
                    out float reboundVerticalVelocity,
                    out float reboundSpeed))
            {
                Vector3 position = _body.position;
                position.y = _enclosure.FloorY + _grabShape.Radius + reboundGap;
                _body.position = position;
#pragma warning disable CS0618 // Rigidbody.velocity spans every supported Unity version.
                Vector3 velocity = _body.velocity;
                velocity.y = reboundVerticalVelocity;
                _body.velocity = velocity;
#pragma warning restore CS0618
                if (reboundSpeed <= SphereBounceTailMaximumSpeed)
                    _sphereBounceTailTime = SphereBounceTailDuration;
                if (_world != null)
                    UpdateFloorRest(reboundGap);
                return;
            }

            float gap = _body.position.y - _enclosure.FloorY
                - FerrofluidGrabPhysics.EvaluateSupportExtent(_grabShape, _body.rotation, Vector3.down);
#pragma warning disable CS0618 // Rigidbody.velocity spans every supported Unity version.
            bool restoredSphereRebound = _grabShape.IsSphere && RestoreSphereRebound(_floorCollider!);
            float resolvedVerticalVelocity = _body.velocity.y;

            // Moving an already outgoing body down removes bounce height. Preserve
            // that native response while keeping resting and penetration corrections.
            // A restored sphere bounce must start at the floor, not repeatedly rebound in its contact margin.
            bool snap = FerrofluidGrabPhysics.ShouldSnapResolvedFloorContact(
                restoredSphereRebound,
                gap,
                _incomingYVelocity,
                resolvedVerticalVelocity,
                _physicsDeltaTime,
                isStay);
#pragma warning restore CS0618
            if (snap)
            {
                Vector3 position = _body.position;
                position.y = _enclosure.FloorY + FerrofluidGrabPhysics.EvaluateSupportExtent(_grabShape, _body.rotation, Vector3.down);
                _body.position = position;
                gap = 0f;
            }

            ApplyCubeFaceSettling(gap, _physicsDeltaTime);
            if (_world != null)
                UpdateFloorRest(gap);
        }

        private void UpdateFloorRest(float gap)
        {
            if (HasBodyInput
                || Mathf.Abs(gap) > .001f
                || BodyVelocity.sqrMagnitude > FloorRestMaximumSpeed * FloorRestMaximumSpeed
                || _body.angularVelocity.sqrMagnitude > FloorRestMaximumSpin * FloorRestMaximumSpin)
            {
                _floorRestTime = 0f;
                return;
            }

            _floorRestTime += _physicsDeltaTime;
            if (_floorRestTime < FloorRestDuration)
                return;

            // Applying custom gravity every step keeps a supported body awake even at equilibrium.
            _incomingYVelocity = 0f;
#if !V1_29_1
            _skipSphereFloorContacts = false;
#endif
            _body.Sleep();
        }

        // Speculative stays can occur above the floor. Ignore those and active input so settling
        // neither brakes an outbound bounce nor prevents an intentional push or spin-up.
        private void ApplyCubeFaceSettling(float gap, float deltaTime)
        {
            if (_grabShape.IsSphere
                || gap > 0.002f
                || _forceStick.sqrMagnitude > 0f
                || _spinStick.sqrMagnitude > 0f
                || Mathf.Abs(_incomingFloorContactYVelocity) > 0.75f
                || BodyVelocity.sqrMagnitude > CubeFaceSettlingMaximumSpeed * CubeFaceSettlingMaximumSpeed)
            {
                return;
            }

            float rate = FerrofluidGrabPhysics.EvaluateCubeFaceAngularDamping(
                _body.rotation,
                _body.angularVelocity,
                _faceDampingStrength,
                _faceDampingExponent,
                _faceDampingStartAngle);
            if (rate <= 0f)
                return;

            _body.angularVelocity = FerrofluidGrabPhysics.EvaluateCubeFaceSettlingAngularVelocity(
                _body.rotation,
                _body.angularVelocity,
                rate,
                deltaTime);
        }

        internal void SetControllerInput(
            Vector2 forceStick,
            Vector2 spinStick,
            Quaternion dominantPointerRotation,
            Vector3 playerRight)
        {
            _forceStick = forceStick;
            _spinStick = spinStick;
            _dominantPointerRotation = dominantPointerRotation;
            _playerRight = playerRight;
        }

        internal void SetGrabDepthInput(float input)
            => FerrofluidGrabPhysics.UpdateGrabDepthInput(input, ref _grabDepthInput, ref _grabDepthHeldTime);

        // The clicked surface point is the grab anchor; gravity swings the body around it.
        internal void Acquire(Transform attachTransform, Vector3 worldGrabPoint)
        {
            if (_attachTransform == null || _spinTestPhase != SpinPhase.Idle)
            {
                StopSpinTest();
                AcquirePivot(attachTransform, transform.InverseTransformPoint(worldGrabPoint));
                _primaryGripRecovery.Begin(_grabOffset - attachTransform.InverseTransformPoint(worldGrabPoint));
                return;
            }

            // A different attach transform while held is a second grip on the same body; the same
            // attach cannot add a duplicate grip.
            if (!ReferenceEquals(attachTransform, _attachTransform) && _secondaryAttachTransform == null)
                AcquireSecondary(attachTransform, worldGrabPoint);
        }

#pragma warning disable CS0618 // Rigidbody.velocity spans every supported Unity version.
        private void AcquirePivot(Transform attachTransform, Vector3 localAnchor)
        {
            Vector3 initialSurfaceVelocity = SurfaceBodyVelocity;
            Vector3 initialSurfaceAngularVelocity = SurfaceBodyAngularVelocity;
            _attachTransform = attachTransform;
            _heldSurfaceMotionValid = true;
            _heldSurfaceVelocity = initialSurfaceVelocity;
            _heldSurfaceAngularVelocity = initialSurfaceAngularVelocity;
            _bodyAnchor = localAnchor;
            Vector3 scaledLocalAnchor = Vector3.Scale(_bodyAnchor, _body.transform.lossyScale);

            // The kinematic anchor starts at the body's actual physical anchor so acquiring a
            // rendered-pose grab point never snaps the body toward a stale transform.
            Vector3 actualPivot = _body.position + (_body.rotation * scaledLocalAnchor);
            _freeCenterOfMass = _body.centerOfMass;
            _freeInertiaTensor = _body.inertiaTensor;
            _freeInertiaRotation = _body.inertiaTensorRotation;
            _previousPivotTarget = actualPivot;
            _previousPivotTargetVelocity = Vector3.zero;
            _hasRenderPosePredecessor = false;
            _grabOffset = attachTransform.InverseTransformPoint(actualPivot);
            _primaryGripRecovery = default;
            _smoothedGrabPosition = actualPivot;
            _previousGrabTarget = actualPivot;
            _rawGrabTarget = actualPivot;
            _grabFramePosition = transform.position;
            _previousGrabFramePosition = _grabFramePosition;
            _grabFrameDuration = 0f;
            _grabSampleTime = Time.unscaledTime;
            _grabSampleDeltaTime = 0f;
            _grabHistory.Clear();
            _forceStick = Vector2.zero;
            _spinStick = Vector2.zero;
            _grabDepthInput = 0f;
            _grabDepthHeldTime = 0f;
            _anchorBody.position = actualPivot;
            _anchorBody.rotation = _body.rotation;
            _joint.anchor = _bodyAnchor;

            // Solve the elastic grip and the contacts together, at the actual surface point.
            const float gripFrequency = 80f;
            float omega = 2f * Mathf.PI * gripFrequency;
            _gripMaximumForce = _body.mass * FerrofluidGrabPhysics.MaximumGrabAcceleration;
            JointDrive drive = new()
            {
                positionSpring = _body.mass * omega * omega,
                positionDamper = 2f * _body.mass * omega,
                maximumForce = _gripMaximumForce,
            };
            _joint.xDrive = drive;
            _joint.yDrive = drive;
            _joint.zDrive = drive;

            // Free angular axes leave twist about the pivot-to-center line undamped.
            // The swing damper acts only on the tangential motion of the real center of mass.
            float leverSquared = (scaledLocalAnchor - _freeCenterOfMass).sqrMagnitude;
            _heldSwingDampingForceScale = EvaluateHeldSwingForceScale(leverSquared);
            if (_world == null)
                _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.WakeUp();
        }

        // Debug spin test: grab the physical top-face point, lift to clear the floor, spin about
        // world-up for two seconds, then hover so the fluid recovery is observable. Session-only.
        internal bool StartSpinTest(float rotationsPerSecond)
        {
            if (_attachTransform != null && _spinTestPhase == SpinPhase.Idle)
                return false;

            StopSpinTest();
            _body.rotation = Quaternion.Euler(0f, _body.rotation.eulerAngles.y, 0f);
            _body.rotation = Quaternion.Euler(0f, _body.rotation.eulerAngles.y, 0f);
            Vector3 topPoint = _body.position + (_body.rotation * new Vector3(0f, 0.5f * _body.transform.lossyScale.y, 0f));
            _spinAttach = new GameObject("ChromaGLS Spin Attach")
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            _spinAttach.transform.position = topPoint;
            _spinTestOmega = Mathf.PI * 2f * rotationsPerSecond;
            _spinTestElapsed = 0f;
            _spinLiftStart = topPoint;
            _spinLiftEnd = new Vector3(topPoint.x, _enclosure.FloorY + 0.305f + _body.transform.lossyScale.y, topPoint.z);
            AcquirePivot(_spinAttach.transform, new Vector3(0f, 0.5f, 0f));
            _spinTestPhase = SpinPhase.Active;
            return true;
        }

        internal void StopSpinTest()
        {
            _spinTestPhase = SpinPhase.Idle;
            if (_spinAttach == null)
                return;

            Release();
            Destroy(_spinAttach);
            _spinAttach = null;
        }

        private void UpdateSpinTest(float deltaTime)
        {
            _spinTestElapsed += deltaTime;
            Vector3 target = _spinTestElapsed < 0.3f
                ? Vector3.Lerp(_spinLiftStart, _spinLiftEnd, _spinTestElapsed / 0.3f)
                : _spinLiftEnd;
            _spinAttach!.transform.position = target;
            _smoothedGrabPosition = target;
            if (_spinTestElapsed >= 0.8f && _spinTestElapsed < 2.8f)
                _body.angularVelocity = new Vector3(0f, _spinTestOmega, 0f);
            else if (_spinTestElapsed >= 2.8f)
                _body.angularVelocity = Vector3.zero;
        }

        // SampleGrabTarget has applied this frame's position correction. The displayed
        // motion includes that displacement even when the solver's velocity is zero.
        internal void ReleaseFromTrigger()
        {
            if (_grabFrameDuration > 0f)
            {
                Vector3 velocity = (_grabFramePosition - _previousGrabFramePosition) / _grabFrameDuration;
                _body.velocity += velocity - BodyVelocity;
            }

            Release();
        }

        internal void Release()
        {
            _primaryGripRecovery = default;
            _heldPositionCorrection = Vector3.zero;
            _heldSurfaceMotionValid = false;
            _heldSurfaceVelocity = Vector3.zero;
            _heldSurfaceAngularVelocity = Vector3.zero;
            ClearSecondaryGrip();
            _forceStick = Vector2.zero;
            _spinStick = Vector2.zero;
            _grabDepthInput = 0f;
            _grabDepthHeldTime = 0f;
            _heldSwingDampingForceScale = 0f;
            if (_attachTransform == null)
                return;

            _grabFrameDuration = 0f;
            ClearPivotDrives();
            _attachTransform = null;
            if (_world == null)
                _body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        internal void ApplyGrabSweepContact(Vector3 point, Vector3 normal, Vector3 swingVelocity, float remainingSeconds)
        {
            float closing = Vector3.Dot(swingVelocity - _body.GetPointVelocity(point), normal);
            if (closing <= 0f)
                return;

            if (TrackRippleContacts)
                RecordRippleContact(-normal * closing);

            Vector3 arm = Vector3.Cross(point - _body.worldCenterOfMass, normal);
            Vector3 inertia = _body.inertiaTensor;
            Vector3 angularPerImpulse = FerrofluidGrabPhysics.EvaluateInertiaTorque(
                arm,
                _body.rotation,
                _body.inertiaTensorRotation,
                new Vector3(1f / inertia.x, 1f / inertia.y, 1f / inertia.z));
            float inverseMass = 1f / _body.mass;
            float impulse = closing / (inverseMass + Vector3.Dot(arm, angularPerImpulse));
            Vector3 velocityChange = normal * (impulse * inverseMass);
            _body.velocity += velocityChange;
            _body.angularVelocity = Vector3.ClampMagnitude(_body.angularVelocity + (angularPerImpulse * impulse), _body.maxAngularVelocity);

            if (IsHeld)
                return;

            // Continue through the unused part of the sweep so a struck body does not start
            // the next physics step behind the hand that just passed through it.
            Vector3 from = _body.position;
            Quaternion rotation = _body.rotation;
            Vector3 destination = FerrofluidGrabPhysics.ClampEnclosurePosition(
                _enclosure,
                _grabShape,
                from + (velocityChange * remainingSeconds),
                rotation);
            Vector3 displacement = destination - from;
            float length = displacement.magnitude;
            if (length <= 0f)
                return;

            Vector3 direction = displacement / length;
            if (_body.SweepTest(direction, out RaycastHit obstruction, length, QueryTriggerInteraction.Ignore))
                displacement = direction * obstruction.distance;

            _body.position = from + displacement;
            transform.position += displacement;
            for (int i = 0; i < _physicsPoseHistory.Count; i++)
            {
                PhysicsRenderPose pose = _physicsPoseHistory[i];
                pose.Position += displacement;
                _physicsPoseHistory[i] = pose;
            }
        }

        private void ClearPivotDrives()
        {
            _joint.xDrive = default;
            _joint.yDrive = default;
            _joint.zDrive = default;
        }

        // The canonical grab target is filtered once per rendered frame by SampleGrabTarget; the
        // joint anchor resamples that same trajectory at this step's clock, then clamps.
        private void UpdateGrabAnchor(float sampleTime, float deltaTime)
        {
            Vector3 desired = CalculateGrabTarget(sampleTime);
            if (_secondaryAttachTransform != null)
            {
                Vector3 rawPrimary = desired;
                Vector3 rawSecondary = CalculateSecondaryTarget(sampleTime);
                Vector3 physicalLever = _body.rotation * Vector3.Scale(
                    _secondaryBodyAnchor - _bodyAnchor,
                    _body.transform.lossyScale);
                FerrofluidGrabPhysics.ProjectSharedGrabTargets(
                    rawPrimary,
                    rawSecondary,
                    physicalLever,
                    out desired,
                    out Vector3 secondaryTarget);
                _sharedPrimaryOffset = desired - rawPrimary;
                _sharedSecondaryOffset = secondaryTarget - rawSecondary;
            }

            Vector3 grabOffset = _body.rotation * Vector3.Scale(_bodyAnchor, _body.transform.lossyScale);
            UpdateGripForceLimit(grabOffset);
            Vector3 targetPivot = ClampGrabPivot(desired, grabOffset);
            Vector3 targetVelocity = (desired - _previousPivotTarget) / deltaTime;
            _previousPivotTarget = desired;
            _previousPivotTargetVelocity = targetVelocity;

            _anchorBody.MovePosition(targetPivot);
        }

        private Vector3 ClampGrabPivot(Vector3 desired, Vector3 grabOffset)
            => FerrofluidGrabPhysics.ClampEnclosureWallPosition(
                _enclosure,
                _grabShape,
                desired - grabOffset,
                _body.rotation) + grabOffset;

        private void UpdateGripForceLimit(Vector3 grabOffset)
        {
            Vector3 spin = _body.angularVelocity;
            Vector3 lever = grabOffset - (_body.rotation * _freeCenterOfMass);
            float centripetalAcceleration = Vector3.Cross(spin, Vector3.Cross(spin, lever)).magnitude;
            float force = _body.mass * Mathf.Max(FerrofluidGrabPhysics.MaximumGrabAcceleration, 2f * centripetalAcceleration);
            if (force == _gripMaximumForce)
                return;

            // A fast swing needs enough force to keep the grabbed point on the joint.
            _gripMaximumForce = force;
            JointDrive drive = _joint.xDrive;
            drive.maximumForce = force;
            _joint.xDrive = drive;
            _joint.yDrive = drive;
            _joint.zDrive = drive;
        }

        private void FixedUpdate()
        {
            if (_world == null)
                AdvancePhysics(Time.fixedDeltaTime, Time.fixedUnscaledTime);
        }

        // Physics steps resample the filtered trajectory at the step's own clock so the joint
        // anchor matches the rendered sample's age instead of holding the last render value.
        internal void AdvancePhysics(float deltaTime, float sampleTime)
        {
            _physicsDeltaTime = deltaTime;
            _groundSpinSupportNormal = Vector3.zero;
#if !V1_29_1
            _contactDeltaTime = deltaTime;
#endif
            if (_sphereBounceTailTime > 0f)
                _sphereBounceTailTime = Mathf.Max(0f, _sphereBounceTailTime - deltaTime);
            _pendingFloorContact = false;
            _otherUpwardSupport = false;
            if (_floorRestTime >= FloorRestDuration)
            {
                if (_floorAssistanceEnabled && !HasBodyInput && _attachTransform == null && _body.IsSleeping())
                    return;

                _floorRestTime = 0f;
            }

            if (_spinTestPhase != SpinPhase.Idle)
                UpdateSpinTest(deltaTime);
            if (_attachTransform != null && _spinTestPhase == SpinPhase.Idle)
            {
                AdvanceGrabDepth(deltaTime);
                AdvanceSecondaryGrabDepth(deltaTime);
                AdvanceGripRecovery(deltaTime);
            }

            if (_attachTransform != null)
            {
                UpdateGrabAnchor(sampleTime, deltaTime);
                if (_secondaryAttachTransform != null)
                    UpdateSecondaryGrip(sampleTime, deltaTime);
            }

            _body.AddForce(0f, -FerrofluidGrabPhysics.GravityMagnitude, 0f, ForceMode.Acceleration);
            if (_attachTransform != null && _spinTestPhase == SpinPhase.Idle)
            {
                Vector3 lever = _body.rotation * (_freeCenterOfMass - Vector3.Scale(_bodyAnchor, _body.transform.lossyScale));
                Vector3 dampingForce = FerrofluidGrabPhysics.EvaluatePivotSwingDampingForce(lever, _body.angularVelocity, _heldSwingDampingForceScale);
                _body.AddTorque(Vector3.Cross(lever, dampingForce), ForceMode.Force);
            }

            if (_spinTestPhase == SpinPhase.Idle)
                ApplyControllerInput();

            Vector3 originVelocity = BodyVelocity;
            Vector3 position = _body.position;
            Vector3 velocity = originVelocity;
#if V1_29_1
            const bool analyticWalls = true;
#else
            bool analyticWalls = _world == null;
#endif
            if (analyticWalls)
            {
                Vector3 pendingVelocityDelta = Vector3.down * (FerrofluidGrabPhysics.GravityMagnitude * deltaTime);
                FerrofluidGrabPhysics.EnforceEnclosureFromMassFrame(
                    _enclosure,
                    _grabShape,
                    _body.position,
                    _body.rotation,
                    originVelocity,
                    _body.angularVelocity,
                    _body.centerOfMass,
                    pendingVelocityDelta,
                    deltaTime,
                    FerrofluidGrabPhysics.EvaluateWallRestitution(
                        _grabShape.IsSphere ? _sphereRestitution : _cubeRestitution,
                        _wallRestitutionScale),
                    _wallLockAngleDegrees,
                    out position,
                    out velocity);
                if (TrackRippleContacts && velocity != originVelocity)
                {
                    Vector3 outward = (originVelocity - velocity).normalized;
                    RecordRippleContact(outward * Mathf.Max(0f, Vector3.Dot(originVelocity, outward)));
                }

                if (position != _body.position)
                    _body.position = position;

                if (_grabShape.IsSphere && _attachTransform == null)
                {
                    // Free spheres resolve wall contact slip here; cubes keep the current wall response.
                    FerrofluidGrabPhysics.ApplySphereWallFriction(
                        originVelocity,
                        velocity,
                        _body.angularVelocity,
                        _grabShape.Radius,
                        _freeInertiaTensor.x / _body.mass,
                        _wallFriction,
                        out Vector3 wallVelocity,
                        out Vector3 wallSpin);
                    velocity = wallVelocity;
                    if (wallSpin != _body.angularVelocity)
                        _body.angularVelocity = wallSpin;
                }
            }

            ApplySphereRollingResistance(position, ref velocity, deltaTime);
            ApplyCubeFloorSpinResistance(position, velocity, deltaTime);

            if (velocity != originVelocity)
                _body.velocity += velocity - originVelocity;

            // The contact callback sees the post-impulse velocity; the floor snap needs the speed
            // the body carried into the step to tell arrivals from outbound bounces.
            _incomingYVelocity = _body.velocity.y;
            if (_grabShape.IsSphere)
                _incomingSphereFloorGap = position.y - _enclosure.FloorY - _grabShape.Radius;
#if !V1_29_1
            if (_grabShape.IsSphere)
            {
                // CCD's contact margin is not the floor: keep falling until this step can reach it.
                _skipSphereFloorContacts = CanAssistSphereRebound
                    && _forceStick.sqrMagnitude == 0f
                    && _incomingSphereFloorGap > Mathf.Max(0f, ((FerrofluidGrabPhysics.GravityMagnitude * deltaTime) - _incomingYVelocity) * deltaTime);
            }
#endif

            UpdateCornerContactMaterial(deltaTime);
#if !V1_29_1
            UpdateInverseInertiaScale(deltaTime);
#if PRE_V1_40_8
            _contactVelocityX = _body.velocity.x;
            _contactVelocityY = _body.velocity.y;
            _contactVelocityZ = _body.velocity.z;
            _contactAngularVelocityX = _body.angularVelocity.x;
            _contactAngularVelocityY = _body.angularVelocity.y;
            _contactAngularVelocityZ = _body.angularVelocity.z;
#endif
#endif
        }
#pragma warning restore CS0618

        private void AdvanceGrabDepth(float deltaTime)
        {
            if (_attachTransform == null || _grabDepthInput == 0f)
                return;

            Vector3 forward = _attachTransform.forward;
            float depth = Mathf.Max(
                0f,
                Vector3.Dot(_attachTransform.TransformPoint(_grabOffset) - _attachTransform.position, forward));
            float delta = FerrofluidGrabPhysics.EvaluateGrabDepthDelta(
                depth,
                _grabDepthInput,
                _grabDepthHeldTime,
                deltaTime);
            _grabDepthHeldTime = Mathf.Min(_grabDepthHeldTime + deltaTime, 0.5f);
            if (delta == 0f)
                return;

            TranslatePrimaryGrabTarget(forward * delta);
        }

        private void ApplyControllerInput()
        {
            if (_forceStick.sqrMagnitude > 0f)
            {
                if (_attachTransform != null)
                {
                    Vector3 pivot = _body.position + (_body.rotation * Vector3.Scale(_bodyAnchor, _body.transform.lossyScale));
                    Vector3 physicalCenter = _body.position + (_body.rotation * _freeCenterOfMass);
                    Vector3 acceleration = FerrofluidGrabPhysics.EvaluateHeldForceAcceleration(
                        physicalCenter - pivot,
                        _playerRight,
                        _forceStick);
                    if (acceleration.sqrMagnitude > 0f)
                        _body.AddForceAtPosition(acceleration * _body.mass, physicalCenter, ForceMode.Force);
                }
                else
                {
                    _body.AddForce(
                        FerrofluidGrabPhysics.EvaluateHoverForceAcceleration(_dominantPointerRotation, _forceStick),
                        ForceMode.Acceleration);
                }
            }

            if (_spinStick.sqrMagnitude > 0f)
            {
                Vector3 angularAcceleration = FerrofluidGrabPhysics.EvaluateSpinAngularAcceleration(
                    _playerRight,
                    _spinStick,
                    _spinRadius);
                if (_attachTransform != null)
                    angularAcceleration *= 2f;

                _body.AddTorque(
                    FerrofluidGrabPhysics.EvaluateInertiaTorque(
                        angularAcceleration,
                        _body.rotation,
                        _freeInertiaRotation,
                        _freeInertiaTensor),
                    ForceMode.Force);
            }
        }

        // A free sphere rolling on the floor or the curved wall bleeds tangential speed at the
        // same rate. Cubes keep the baseline damping.
        private void ApplySphereRollingResistance(Vector3 position, ref Vector3 velocity, float deltaTime)
        {
            if (!_grabShape.IsSphere)
            {
                return;
            }

            if (_attachTransform != null)
            {
#pragma warning disable CS0618 // Rigidbody.angularDrag spans every supported Unity version.
                _body.angularDrag = DefaultAngularDamping;
#pragma warning restore CS0618
                return;
            }

            float gap = position.y - _grabShape.Radius - _enclosure.FloorY;
            bool floorContact = gap <= RollingContactGap && velocity.y <= 0f && _floorAssistanceEnabled;
            Vector3 radial = FerrofluidGrabPhysics.EvaluateEnclosureRadial(_enclosure, position);
            float radialLength = radial.magnitude;
            Vector3 outwardNormal = radialLength > 0.000001f ? radial / radialLength : _enclosure.RearNormal;
            bool wallContact = radialLength + _grabShape.Radius >= _enclosure.Radius - RollingContactGap
                && Vector3.Dot(velocity, outwardNormal) >= -0.0001f;
            float damping = wallContact ? SphereWallRollingDamping : floorContact ? SphereRollingDamping : 0f;
            float keep = damping > 0f
                ? Mathf.Exp(-damping * deltaTime)
                : 1f;
            if (damping > 0f)
            {
                Vector3 tangential = wallContact
                    ? velocity - (outwardNormal * Vector3.Dot(velocity, outwardNormal))
                    : new Vector3(velocity.x, 0f, velocity.z);
                if (floorContact)
                    tangential.y = 0f;
                Vector3 remaining = tangential * keep;
                if (floorContact)
                    remaining = Vector3.MoveTowards(remaining, Vector3.zero, SphereFloorRollingDeceleration * deltaTime);

                velocity += remaining - tangential;
            }

            if (floorContact && !wallContact)
            {
                // Twist about the floor normal gets its own damping rate independent of the
                // rolling tangent bleed; the torque path keeps the anisotropy exact.
                Vector3 angularVelocity = _body.angularVelocity;
                Vector3 rollingSpin = new(angularVelocity.x, 0f, angularVelocity.z);
                Vector3 remainingSpin = Vector3.MoveTowards(
                    rollingSpin * keep,
                    Vector3.zero,
                    SphereFloorRollingDeceleration * deltaTime / _grabShape.Radius);
                Vector3 rollingAcceleration = (remainingSpin - rollingSpin) / deltaTime;
                _body.AddTorque(
                    FerrofluidGrabPhysics.EvaluateInertiaTorque(
                        new Vector3(
                            rollingAcceleration.x,
                            FerrofluidGrabPhysics.EvaluateSphereFloorSpinAngularAcceleration(angularVelocity.y, deltaTime),
                            rollingAcceleration.z),
                        _body.rotation,
                        _freeInertiaRotation,
                        _freeInertiaTensor),
                    ForceMode.Force);
            }

#pragma warning disable CS0618 // Rigidbody.angularDrag spans every supported Unity version.
            _body.angularDrag = floorContact && !wallContact
                ? DefaultAngularDamping
                : damping > 0f ? damping : DefaultAngularDamping;
#pragma warning restore CS0618
        }

        // A point contact has no patch to resist twist. Corner resistance removes spin along the
        // current axis so the physical contact torques can determine the direction of precession.
        private void ApplyCubeFloorSpinResistance(Vector3 position, Vector3 velocity, float deltaTime)
        {
            if (_grabShape.IsSphere || _attachTransform != null || _spinTestPhase != SpinPhase.Idle || !_floorAssistanceEnabled)
                return;

            float gap = position.y
                - FerrofluidGrabPhysics.EvaluateSupportExtent(_grabShape, _body.rotation, Vector3.down)
                - _enclosure.FloorY;
            if (gap > RollingContactGap || velocity.y > 0f)
                return;

            Vector3 angularVelocity = _body.angularVelocity;
            Vector3 axis = _cornerMaterialActive ? angularVelocity.normalized : Vector3.up;
            float acceleration = FerrofluidGrabPhysics.EvaluateCubeFloorSpinAngularAcceleration(
                Vector3.Dot(angularVelocity, axis),
                deltaTime,
                _cornerMaterialActive);
            if (acceleration == 0f)
                return;

            _body.AddTorque(
                FerrofluidGrabPhysics.EvaluateInertiaTorque(
                    axis * acceleration,
                    _body.rotation,
                    _freeInertiaRotation,
                    _freeInertiaTensor),
                ForceMode.Force);
        }

        private void OnEnable()
        {
            _nativeBounceThreshold = Physics.bounceThreshold;
#if !V1_29_1
            SubscribeContactModification();
#endif

            if (_physicsRoot != null)
            {
                _physicsRoot.SetActive(true);
                _anchorBody.gameObject.SetActive(true);
            }

            RegisterPhysicsWorld();
        }

        private void OnDisable()
        {
            _cubeSupportY = float.NegativeInfinity;
#if !V1_29_1
            UnsubscribeContactModification();
#endif

            UnregisterPhysicsWorld();

            // A disabled actor must not keep simulating or blocking UI rays in the owned scene.
            if (_physicsRoot != null)
            {
                _physicsRoot.SetActive(false);
                _anchorBody.gameObject.SetActive(false);
            }

            StopSpinTest();
            Release();
            _ownership?.ReleaseTarget(this);
        }

        private void OnDestroy()
        {
#if !V1_29_1
            UnsubscribeContactModification();
#endif

            if (_spinAttach != null)
                Destroy(_spinAttach);
            if (_physicsRoot != null)
                Destroy(_physicsRoot);
            if (_anchorBody != null)
                Destroy(_anchorBody.gameObject);
            if (_cornerMaterial != null)
                Destroy(_cornerMaterial);
            if (_floorContactMaterial != null)
                Destroy(_floorContactMaterial);
            if (_sphereMaterial != null)
                Destroy(_sphereMaterial);
        }

        // One captured substep endpoint for render interpolation; the angular velocity goes with
        // the pose so the rotation helper can resolve spins over a half turn per substep.
        private struct PhysicsRenderPose
        {
            internal Vector3 Position;
            internal readonly Quaternion Rotation;
            internal readonly Vector3 AngularVelocity;
            internal readonly Vector3 LinearVelocity;
            internal Vector3 LinearSurfaceKick;
            internal Vector3 AngularSurfaceKick;

            internal PhysicsRenderPose(Rigidbody body)
            {
                Position = body.position;
                Rotation = body.rotation;
                AngularVelocity = body.angularVelocity;

                // GetPointVelocity includes the spin contribution at the body's own origin, matching
                // the BodyVelocity convention when the held pivot is not at the origin.
                LinearVelocity = body.GetPointVelocity(Position);
                LinearSurfaceKick = Vector3.zero;
                AngularSurfaceKick = Vector3.zero;
            }
        }

        // Collision messages fire on the rigidbody's GameObject, which lives in the owned physics
        // scene, so this relay forwards them back to the component on the visual root.
        private sealed class CollisionRelay : MonoBehaviour
        {
            private FerrofluidGrabbable _owner = null!;

            internal void Initialize(FerrofluidGrabbable owner)
                => _owner = owner;

            private void OnCollisionEnter(Collision collision)
                => _owner.SnapFloorContact(collision, isStay: false);

            private void OnCollisionStay(Collision collision)
                => _owner.SnapFloorContact(collision, isStay: true);
        }
    }
}
