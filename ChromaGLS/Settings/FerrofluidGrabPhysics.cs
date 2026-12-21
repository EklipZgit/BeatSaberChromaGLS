using HMUI;
using UnityEngine;

namespace ChromaGLS.Settings
{
    internal struct FerrofluidGrabEnclosure
    {
        internal readonly Vector3 Center;
        internal readonly float Radius;
        internal readonly Vector3 RearPoint;
        internal readonly Vector3 RearNormal;
        internal readonly float RearExtension;
        internal readonly float FloorY;

        internal FerrofluidGrabEnclosure(
            Vector3 center,
            float radius,
            Vector3 rearPoint,
            Vector3 rearNormal,
            float floorY)
            : this(center, radius, rearPoint, rearNormal, floorY, 0f)
        {
        }

        internal FerrofluidGrabEnclosure(
            Vector3 center,
            float radius,
            Vector3 rearPoint,
            Vector3 rearNormal,
            float floorY,
            float rearExtension)
        {
            Center = center;
            Radius = radius;
            RearPoint = rearPoint;
            RearNormal = rearNormal;
            FloorY = floorY;
            RearExtension = rearExtension;
        }
    }

    internal struct FerrofluidGrabShape
    {
        internal readonly bool IsSphere;
        internal readonly Vector3 HalfExtents;
        internal readonly float Radius;
        internal readonly float BoundingRadius;
        internal readonly Vector3[]? LocalContactVertices;

        internal FerrofluidGrabShape(bool isSphere, Vector3 halfExtents, float radius)
        {
            IsSphere = isSphere;
            HalfExtents = halfExtents;
            Radius = radius;
            BoundingRadius = isSphere ? radius : halfExtents.magnitude;
            LocalContactVertices = null;
        }

        private FerrofluidGrabShape(bool isSphere, Vector3 halfExtents, float radius, Vector3[] localContactVertices)
        {
            IsSphere = isSphere;
            HalfExtents = halfExtents;
            Radius = radius;
            LocalContactVertices = localContactVertices;
            Vector3 size = halfExtents * 2f;
            float maximumSquared = 0f;
            foreach (Vector3 vertex in localContactVertices)
                maximumSquared = Mathf.Max(maximumSquared, Vector3.Scale(vertex, size).sqrMagnitude);

            BoundingRadius = Mathf.Sqrt(maximumSquared);
        }

        internal static FerrofluidGrabShape ForSphere(float worldRadius)
            => new(true, Vector3.one * worldRadius, worldRadius);

        internal static FerrofluidGrabShape ForBox(Vector3 worldHalfExtents)
            => new(false, worldHalfExtents, 0f);

        // Convex vertex hulls replace the sharp-corner support so rounded colliders rest where the
        // rendered shell actually reaches.
        internal static FerrofluidGrabShape ForConvexBox(Vector3 worldHalfExtents, Vector3[] localContactVertices)
            => new(false, worldHalfExtents, 0f, localContactVertices);
    }

    internal struct FluidSpringState
    {
        internal Vector3 Offset;
        internal Vector3 Velocity;

        internal FluidSpringState(Vector3 offset, Vector3 velocity)
        {
            Offset = offset;
            Velocity = velocity;
        }
    }

    internal static class FerrofluidGrabPhysics
    {
        internal const float GrabTriggerThreshold = 0.8f;
        internal const float MagnetHeightBoost = 0.6f;
        internal const float GravityMagnitude = 9.8f * 1.15f * 1.1f;
        internal const float MaximumGrabAcceleration = 200f;
        internal const float MaximumHeldSurfaceKick = 2.5f;
        internal const float HandGrabDistance = 0.08f;
        internal const float DefaultCubeFaceDampingStrength = 0f;
        internal const float DefaultCubeFaceDampingExponent = 2f;
        internal const float DefaultCubeFaceDampingStartAngle = 10f;
        internal const float FloorFriction = 0.15f;
        internal const float MaximumCubeFloorFriction = 2f;
        internal const float DefaultFloorFriction = 0.34f;
        internal const float DefaultCubeFloorFriction = .14f;
        internal const float DefaultCubeFloorStaticFriction = .14f;
        internal const float DefaultCubeCornerFriction = .005f;
        internal const float CubeCornerFrictionGain = 1.5f;
        internal const float DefaultCubeFaceLandingStrength = 0f;

        // A corner top moving faster than 0.05 m/s switches to stronger floor traction than the
        // normal floor contact; only an effectively stationary top keeps the low corner grip.
        internal const float CubeCornerMotionSpeedSquared = 0.05f * 0.05f;

        // The extra spin-generated kick is bounded separately from the ordinary translational
        // bounce the incoming speed already justifies.
        internal const float DefaultCubeImpactMaximumKickSpeed = 2f;

        // Default to the real inertia; a collision-only spin bias remains available in tweaks.
        internal const float DefaultCubeImpactRotationalResistance = 1f;
        internal const int EnclosureLayer = 3;

        internal const float PrecisionContactOffset = .0001f;
        internal const float ControllerMaximumAcceleration = 12f;
        internal const float MaximumAngularSpeed = 30f * 2f * Mathf.PI;

        // Raising the controller spin cap must not also raise floor braking.
        internal const float FloorSpinAngularDeceleration = (20f * 2f * Mathf.PI) / 90f;

        private const float BaselineCubeRestitution = 0.468f;
        private const float ControllerStickDeadzone = 0.1f;
        private const float GrabDepthStickDeadzone = 0.05f;
        private const float GrabDepthMaximumSpeed = 3f;
        private const int EnclosureProjectionPasses = 4;
        private const float FluidSpringMaximumStep = 0.008f;
        private const float RearPlaneDistance = 5f;
        internal const float MenuEnclosureRadiusScale = 1.01648736f;
        internal const float WallFriction = 0.25f;
        internal const float DefaultWallLockAngleDegrees = 0.25f;
        internal const float DefaultWallRestitutionScale = 1f;
        internal const float MinimumWallBounceThreshold = 0.005f;
        private const float MinimumEnclosureRadius = 0.5f;
        private const float MaximumTranslationalStepDisplacement = 0.04f;
        private const int MaximumTranslationalSubsteps = 16;
        internal const float WallContactNormalAlignmentThreshold = 0.985f;
        internal const float SphereMeshContactSeparationWindow = 0.001f;
        internal const float RibbonEndCapMargin = 0.04f;
        internal const float RibbonSpeculativeTangentThreshold = 0.15f;
        internal const float RibbonNormalTangentTolerance = 0.01f;

        private const float SphereFloorSpinDamping = 0.075f;
        private const float SphereSlowSpinDamping = 0.1875f;
        private const float SphereSlowSpinThreshold = 2f * Mathf.PI;
        private const float SphereSlowSpinDeceleration = 0.35f;

        // Rebound height scales with restitution squared, so height-efficiency
        // gains go inside the square root.
        internal static readonly float SphereRestitution = Mathf.Sqrt(
            1.05f * 1.05f * 0.9f * 0.9f * 0.9f * (1f - ((1f - (BaselineCubeRestitution * BaselineCubeRestitution)) / 3f)));

        // Tune cube rebound against the sphere without changing the sphere's calibration.
        internal static readonly float FloorRestitution = Mathf.Lerp(BaselineCubeRestitution, SphereRestitution, 0.35f);

        private static readonly float SphereContactVelocityScale = Mathf.Sqrt(1.05f * 1.05f * 0.9f * 0.9f);
        private static readonly float SphereMinimumReboundSpeed = Mathf.Sqrt(2f * GravityMagnitude * .001f);

        internal static float EvaluateSphereContactRestitution(float pairedRestitution)
            => EvaluateSphereContactRestitution(pairedRestitution, SphereRestitution);

        internal static float EvaluateSphereContactRestitution(float pairedRestitution, float sphereRestitution)
            => Mathf.Max(Mathf.Clamp01(sphereRestitution), pairedRestitution * SphereContactVelocityScale);

        internal static float EvaluateWallRestitution(bool isSphere)
            => EvaluateWallRestitution(isSphere, DefaultWallRestitutionScale);

        internal static float EvaluateWallRestitution(bool isSphere, float wallRestitutionScale)
            => EvaluateWallRestitution(isSphere ? SphereRestitution : FloorRestitution, wallRestitutionScale);

        internal static float EvaluateWallRestitution(float baseRestitution, float wallRestitutionScale)
            => Mathf.Clamp01(Mathf.Clamp01(baseRestitution) * Mathf.Clamp(wallRestitutionScale, 0f, 1.5f));

        internal static float EvaluateHorizontalTangentialSpeed(Vector3 velocity, Vector3 inwardNormal)
        {
            Vector3 horizontalVelocity = new(velocity.x, 0f, velocity.z);
            Vector3 horizontalNormal = new(inwardNormal.x, 0f, inwardNormal.z);
            float normalMagnitude = horizontalNormal.magnitude;
            if (normalMagnitude <= 0.000001f)
                return horizontalVelocity.magnitude;

            horizontalNormal /= normalMagnitude;
            Vector3 tangentialVelocity = horizontalVelocity - (horizontalNormal * Vector3.Dot(horizontalVelocity, horizontalNormal));
            return tangentialVelocity.magnitude;
        }

        internal static bool ShouldLockWallContact(
            float incomingNormalSpeed,
            float horizontalTangentialSpeed,
            float wallRestitution,
            float lockAngleDegrees)
        {
            if (incomingNormalSpeed <= 0f || wallRestitution <= 0f)
                return true;
            if (lockAngleDegrees <= 0f || horizontalTangentialSpeed <= 0.0001f)
                return false;

            float reboundNormalSpeed = incomingNormalSpeed * wallRestitution;
            float lockTan = Mathf.Tan(Mathf.Clamp(lockAngleDegrees, 0f, 89f) * Mathf.Deg2Rad);
            return reboundNormalSpeed < horizontalTangentialSpeed * lockTan;
        }

        internal static float EvaluateWallBounceRestitution(
            float incomingNormalSpeed,
            float horizontalTangentialSpeed,
            float wallRestitution,
            float lockAngleDegrees)
            => ShouldLockWallContact(incomingNormalSpeed, horizontalTangentialSpeed, wallRestitution, lockAngleDegrees)
                ? 0f
                : wallRestitution;

        internal static float EvaluateMagnetHeightAmplification(float triggerValue)
            => 1f + (MagnetHeightBoost * Mathf.Clamp01(triggerValue / GrabTriggerThreshold));

        internal static bool IsGrabTriggerCrossing(float previousTrigger, float triggerValue)
            => previousTrigger <= GrabTriggerThreshold && triggerValue > GrabTriggerThreshold;

        internal static bool ShouldReleaseGrab(float triggerValue)
            => triggerValue <= GrabTriggerThreshold;

        internal static Vector2 ApplyControllerDeadzone(Vector2 stick)
        {
            float magnitude = stick.magnitude;
            if (magnitude <= ControllerStickDeadzone)
                return Vector2.zero;

            return stick * (Mathf.Min((magnitude - ControllerStickDeadzone) / (1f - ControllerStickDeadzone), 1f) / magnitude);
        }

        internal static Vector2 EvaluateHoverSpinInput(Vector2 stick)
            => new(ApplySignedQuadratic(stick.x), stick.y);

        // While held the stick's vertical axis drives grab depth instead of spin, so the face
        // buttons take over the spin stick's vertical role.
        internal static Vector2 EvaluateHeldSpinInput(Vector2 stick, int buttonDirection)
            => Vector2.ClampMagnitude(new Vector2(ApplySignedQuadratic(stick.x), buttonDirection), 1f);

        // Use raw Y so horizontal stick deflection cannot affect the depth deadzone.
        internal static float EvaluateGrabDepthStickInput(float verticalAxis)
        {
            float magnitude = Mathf.Clamp01((Mathf.Abs(verticalAxis) - GrabDepthStickDeadzone) / (1f - GrabDepthStickDeadzone));
            return ApplySignedQuadratic(verticalAxis < 0f ? -magnitude : magnitude);
        }

        private static float ApplySignedQuadratic(float axis)
            => axis * Mathf.Abs(axis);

#if FERROFLUID_TWEAKS
        internal static Vector2 EvaluateControllerKeyVector(bool up, bool left, bool down, bool right)
            => new(
                (right ? 1f : 0f) - (left ? 1f : 0f),
                (up ? 1f : 0f) - (down ? 1f : 0f));
#endif

        internal static void RouteControllerInput(
            FerrofluidGrabOwnership ownership,
            object? ownerHand,
            object? selectedHand,
            bool hovered,
            object? leftHand,
            object? rightHand,
            out object? forceHand,
            out object? spinHand)
        {
            spinHand = ownerHand
                ?? (hovered && selectedHand != null && ownership.HeldTarget(selectedHand) == null
                    ? selectedHand
                    : null);
            object? other = ReferenceEquals(spinHand, leftHand)
                ? rightHand
                : ReferenceEquals(spinHand, rightHand)
                    ? leftHand
                    : null;
            forceHand = other != null && ownership.HeldTarget(other) == null
                ? other
                : null;
        }

        internal static Vector3 EvaluatePlayerRight(Quaternion headRotation)
            => Quaternion.Euler(0f, headRotation.eulerAngles.y, 0f) * Vector3.right;

        internal static float EvaluateSpinRadius(FerrofluidGrabShape shape)
            => shape.IsSphere ? shape.Radius : shape.HalfExtents.magnitude;

        internal static void LimitSurfaceVelocityChange(ref Vector3 linear, ref Vector3 angular, float radius, float limit)
        {
            // Translation plus the largest rotational change bounds the kick at every shell point.
            float edgeChange = linear.magnitude + (radius * angular.magnitude);
            if (edgeChange > limit)
            {
                float gain = limit / edgeChange;
                linear *= gain;
                angular *= gain;
            }
        }

        internal static Vector3 EvaluateHeldForceAcceleration(
            Vector3 pivotToCenter,
            Vector3 playerRight,
            Vector2 stick)
        {
            Vector3 horizontal = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(pivotToCenter, Vector3.up)).normalized * -stick.x;
            Vector3 vertical = Vector3.Cross(playerRight, Vector3.ProjectOnPlane(pivotToCenter, playerRight)).normalized * stick.y;
            return Vector3.ClampMagnitude(horizontal + vertical, 1f) * ControllerMaximumAcceleration;
        }

        internal static Vector3 EvaluateHoverForceAcceleration(Quaternion pointerRotation, Vector2 stick)
            => (((pointerRotation * Vector3.right) * stick.x) + ((pointerRotation * Vector3.up) * stick.y)) * ControllerMaximumAcceleration;

        internal static Vector3 EvaluateSpinAngularAcceleration(Vector3 playerRight, Vector2 stick, float spinRadius)
        {
            Vector3 axis = (playerRight * stick.y) - (Vector3.up * (stick.x / 3f));
            return axis * (ControllerMaximumAcceleration / Mathf.Max(spinRadius, 0.0001f));
        }

        internal static Vector3 EvaluateInertiaTorque(
            Vector3 angularAcceleration,
            Quaternion bodyRotation,
            Quaternion inertiaRotation,
            Vector3 inertiaTensor)
        {
            Quaternion frame = bodyRotation * inertiaRotation;
            return frame * Vector3.Scale(inertiaTensor, Quaternion.Inverse(frame) * angularAcceleration);
        }

        internal static float EvaluateFloorSpinAngularAcceleration(float angularSpeed, float deltaTime)
            => EvaluateCubeFloorSpinAngularAcceleration(angularSpeed, deltaTime, false);

        // Corner tops brake fifty percent harder than face contacts; the clamp after the gain
        // still lands the last step exactly at rest instead of reversing the spin.
        internal static float EvaluateCubeFloorSpinAngularAcceleration(float angularSpeed, float deltaTime, bool cornerTop)
        {
            float deceleration = FloorSpinAngularDeceleration * (cornerTop ? CubeCornerFrictionGain : 1f);
            return -Mathf.Clamp(angularSpeed / deltaTime, -deceleration, deceleration);
        }

        // Sphere twist about the floor normal is an angular acceleration opposite the spin:
        // a reduced rate at high spin blending back to the measured rate plus a finish brake
        // below one revolution per second, clamped so the last step lands exactly at rest.
        internal static float EvaluateSphereFloorSpinAngularAcceleration(float angularSpeed, float deltaTime)
        {
            float speed = Mathf.Abs(angularSpeed);
            float lowExtra = SphereSlowSpinDeceleration * (1f - Mathf.Clamp01(speed / SphereSlowSpinThreshold));
            float highSpeedBlend = Mathf.Clamp01((speed - SphereSlowSpinThreshold) / SphereSlowSpinThreshold);
            float damping = Mathf.Lerp(SphereSlowSpinDamping, SphereFloorSpinDamping, highSpeedBlend);
            float deceleration = (damping * speed) + lowExtra;
            return -Mathf.Sign(angularSpeed) * Mathf.Min(speed / deltaTime, deceleration);
        }

        // Slerp between two measured rotations picks the shorter arc, which reports the wrong
        // direction once a spin exceeds a half turn per frame. The measured angular velocities give
        // the true winding, so follow the mean-velocity rotation and blend the small residual that
        // keeps both measured endpoints exact.
        internal static Quaternion InterpolateSpinRotation(
            Quaternion previous,
            Quaternion current,
            Vector3 previousAngularVelocity,
            Vector3 currentAngularVelocity,
            float elapsedSeconds,
            float fraction)
        {
            Vector3 meanAngularVelocity = (previousAngularVelocity + currentAngularVelocity) * 0.5f;
            float angle = meanAngularVelocity.magnitude * elapsedSeconds * Mathf.Rad2Deg;
            if (angle <= 180f)
                return Quaternion.Slerp(previous, current, fraction);
            Vector3 axis = meanAngularVelocity.normalized;
            Quaternion predictedEnd = Quaternion.AngleAxis(angle, axis) * previous;
            Quaternion correction = current * Quaternion.Inverse(predictedEnd);
            return Quaternion.Slerp(Quaternion.identity, correction, fraction)
                * Quaternion.AngleAxis(angle * fraction, axis) * previous;
        }

        // The alignment derivative keeps this damping curve retreat-only. The final landing
        // step is resolved separately by EvaluateCubeFaceLandingAngularVelocity.
        internal static float EvaluateCubeFaceAngularDamping(
            Quaternion rotation,
            Vector3 angularVelocity,
            float strength,
            float exponent,
            float startAngleDegrees)
        {
            if (strength <= 0f || startAngleDegrees <= 0f)
                return 0f;

            Vector3 faceNormal = EvaluateCubeUpFacingNormal(rotation);
            float alignment = Vector3.Dot(faceNormal, Vector3.up);
            float theta = Mathf.Acos(Mathf.Clamp(alignment, -1f, 1f)) * Mathf.Rad2Deg;
            if (theta > startAngleDegrees)
                return 0f;

            Vector3 normalVelocity = Vector3.Cross(angularVelocity, faceNormal);
            if (normalVelocity.y > 0f)
                return 0f;

            // An exactly flat face can still be tipping away: the second derivative catches the
            // inflection without letting a steady spin about the normal register as retreat.
            if (normalVelocity.y == 0f && Vector3.Cross(angularVelocity, normalVelocity).y >= 0f)
                return 0f;

            return strength * Mathf.Pow(startAngleDegrees / Mathf.Max(theta, 0.1f), exponent);
        }

        // Settling brakes tipping, not twist about the landing face.
        internal static Vector3 EvaluateCubeFaceSettlingAngularVelocity(
            Quaternion rotation,
            Vector3 angularVelocity,
            float rate,
            float deltaTime)
        {
            Vector3 normal = EvaluateCubeUpFacingNormal(rotation);
            Vector3 normalSpin = normal * Vector3.Dot(angularVelocity, normal);
            return normalSpin + ((angularVelocity - normalSpin) * Mathf.Exp(-rate * deltaTime));
        }

        private static Vector3 EvaluateCubeUpFacingNormal(Quaternion rotation)
        {
            Vector3 localUp = Quaternion.Inverse(rotation) * Vector3.up;
            Vector3 axis = Mathf.Abs(localUp.x) >= Mathf.Abs(localUp.y)
                ? (Mathf.Abs(localUp.x) >= Mathf.Abs(localUp.z)
                    ? new Vector3(Mathf.Sign(localUp.x), 0f, 0f)
                    : new Vector3(0f, 0f, Mathf.Sign(localUp.z)))
                : (Mathf.Abs(localUp.y) >= Mathf.Abs(localUp.z)
                    ? new Vector3(0f, Mathf.Sign(localUp.y), 0f)
                    : new Vector3(0f, 0f, Mathf.Sign(localUp.z)));
            return rotation * axis;
        }

        // Soften the last approaching step while leaving some momentum for the contact solver.
        // Normal-axis spin is preserved, and the damping curve still only acts on retreat.
        internal static Vector3 EvaluateCubeFaceLandingAngularVelocity(
            Quaternion rotation,
            Vector3 angularVelocity,
            float deltaTime,
            float strength)
        {
            if (strength <= 0f || angularVelocity.sqrMagnitude == 0f || angularVelocity.sqrMagnitude > Mathf.PI * Mathf.PI * 4f)
                return angularVelocity;

            Vector3 normal = EvaluateCubeUpFacingNormal(rotation);
            float alignment = Vector3.Dot(normal, Vector3.up);
            if (alignment < 0.9848078f || alignment >= 1f)
                return angularVelocity;
            if (Vector3.Cross(angularVelocity, normal).y <= 0f)
                return angularVelocity;

            float theta = Mathf.Acos(Mathf.Clamp(alignment, -1f, 1f));
            Vector3 tipAxis = Vector3.Cross(normal, Vector3.up).normalized;
            float closingSpeed = Vector3.Dot(angularVelocity, tipAxis);
            if (closingSpeed * deltaTime < theta)
                return angularVelocity;

            // Brake the existing tipping motion rather than steering toward a different pose error.
            Vector3 normalSpin = normal * Vector3.Dot(angularVelocity, normal);
            Vector3 tipping = angularVelocity - normalSpin;
            float keep = theta / (closingSpeed * deltaTime);
            return normalSpin + (tipping * Mathf.Lerp(1f, keep, strength));
        }

        // Preserve the grip scale from the original 0.15 floor. Native Multiply combining
        // lets the floor slider continue to scale cube-face grip independently.
        internal static float EvaluateCubeFloorMaterialFriction(float friction)
            => Mathf.Clamp(friction, 0f, MaximumCubeFloorFriction) / FloorFriction;

        // Use Multiply to exceed the floor Minimum cap while preserving the old pair's
        // floor-slider response.
        internal static float EvaluateCubeCornerTravelMaterialFriction(float bodyFriction, float floorFriction)
        {
            float floor = Mathf.Clamp01(floorFriction);
            return CubeCornerFrictionGain * (floor > bodyFriction ? bodyFriction / floor : 1f);
        }

        internal static float EvaluateCubeShellInertia(Vector3 solidTensor)
        {
            // Removing a similar core removes mass as size^3 and inertia as size^5.
            const float cavityScale = .9f;
            const float cavityVolume = cavityScale * cavityScale * cavityScale;
            const float inertiaScale = (1f - (cavityVolume * cavityScale * cavityScale)) / (1f - cavityVolume);
            return ((solidTensor.x + solidTensor.y + solidTensor.z) / 3f) * inertiaScale;
        }

        // Manual snaps may only cover contact slop plus one step of downward travel so a
        // shrinking support radius cannot drag the center down centimeters in a single step.
        internal static bool ShouldSnapFloorContact(
            float gap,
            float incomingVerticalVelocity,
            float resolvedVerticalVelocity,
            float deltaTime,
            bool isStay)
        {
            if (incomingVerticalVelocity > 0f)
                return false;
            if (isStay && (resolvedVerticalVelocity < 0f || gap <= 0.001f))
                return false;
            if (!isStay && gap <= 0f)
                return false;

            float stepTravel = Mathf.Max(0f, -incomingVerticalVelocity + (GravityMagnitude * deltaTime)) * deltaTime;
            return gap <= 0.002f + stepTravel;
        }

        internal static bool ShouldSnapResolvedFloorContact(
            bool restoredSphereRebound,
            float gap,
            float incomingVerticalVelocity,
            float resolvedVerticalVelocity,
            float deltaTime,
            bool isStay)
            => restoredSphereRebound
                || ((gap <= 0f || resolvedVerticalVelocity <= 0f)
                    && ShouldSnapFloorContact(gap, incomingVerticalVelocity, resolvedVerticalVelocity, deltaTime, isStay));

        // The owned floor knows the exact remaining gap, so the impact speed comes from the
        // real potential energy of the fall rather than one pending-gravity step.
        internal static float EvaluateSphereFloorImpactSpeedSquared(float incomingVerticalVelocity, float floorGap)
            => (incomingVerticalVelocity * incomingVerticalVelocity) + (2f * GravityMagnitude * Mathf.Max(0f, floorGap));

        // Unity's global bounce cutoff can erase visibly energetic sphere rebounds.
        internal static float EvaluateSphereFloorReboundVelocity(
            float incomingVerticalVelocity,
            float resolvedVerticalVelocity,
            float floorGap,
            float bounceThreshold)
            => EvaluateSphereFloorReboundVelocity(
                incomingVerticalVelocity,
                resolvedVerticalVelocity,
                floorGap,
                bounceThreshold,
                SphereRestitution);

        internal static float EvaluateSphereFloorReboundVelocity(
            float incomingVerticalVelocity,
            float resolvedVerticalVelocity,
            float floorGap,
            float bounceThreshold,
            float restitution)
        {
            if (incomingVerticalVelocity > 0f)
                return resolvedVerticalVelocity;

            float impactSpeed = Mathf.Sqrt(EvaluateSphereFloorImpactSpeedSquared(incomingVerticalVelocity, floorGap));
            return EvaluateSphereReboundVelocity(impactSpeed, resolvedVerticalVelocity, bounceThreshold, restitution);
        }

        // Computes the exact post-bounce height above the floor and vertical velocity at the end
        // of a physics substep when a falling sphere contacts the owned floor during that step.
        // Using the true impact time inside the step prevents speculative contacts from bouncing
        // in midair above the floor and prevents sub-threshold rebounds from stalling on the floor
        // until the end of the step.
        internal static bool TryEvaluateSphereFloorStepRebound(
            float incomingGap,
            float incomingVerticalVelocity,
            float deltaTime,
            float restitution,
            out float endGap,
            out float endVerticalVelocity,
            out float reboundSpeed)
        {
            endGap = 0f;
            endVerticalVelocity = 0f;
            reboundSpeed = 0f;
            if (incomingVerticalVelocity > 0f || deltaTime <= 0f)
                return false;

            float clampedRestitution = Mathf.Clamp01(restitution);
            if (clampedRestitution <= 0f)
                return false;

            float gap = Mathf.Max(0f, incomingGap);
            float impactSpeed = Mathf.Sqrt(EvaluateSphereFloorImpactSpeedSquared(incomingVerticalVelocity, gap));
            reboundSpeed = impactSpeed * clampedRestitution;
            if (reboundSpeed < SphereMinimumReboundSpeed)
                return false;

            float downwardSpeed = -incomingVerticalVelocity;
            float denominator = downwardSpeed + impactSpeed;
            float timeToImpact = denominator > 0f
                ? (2f * gap) / denominator
                : 0f;
            float remainingTime = Mathf.Max(0f, deltaTime - timeToImpact);
            float height = (reboundSpeed * remainingTime) - (0.5f * GravityMagnitude * remainingTime * remainingTime);
            if (height <= 0f)
            {
                endGap = 0f;
                endVerticalVelocity = reboundSpeed;
                return true;
            }

            endGap = height;
            endVerticalVelocity = reboundSpeed - (GravityMagnitude * remainingTime);
            return true;
        }

        private static float EvaluateSphereReboundVelocity(
            float impactSpeed,
            float resolvedVerticalVelocity,
            float bounceThreshold,
            float restitution)
        {
            float reboundSpeed = impactSpeed * restitution;
            if (impactSpeed >= bounceThreshold || reboundSpeed < SphereMinimumReboundSpeed)
                return resolvedVerticalVelocity;

            return Mathf.Max(resolvedVerticalVelocity, reboundSpeed);
        }

        // Other supports have no authoritative height, so falling contacts keep the legacy
        // pending-gravity estimate. The rest guard keeps gravity alone from restarting a
        // settled body.
        internal static float EvaluateSphereSurfaceReboundVelocity(
            float incomingVerticalVelocity,
            float resolvedVerticalVelocity,
            float deltaTime,
            float bounceThreshold,
            float restitution)
        {
            float gravityStep = GravityMagnitude * deltaTime;
            if (incomingVerticalVelocity >= -gravityStep)
                return resolvedVerticalVelocity;

            return EvaluateSphereReboundVelocity(-incomingVerticalVelocity + gravityStep, resolvedVerticalVelocity, bounceThreshold, restitution);
        }

        // Adjacent vertex heights identify edge contact without penalizing a smoothly tilted top.
        // Different enter/exit clearances keep small contact fluctuations from toggling grip.
        internal static bool ShouldUseCubeCornerFriction(
            bool active,
            float supportGap,
            Vector3 cornerClearances,
            Vector3 localAngularVelocity)
        {
            float minClearance = Mathf.Min(
                cornerClearances.x,
                Mathf.Min(cornerClearances.y, cornerClearances.z));
            return supportGap <= 0.01f
                && minClearance > (active ? 0.002f : 0.004f)
                && IsCubeCornerSpin(active, localAngularVelocity);
        }

        internal static bool IsCubeCornerStationary(float horizontalSpeedSquared)
            => horizontalSpeedSquared <= CubeCornerMotionSpeedSquared;

        private static bool IsCubeCornerSpin(bool active, Vector3 localAngularVelocity)
        {
            float omegaMagnitudeSquared = localAngularVelocity.sqrMagnitude;
            float axisSum = Mathf.Abs(localAngularVelocity.x)
                + Mathf.Abs(localAngularVelocity.y)
                + Mathf.Abs(localAngularVelocity.z);
            return omegaMagnitudeSquared > 0.0025f
                && (axisSum * axisSum)
                    >= 3f * (active ? 0.90f * 0.90f : 0.95f * 0.95f) * omegaMagnitudeSquared;
        }

        // Older engines still limit opt-in spin resistance to a diagonal corner spin.
        internal static bool IsCubeImpactSpinActive(Vector3 localAngularVelocity)
        {
            if (localAngularVelocity.sqrMagnitude < 4f * Mathf.PI * Mathf.PI)
                return false;
#if PRE_V1_40_8
            return IsCubeCornerSpin(active: true, localAngularVelocity);
#else
            return true;
#endif
        }

        internal static float EvaluateConfiguredCubeImpactInverseInertiaScale(Vector3 localAngularVelocity, float rotationalResistance)
            => IsCubeImpactSpinActive(localAngularVelocity)
                ? 1f / Mathf.Clamp(rotationalResistance, 1f, 16f)
                : 1f;

        // Substeps bound each step's rotation to twenty degrees; spheres always contribute one.
        internal static int EvaluateCubePhysicsSubsteps(float angularSpeed, float deltaTime)
            => Mathf.Max(1, Mathf.CeilToInt(angularSpeed * deltaTime / (Mathf.PI / 9f)));

        internal static int EvaluateTranslationalPhysicsSubsteps(float linearSpeed, float deltaTime)
        {
            if (linearSpeed <= 0f || deltaTime <= 0f)
                return 1;

            float travel = linearSpeed * deltaTime;
            if (travel <= MaximumTranslationalStepDisplacement)
                return 1;

            return Mathf.Min(MaximumTranslationalSubsteps, Mathf.CeilToInt(travel / MaximumTranslationalStepDisplacement));
        }

        // Intentionally limits non-floor speculative reach to the translational closing budget so a
        // spinning collider's broadphase envelope cannot act as remote solid contacts. Very fast
        // angular-only grazes between steps are not continuously swept; this is not angular CCD.
        internal static bool ShouldIgnoreCubeSpeculativeContact(
            float separation,
            float linearClosingSpeed,
            float deltaTime,
            float contactOffset)
            => separation > contactOffset + (Mathf.Max(0f, linearClosingSpeed) * deltaTime);

        internal static void EvaluateSphereEnclosureWallContact(
            FerrofluidGrabEnclosure enclosure,
            Vector3 sphereCenter,
            float sphereRadius,
            out Vector3 contactPoint,
            out Vector3 inwardNormal,
            out float separation)
        {
            Vector3 radial = EvaluateEnclosureRadial(enclosure, sphereCenter);
            float radialDistance = radial.magnitude;
            Vector3 radialInward = radialDistance > 0.000001f
                ? -radial / radialDistance
                : enclosure.RearNormal;
            float radialSeparation = enclosure.Radius - (radialDistance + sphereRadius);
            float rearSeparation = Vector3.Dot(sphereCenter - enclosure.RearPoint, enclosure.RearNormal) - sphereRadius;
            if (rearSeparation < radialSeparation)
            {
                inwardNormal = enclosure.RearNormal;
                separation = rearSeparation;
            }
            else
            {
                inwardNormal = radialInward;
                separation = radialSeparation;
            }

            contactPoint = sphereCenter - (inwardNormal * (sphereRadius + separation));
        }

        internal static bool TryResolveCubeWallContactNormal(
            FerrofluidGrabEnclosure enclosure,
            Vector3 contactPoint,
            Vector3 inwardNormal,
            out Vector3 resolvedNormal)
        {
            Vector3 radial = EvaluateEnclosureRadial(enclosure, contactPoint);
            float radialDistance = radial.magnitude;
            Vector3 radialInward = radialDistance > 0.000001f
                ? -radial / radialDistance
                : enclosure.RearNormal;
            float bestDot = Vector3.Dot(inwardNormal, radialInward);
            resolvedNormal = radialInward;
            if (Vector3.Dot(contactPoint - enclosure.RearPoint, enclosure.RearNormal) <= 0.02f)
            {
                float rearDot = Vector3.Dot(inwardNormal, enclosure.RearNormal);
                if (rearDot > bestDot)
                {
                    bestDot = rearDot;
                    resolvedNormal = enclosure.RearNormal;
                }
            }

            return bestDot >= WallContactNormalAlignmentThreshold;
        }

        internal static bool TryCleanRibbonContactNormal(
            Vector3 ribbonPosition,
            Quaternion ribbonRotation,
            Quaternion ribbonInverseRotation,
            float curveCoefficient,
            float leftExtent,
            float rightExtent,
            Vector3 contactPoint,
            Vector3 inwardNormal,
            float separation,
            out Vector3 cleanedNormal)
        {
            Vector3 localPoint = ribbonInverseRotation * (contactPoint - ribbonPosition);
            if (localPoint.x <= -leftExtent + RibbonEndCapMargin || localPoint.x >= rightExtent - RibbonEndCapMargin)
            {
                cleanedNormal = inwardNormal;
                return true;
            }

            Vector3 localTangent = new Vector3(1f, 0f, 2f * curveCoefficient * localPoint.x).normalized;
            Vector3 worldTangent = ribbonRotation * localTangent;
            float tangentComponent = Vector3.Dot(inwardNormal, worldTangent);
            float absTangent = Mathf.Abs(tangentComponent);
            if (separation > 0f && absTangent > RibbonSpeculativeTangentThreshold)
            {
                cleanedNormal = inwardNormal;
                return false;
            }

            if (absTangent <= RibbonNormalTangentTolerance)
            {
                cleanedNormal = inwardNormal;
                return true;
            }

            Vector3 projected = inwardNormal - (worldTangent * tangentComponent);
            float projectedSqr = projected.sqrMagnitude;
            if (projectedSqr < 0.01f)
            {
                cleanedNormal = inwardNormal;
                return false;
            }

            cleanedNormal = projected / Mathf.Sqrt(projectedSqr);
            return true;
        }

        internal static bool ShouldIgnoreSphereSpeculativeContact(
            float separation,
            float minimumSeparation,
            float linearClosingSpeed,
            float deltaTime,
            float contactOffset)
            => separation > minimumSeparation + SphereMeshContactSeparationWindow
                || separation > contactOffset + (Mathf.Max(0f, linearClosingSpeed) * deltaTime);

        internal static float EvaluateCubeImpactMaxImpulse(float mass, float linearClosingSpeed, float restitution, int contactCount)
            => EvaluateConfiguredCubeImpactMaxImpulse(mass, linearClosingSpeed, restitution, contactCount, DefaultCubeImpactMaximumKickSpeed);

        // Callers pass the count of accepted contacts, which is always positive before the cap runs.
        internal static float EvaluateConfiguredCubeImpactMaxImpulse(float mass, float linearClosingSpeed, float restitution, int contactCount, float maximumKickSpeed)
            => mass * (Mathf.Clamp(maximumKickSpeed, 0f, 10f) + ((1f + restitution) * Mathf.Max(0f, linearClosingSpeed))) / contactCount;

        internal static Vector3 EvaluatePivotSwingDampingForce(Vector3 pivotToCenter, Vector3 angularVelocity, float forceScale)
            => -forceScale * Vector3.Cross(angularVelocity, pivotToCenter);

        internal static void UpdateGrabDepthInput(float input, ref float currentInput, ref float heldTime)
        {
            input = Mathf.Clamp(input, -1f, 1f);
            if ((input > 0f) != (currentInput > 0f) || (input < 0f) != (currentInput < 0f))
                heldTime = 0f;

            currentInput = input;
        }

        internal static float EvaluateGrabDepthDelta(float depth, float input, float heldTime, float deltaTime)
        {
            float speedIntegral = GrabDepthSpeedIntegral(heldTime + deltaTime) - GrabDepthSpeedIntegral(heldTime);
            return Mathf.Max(GrabDepthMaximumSpeed * input * speedIntegral, -depth);
        }

        private static float GrabDepthSpeedIntegral(float time)
        {
            if (time <= 0.5f)
                return (0.1f * time) + (0.9f * time * time);

            return 0.275f + (time - 0.5f);
        }

        // Two rigid grip points cannot follow a changing hand separation. Preserve their
        // shared midpoint instead of letting one hand drag the whole body.
        internal static void ProjectSharedGrabTargets(
            Vector3 primary,
            Vector3 secondary,
            Vector3 physicalLever,
            out Vector3 primaryTarget,
            out Vector3 secondaryTarget)
        {
            Vector3 desiredLever = secondary - primary;
            float distance = desiredLever.magnitude;
            Vector3 lever = distance > 0.000001f
                ? desiredLever * (physicalLever.magnitude / distance)
                : physicalLever;
            Vector3 midpoint = (primary + secondary) * 0.5f;
            primaryTarget = midpoint - (lever * 0.5f);
            secondaryTarget = midpoint + (lever * 0.5f);
        }

        // Second-grip spring/damper solved implicitly at the actual lever arm. The rotational
        // effective mass 1/(arm dot inverseI arm) keeps the stiff 6Hz response stable for close
        // or opposite-face grips where a raw explicit gain would overshoot inside one step.
        internal static Vector3 EvaluateSecondaryGripTorque(
            Vector3 lever,
            Vector3 error,
            Vector3 targetVelocity,
            Vector3 pointVelocity,
            Vector3 inertiaTensor,
            Quaternion bodyRotation,
            Quaternion inertiaTensorRotation,
            float deltaTime,
            float mass,
            float frequency)
        {
            float leverSquared = lever.sqrMagnitude;
            if (leverSquared < 0.0000000001f)
                return Vector3.zero;

            float omega = Mathf.PI * 2f * frequency;
            Vector3 acceleration = Vector3.ProjectOnPlane(
                (omega * omega * error) + (2f * omega * (targetVelocity - pointVelocity)),
                lever);
            float accelerationSquared = acceleration.sqrMagnitude;
            if (accelerationSquared < 0.0000000001f)
                return Vector3.zero;

            Vector3 arm = Vector3.Cross(lever, acceleration / Mathf.Sqrt(accelerationSquared));

            // A residual pointing along the grip line has no lever arm and is deliberately free;
            // only a genuinely tangential demand produces a nonzero arm.
            if (arm.sqrMagnitude < leverSquared * 0.0000000001f)
                return Vector3.zero;

            Quaternion frame = bodyRotation * inertiaTensorRotation;
            Vector3 inverseInertia = new(1f / inertiaTensor.x, 1f / inertiaTensor.y, 1f / inertiaTensor.z);
            Vector3 inverseArm = frame * Vector3.Scale(inverseInertia, Quaternion.Inverse(frame) * arm);
            float inverseEffectiveMass = Vector3.Dot(arm, inverseArm);
            float damping = 1f + (omega * deltaTime);
            Vector3 force = acceleration / (inverseEffectiveMass * damping * damping);
            force = Vector3.ClampMagnitude(force, mass * MaximumGrabAcceleration);
            return Vector3.Cross(lever, force);
        }

        internal static Vector3 EvaluateGrabPointVelocity(Vector3 velocity, Vector3 gap, float deltaTime)
        {
            float distance = gap.magnitude;
            if (distance == 0f)
                return Vector3.zero;

            Vector3 direction = gap / distance;
            float forwardSpeed = Mathf.Max(0f, Vector3.Dot(velocity, direction));
            float speed = Mathf.Min(distance / deltaTime, forwardSpeed + (MaximumGrabAcceleration * deltaTime));
            return direction * speed;
        }

        internal static void CaptureGrabOffset(
            Vector3 attachPosition,
            Quaternion attachRotation,
            Vector3 bodyPosition,
            Quaternion bodyRotation,
            out Vector3 localCenterOffset,
            out Quaternion localRotationOffset)
        {
            Quaternion inverse = Quaternion.Inverse(attachRotation);
            localCenterOffset = inverse * (bodyPosition - attachPosition);
            localRotationOffset = inverse * bodyRotation;
        }

        internal static void EvaluateHeldPose(
            Vector3 attachPosition,
            Quaternion attachRotation,
            Vector3 localCenterOffset,
            Quaternion localRotationOffset,
            out Vector3 position,
            out Quaternion rotation)
        {
            position = attachPosition + (attachRotation * localCenterOffset);
            rotation = attachRotation * localRotationOffset;
        }

        internal static Vector3 EvaluateLinearVelocity(Vector3 from, Vector3 to, float deltaTime)
            => (to - from) / Mathf.Max(deltaTime, 0.000001f);

        internal static Vector3 EvaluateAngularVelocity(Quaternion from, Quaternion to, float deltaTime)
        {
            Quaternion delta = to * Quaternion.Inverse(from);
            delta.ToAngleAxis(out float degrees, out Vector3 axis);
            if (degrees > 180f)
                degrees -= 360f;
            if (Mathf.Abs(degrees) < 0.0001f || axis.sqrMagnitude < 0.0001f)
                return Vector3.zero;
            return axis.normalized * (degrees * Mathf.Deg2Rad / Mathf.Max(deltaTime, 0.000001f));
        }

        internal static void EvaluateThrowVelocity(
            Vector3 attachFromPosition,
            Quaternion attachFromRotation,
            Vector3 attachToPosition,
            Quaternion attachToRotation,
            float deltaTime,
            Vector3 bodyPosition,
            out Vector3 velocity,
            out Vector3 angularVelocity)
        {
            velocity = EvaluateLinearVelocity(attachFromPosition, attachToPosition, deltaTime);
            angularVelocity = EvaluateAngularVelocity(attachFromRotation, attachToRotation, deltaTime);
            velocity += Vector3.Cross(angularVelocity, bodyPosition - attachToPosition);
        }

        // Measures a point's horizontal offset from the rear-extruded wall boundary: beyond the
        // circle center the offset is taken from the capsule axis instead of the center point.
        internal static Vector3 EvaluateEnclosureRadial(FerrofluidGrabEnclosure enclosure, Vector3 point)
        {
            Vector3 offset = point - enclosure.Center;
            offset.y = 0f;
            float along = Mathf.Clamp(
                Vector3.Dot(offset, enclosure.RearNormal),
                -enclosure.RearExtension,
                0f);
            return offset - (enclosure.RearNormal * along);
        }

        internal static float EvaluateSupportExtent(FerrofluidGrabShape shape, Quaternion rotation, Vector3 direction)
            => EvaluateSupportExtentWithPoint(shape, rotation, direction, out _);

        internal static float EvaluateSupportExtentWithPoint(
            FerrofluidGrabShape shape,
            Quaternion rotation,
            Vector3 direction,
            out Vector3 localSupportPoint)
        {
            if (shape.IsSphere)
            {
                localSupportPoint = Vector3.zero;
                return shape.Radius;
            }

            Vector3 local = Quaternion.Inverse(rotation) * direction;
            Vector3[]? contactVertices = shape.LocalContactVertices;
            if (contactVertices == null)
            {
                localSupportPoint = new Vector3(
                    Mathf.Abs(local.x) > 0.000001f ? Mathf.Sign(local.x) * 0.5f : 0f,
                    Mathf.Abs(local.y) > 0.000001f ? Mathf.Sign(local.y) * 0.5f : 0f,
                    Mathf.Abs(local.z) > 0.000001f ? Mathf.Sign(local.z) * 0.5f : 0f);
                return (Mathf.Abs(local.x) * shape.HalfExtents.x)
                    + (Mathf.Abs(local.y) * shape.HalfExtents.y)
                    + (Mathf.Abs(local.z) * shape.HalfExtents.z);
            }

            // Convex hull vertices live in unit space: scale the query direction by the full world
            // extents once, then take the deepest vertex projection.
            Vector3 scaledDirection = Vector3.Scale(local, shape.HalfExtents * 2f);
            float extent = float.NegativeInfinity;
            Vector3 supportSum = Vector3.zero;
            int supportCount = 0;
            for (int index = 0; index < contactVertices.Length; index++)
            {
                Vector3 vertex = contactVertices[index];
                float projection = Vector3.Dot(scaledDirection, vertex);
                if (projection > extent + 0.000001f)
                {
                    supportSum = vertex;
                    supportCount = 1;
                }
                else if (Mathf.Abs(projection - extent) <= 0.000001f)
                {
                    supportSum += vertex;
                    supportCount++;
                }

                extent = Mathf.Max(extent, projection);
            }

            // Tied deepest vertices average to the real supporting feature: an edge cancels its
            // third axis and a face cancels two, instead of picking an arbitrary corner.
            localSupportPoint = supportCount > 0 ? supportSum / supportCount : Vector3.zero;
            return extent;
        }

        internal static Vector3 ClampEnclosurePosition(
            FerrofluidGrabEnclosure enclosure,
            FerrofluidGrabShape shape,
            Vector3 position,
            Quaternion rotation)
            => ClampEnclosurePositionCore(enclosure, shape, position, rotation, constrainFloor: true);

        // Held grab anchors clamp the pivot by its worst-case swing reach against the rear-stretched
        // wall capsule and rear plane; the floor stays a real physics contact so resting bodies are not hoisted.
        internal static Vector3 ClampEnclosureWallPosition(
            FerrofluidGrabEnclosure enclosure,
            FerrofluidGrabShape shape,
            Vector3 position,
            Quaternion rotation)
        {
            if (!shape.IsSphere)
            {
                // A bounding sphere wholly inside both walls cannot need the exact hull projection.
                float clearance = shape.BoundingRadius + PrecisionContactOffset;
                float radialLimit = enclosure.Radius - clearance;
                if (radialLimit > 0f
                    && Vector3.Dot(position - enclosure.RearPoint, enclosure.RearNormal) > clearance
                    && EvaluateEnclosureRadial(enclosure, position).sqrMagnitude < radialLimit * radialLimit)
                {
                    return position;
                }
            }

            return ClampEnclosurePositionCore(enclosure, shape, position, rotation, constrainFloor: false);
        }

        // constrainFloor keeps the analytic floor so a caller cannot shove a body through the
        // ground; the wall-only path leaves the floor to the real physics contacts.
        private static Vector3 ClampEnclosurePositionCore(
            FerrofluidGrabEnclosure enclosure,
            FerrofluidGrabShape shape,
            Vector3 position,
            Quaternion rotation,
            bool constrainFloor)
        {
            Vector3 velocity = Vector3.zero;
            for (int pass = 0; pass < EnclosureProjectionPasses; pass++)
                ConstrainWalls(enclosure, shape, ref position, ref velocity, rotation, 0f, constrainFloor);
            return position;
        }

        // The wall capsule and rear wall are analytic so the region can stay unbounded vertically
        // while the floor remains a real Unity collider for the contact solver. The predicted next pose is
        // also constrained so a fast or spinning body never leaves the D for a displayed physics tick.
        internal static void EnforceEnclosure(
            FerrofluidGrabEnclosure enclosure,
            FerrofluidGrabShape shape,
            Vector3 position,
            Quaternion rotation,
            Vector3 velocity,
            Vector3 angularVelocity,
            Vector3 pendingVelocityDelta,
            float deltaTime,
            float restitution,
            out Vector3 constrainedPosition,
            out Vector3 constrainedVelocity)
        {
            EnforceEnclosureFromMassFrame(
                enclosure,
                shape,
                position,
                rotation,
                velocity,
                angularVelocity,
                Vector3.zero,
                pendingVelocityDelta,
                deltaTime,
                restitution,
                out constrainedPosition,
                out constrainedVelocity);
        }

        internal static void EnforceEnclosureFromMassFrame(
            FerrofluidGrabEnclosure enclosure,
            FerrofluidGrabShape shape,
            Vector3 position,
            Quaternion rotation,
            Vector3 velocity,
            Vector3 angularVelocity,
            Vector3 centerOfMass,
            Vector3 pendingVelocityDelta,
            float deltaTime,
            float restitution,
            out Vector3 constrainedPosition,
            out Vector3 constrainedVelocity)
            => EnforceEnclosureFromMassFrame(
                enclosure,
                shape,
                position,
                rotation,
                velocity,
                angularVelocity,
                centerOfMass,
                pendingVelocityDelta,
                deltaTime,
                restitution,
                DefaultWallLockAngleDegrees,
                out constrainedPosition,
                out constrainedVelocity);

        internal static void EnforceEnclosureFromMassFrame(
            FerrofluidGrabEnclosure enclosure,
            FerrofluidGrabShape shape,
            Vector3 position,
            Quaternion rotation,
            Vector3 velocity,
            Vector3 angularVelocity,
            Vector3 centerOfMass,
            Vector3 pendingVelocityDelta,
            float deltaTime,
            float restitution,
            float wallLockAngleDegrees,
            out Vector3 constrainedPosition,
            out Vector3 constrainedVelocity)
        {
            // Only the side wall capsule and rear plane are analytic for free bodies: the floor stays a
            // real physics collider so impacts keep their CCD rebound instead of being cancelled.
            for (int pass = 0; pass < EnclosureProjectionPasses; pass++)
                ConstrainWalls(enclosure, shape, ref position, ref velocity, rotation, restitution, false, wallLockAngleDegrees);

            // The solver applies pending forces (gravity) after this callback, so the predicted
            // landing velocity includes them or a fast body slips a little outside every tick.
            Vector3 incoming = velocity + pendingVelocityDelta;
            Quaternion predictedRotation = PredictRotation(rotation, angularVelocity, deltaTime);

            // The origin follows an arc around an offset mass centre, not its instantaneous tangent.
            Vector3 rotationalCorrection = Vector3.zero;
            if (centerOfMass.sqrMagnitude > 0f)
            {
                Vector3 centerOffset = rotation * centerOfMass;
                Vector3 predictedCenterOffset = predictedRotation * centerOfMass;
                rotationalCorrection = ((centerOffset - predictedCenterOffset) / deltaTime)
                    + Vector3.Cross(angularVelocity, centerOffset);
            }

            Vector3 predictedVelocity = incoming + rotationalCorrection;
            Vector3 predicted = position + (predictedVelocity * deltaTime);
            Vector3 incomingStepVelocity = predictedVelocity;

            // Predicted penetration resolves the wall contact on this timestep's frame: the
            // outward component reflects at the shared restitution instead of the position clamp
            // silently stopping the body, while tangential and upward motion stay untouched.
            ConstrainWalls(enclosure, shape, ref predicted, ref predictedVelocity, predictedRotation, restitution, false, wallLockAngleDegrees);
            ConstrainWalls(enclosure, shape, ref predicted, ref predictedVelocity, rotation, restitution, false, wallLockAngleDegrees);
            if (predictedVelocity != incomingStepVelocity)
            {
                velocity = predictedVelocity - rotationalCorrection - pendingVelocityDelta;
                predicted = position + (predictedVelocity * deltaTime);
            }

            // Corner-level projections keep the final containment guarantee; the residual folds
            // back into velocity so no displayed tick lands outside.
            Vector3 clampedPredicted = ClampEnclosurePositionCore(enclosure, shape, predicted, predictedRotation, constrainFloor: false);
            clampedPredicted = ClampEnclosurePositionCore(enclosure, shape, clampedPredicted, rotation, constrainFloor: false);
            if (clampedPredicted != predicted)
                velocity += (clampedPredicted - predicted) / Mathf.Max(deltaTime, 0.000001f);

            constrainedPosition = position;
            constrainedVelocity = velocity;
        }

        private static Quaternion PredictRotation(Quaternion rotation, Vector3 angularVelocity, float deltaTime)
        {
            float radians = angularVelocity.magnitude;
            if (radians < 0.000001f)
                return rotation;
            return Quaternion.AngleAxis(radians * Mathf.Rad2Deg * deltaTime, angularVelocity / radians) * rotation;
        }

        internal static FluidSpringState ApplyFluidImpulse(FluidSpringState state, Vector3 deltaVelocity)
        {
            state.Velocity -= deltaVelocity;
            return state;
        }

        internal static FluidSpringState IntegrateFluidSpring(FluidSpringState state, float strength, float damping, float deltaTime)
        {
            float remaining = Mathf.Max(deltaTime, 0f);
            while (remaining > 0f)
            {
                float step = Mathf.Min(remaining, FluidSpringMaximumStep);
                state.Velocity += ((-state.Offset * strength) - (state.Velocity * damping)) * step;
                state.Offset += state.Velocity * step;
                remaining -= step;
            }

            return state;
        }

        internal static bool TryResolveEnclosure(Transform playerAnchor, out FerrofluidGrabEnclosure enclosure)
        {
            Vector3 playerPosition = playerAnchor.position;
            Vector3 forward = playerAnchor.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.000001f ? forward.normalized : Vector3.forward;
            FerrofluidEnvironmentObjects.EvaluatePlacement(
                FerrofluidSurfaceShape.RoundedCube,
                out Vector3 cubeCenter,
                out _);
            FerrofluidEnvironmentObjects.EvaluatePlacement(
                FerrofluidSurfaceShape.Sphere,
                out Vector3 sphereCenter,
                out _);
            Vector3 bestCenter = default;
            float bestRadius = float.MaxValue;
            bool found = false;
            foreach (CurvedCanvasSettings settings in Resources.FindObjectsOfTypeAll<CurvedCanvasSettings>())
            {
                if (!settings.isActiveAndEnabled)
                    continue;
                Canvas canvas = settings.canvas;
                if (canvas == null)
                    continue;
                Transform root = canvas.rootCanvas.transform;
                float sourceRadius = settings.radius;
                float worldRadius = sourceRadius * root.lossyScale.z;
                if (worldRadius < MinimumEnclosureRadius)
                    continue;

                // The curve's circle center sits behind the canvas, so the player inside it is on
                // the canvas's negative-forward side. The menu itself must sit in front of the rig.
                if (Vector3.Dot(root.forward, playerPosition - root.position) >= 0f
                    || Vector3.Dot(forward, root.position - playerPosition) <= 0f)
                    continue;

                Vector3 center = root.TransformPoint(0f, 0f, -sourceRadius);
                if (!CircleContains(center, worldRadius, playerPosition)
                    || !CircleContains(center, worldRadius, cubeCenter)
                    || !CircleContains(center, worldRadius, sphereCenter))
                    continue;

                if (worldRadius < bestRadius)
                {
                    bestRadius = worldRadius;
                    bestCenter = center;
                    found = true;
                }
            }

            if (!found)
            {
                enclosure = default;
                return false;
            }

            enclosure = CreateMenuEnclosure(bestCenter, bestRadius, playerPosition, forward, 0f);
            return true;
        }

        // Keep the front contact point fixed while flattening the menu arc and widening the sides.
        internal static FerrofluidGrabEnclosure CreateMenuEnclosure(
            Vector3 center,
            float radius,
            Vector3 playerPosition,
            Vector3 forward,
            float floorY)
        {
            float expanded = radius * MenuEnclosureRadiusScale;
            Vector3 shifted = center - (forward * (expanded - radius));
            return CreateEnclosure(shifted, expanded, playerPosition, forward, floorY);
        }

        // The rear boundary is a plane tangent to the capsule's round rear cap rather than a
        // blade chopping the corridor through its widest diameter, so the cap pole sits at the
        // requested distance behind the player. Subtracting the radius makes the plane tangent
        // to the cap; a circle already reaching farther back keeps its natural rear cap instead
        // of being shrunk or flattened.
        internal static FerrofluidGrabEnclosure CreateEnclosure(
            Vector3 center,
            float radius,
            Vector3 playerPosition,
            Vector3 forward,
            float floorY)
        {
            Vector3 desiredRear = playerPosition - (forward * RearPlaneDistance);
            float rearExtension = Mathf.Max(
                0f,
                Vector3.Dot(center - desiredRear, forward) - radius);
            Vector3 rearPoint = center - (forward * (rearExtension + radius));
            return new FerrofluidGrabEnclosure(
                center,
                radius,
                rearPoint,
                forward,
                floorY,
                rearExtension);
        }

        // Resolve wall contact slip using the sphere's inertia, so rolling into the wall
        // transfers spin into lift.
        internal static void ApplySphereWallFriction(
            Vector3 incomingVelocity,
            Vector3 reflectedVelocity,
            Vector3 angularVelocity,
            float radius,
            float inertiaPerMass,
            float friction,
            out Vector3 velocity,
            out Vector3 spin)
        {
            velocity = reflectedVelocity;
            spin = angularVelocity;
            Vector3 normalDelta = reflectedVelocity - incomingVelocity;
            normalDelta.y = 0f;
            if (normalDelta.sqrMagnitude <= 0.0000000001f)
                return;

            Vector3 outwardNormal = -normalDelta.normalized;
            Vector3 contactArm = outwardNormal * radius;
            Vector3 slip = reflectedVelocity + Vector3.Cross(angularVelocity, contactArm);
            slip -= outwardNormal * Vector3.Dot(slip, outwardNormal);
            Vector3 requiredDelta = -slip / (1f + ((radius * radius) / inertiaPerMass));
            Vector3 deltaVelocity = Vector3.ClampMagnitude(requiredDelta, friction * normalDelta.magnitude);
            velocity += deltaVelocity;
            spin += Vector3.Cross(contactArm, deltaVelocity) / inertiaPerMass;
        }

        private static bool CircleContains(Vector3 center, float radius, Vector3 point)
        {
            float distanceX = point.x - center.x;
            float distanceZ = point.z - center.z;
            return ((distanceX * distanceX) + (distanceZ * distanceZ)) < radius * radius;
        }

        private static float EvaluateConstrainedWallRestitution(
            Vector3 velocity,
            Vector3 outwardNormal,
            float restitution,
            float wallLockAngleDegrees)
        {
            float incomingNormalSpeed = Mathf.Max(0f, Vector3.Dot(velocity, outwardNormal));
            float tangentialSpeed = EvaluateHorizontalTangentialSpeed(velocity, -outwardNormal);
            return EvaluateWallBounceRestitution(
                incomingNormalSpeed,
                tangentialSpeed,
                restitution,
                wallLockAngleDegrees);
        }

        private static void ConstrainWalls(
            FerrofluidGrabEnclosure enclosure,
            FerrofluidGrabShape shape,
            ref Vector3 position,
            ref Vector3 velocity,
            Quaternion rotation,
            float restitution,
            bool constrainFloor,
            float wallLockAngleDegrees = DefaultWallLockAngleDegrees)
        {
            if (constrainFloor)
            {
                ConstrainPlane(
                    Vector3.down,
                    new Vector3(position.x, enclosure.FloorY, position.z),
                    EvaluateSupportExtent(shape, rotation, Vector3.down),
                    ref position,
                    ref velocity,
                    restitution);
            }

            ConstrainPlane(
                -enclosure.RearNormal,
                enclosure.RearPoint,
                EvaluateSupportExtent(shape, rotation, enclosure.RearNormal),
                ref position,
                ref velocity,
                EvaluateConstrainedWallRestitution(velocity, -enclosure.RearNormal, restitution, wallLockAngleDegrees));
            if (shape.IsSphere)
            {
                Vector3 radial = EvaluateEnclosureRadial(enclosure, position);
                float distance = radial.magnitude;
                Vector3 radialDirection = distance > 0.000001f ? radial / distance : enclosure.RearNormal;
                float overflow = (distance + shape.Radius) - enclosure.Radius;
                if (overflow > 0f)
                {
                    position -= radialDirection * overflow;
                    float outward = Vector3.Dot(velocity, radialDirection);
                    if (outward > 0f)
                    {
                        float wallRestitution = EvaluateConstrainedWallRestitution(velocity, radialDirection, restitution, wallLockAngleDegrees);
                        velocity -= radialDirection * (outward * (1f + wallRestitution));
                    }
                }

                return;
            }

            // A rotated box's transverse corners matter: the capsule test keeps the worst corner's
            // radial distance inside the swept circle. Shrinking the center's radial offset is convex
            // in the scale factor, so bisection finds the exact boundary without oscillating.
            if (MaxBoxCornerRadial(enclosure, shape, position, rotation, out _) > enclosure.Radius)
            {
                float low = 0f;
                float high = 1f;
                Vector3 centerOffset = EvaluateEnclosureRadial(enclosure, position);
                for (int iteration = 0; iteration < 16; iteration++)
                {
                    float mid = (low + high) * 0.5f;
                    Vector3 probe = position - (centerOffset * (1f - mid));
                    if (MaxBoxCornerRadial(enclosure, shape, probe, rotation, out _) > enclosure.Radius)
                        high = mid;
                    else
                        low = mid;
                }

                position -= centerOffset * (1f - low);
                Vector3 radial = EvaluateEnclosureRadial(enclosure, position);
                float radialDistance = radial.magnitude;
                Vector3 radialDirection = radialDistance > 0.000001f ? radial / radialDistance : enclosure.RearNormal;
                float outward = Vector3.Dot(velocity, radialDirection);
                if (outward > 0f)
                {
                    float wallRestitution = EvaluateConstrainedWallRestitution(velocity, radialDirection, restitution, wallLockAngleDegrees);
                    velocity -= radialDirection * (outward * (1f + wallRestitution));
                }
            }
        }

        private static float MaxBoxCornerRadial(
            FerrofluidGrabEnclosure enclosure,
            FerrofluidGrabShape shape,
            Vector3 position,
            Quaternion rotation,
            out int worstCorner)
        {
            float worst = 0f;
            worstCorner = 0;
            Vector3[]? vertices = shape.LocalContactVertices;
            int count = vertices != null ? vertices.Length : 8;
            for (int corner = 0; corner < count; corner++)
            {
                Vector3 local = vertices != null
                    ? Vector3.Scale(vertices[corner], shape.HalfExtents * 2f)
                    : new Vector3(
                        (corner & 1) == 0 ? -shape.HalfExtents.x : shape.HalfExtents.x,
                        (corner & 2) == 0 ? -shape.HalfExtents.y : shape.HalfExtents.y,
                        (corner & 4) == 0 ? -shape.HalfExtents.z : shape.HalfExtents.z);
                float radius = EvaluateEnclosureRadial(enclosure, position + (rotation * local)).magnitude;
                if (radius > worst)
                {
                    worst = radius;
                    worstCorner = corner;
                }
            }

            return worst;
        }

        private static void ConstrainPlane(
            Vector3 outwardNormal,
            Vector3 planePoint,
            float inwardExtent,
            ref Vector3 position,
            ref Vector3 velocity,
            float restitution)
        {
            float depth = Vector3.Dot(position - planePoint, -outwardNormal);
            float penetration = inwardExtent - depth;
            if (penetration <= 0f)
                return;
            position -= outwardNormal * penetration;
            float outward = Vector3.Dot(velocity, outwardNormal);
            if (outward > 0f)
                velocity -= outwardNormal * (outward * (1f + restitution));
        }
    }

    // Both hands are sampled every input frame so a trigger rise is never lost when the pointer
    // switches hands on the same frame the trigger crosses the threshold.
    internal sealed class FerrofluidTriggerTracker
    {
        private float _leftPrevious;
        private float _rightPrevious;
        private bool _initialized;

        internal void Update(float leftTrigger, float rightTrigger, out bool leftCrossing, out bool rightCrossing)
        {
            if (!_initialized)
            {
                _initialized = true;
                _leftPrevious = leftTrigger;
                _rightPrevious = rightTrigger;
            }

        private float _firstReleaseTime;
            leftCrossing = FerrofluidGrabPhysics.IsGrabTriggerCrossing(_leftPrevious, leftTrigger);
            rightCrossing = FerrofluidGrabPhysics.IsGrabTriggerCrossing(_rightPrevious, rightTrigger);
        private float _secondReleaseTime;
            _leftPrevious = leftTrigger;
            _rightPrevious = rightTrigger;
        }
    }

    // At most two hands and two targets: a hand holds at most one object, an object has at most one owner.
    internal sealed class FerrofluidGrabOwnership
    {
        private object? _firstTarget;
        private object? _firstHand;
                _firstReleaseTime = float.PositiveInfinity;
        private object? _secondTarget;
        private object? _secondHand;

        // A target may be claimed by both hands at once; the first slot's grip stays primary.
        internal bool TryAcquire(object hand, object target)
        {
            if (HeldTarget(hand) != null)
                _secondReleaseTime = float.PositiveInfinity;
                return false;
            if (_firstTarget == null)
            {
                _firstTarget = target;
                _firstHand = hand;
                return true;
        internal void ObserveTrigger(object hand, bool active, float triggerValue, float sampleTime)
        {
            if (_firstHand == hand)
                UpdateReleaseTime(ref _firstReleaseTime, active, triggerValue, sampleTime);
            else if (_secondHand == hand)
                UpdateReleaseTime(ref _secondReleaseTime, active, triggerValue, sampleTime);
        }

        internal bool IsReleaseDue(object hand, float physicsTime)
        {
            if (_firstHand == hand)
                return physicsTime >= _firstReleaseTime;

            return _secondHand == hand && physicsTime >= _secondReleaseTime;
        }

        private static void UpdateReleaseTime(ref float releaseTime, bool active, float triggerValue, float sampleTime)
        {
            if (!active)
                releaseTime = float.NegativeInfinity;
            else if (FerrofluidGrabPhysics.ShouldReleaseGrab(triggerValue))
                releaseTime = Mathf.Min(releaseTime, sampleTime + FerrofluidGrabTargetHistory.WindowSeconds);
            else
                releaseTime = float.PositiveInfinity;
        }

            }

            if (_secondTarget == null)
            {
                _secondTarget = target;
                _secondHand = hand;
                return true;
            }

            return false;
        }

        internal object? OwnerOf(object target)
        {
            if (_firstTarget == target)
                return _firstHand;
            if (_secondTarget != target)
                return null;
            return _secondHand;
        }

        internal object? SecondaryOwnerOf(object target)
        {
            if (_firstTarget == target && _secondTarget == target)
                return _secondHand;
            return null;
        }

        internal object? HeldTarget(object hand)
        {
            if (_firstHand == hand)
                return _firstTarget;
            if (_secondHand != hand)
                return null;
            return _secondTarget;
        }

        internal object? ReleaseTarget(object target)
        {
            object? hand = OwnerOf(target);
            if (_firstTarget == target)
            {
                _firstTarget = null;
                _firstHand = null;
            }

            if (_secondTarget == target)
            {
                _secondTarget = null;
                _secondHand = null;
            }

            CompactSlots();
            return hand;
        }

        // One hand's grip releases without disturbing the other grip on a shared target.
        internal object? ReleaseHand(object hand)
        {
            object? target = HeldTarget(hand);
            if (target == null)
                return null;

            if (_firstHand == hand)
            {
                _firstTarget = null;
                _firstHand = null;
            }
            else
            {
                _secondTarget = null;
                _secondHand = null;
            }

            _firstReleaseTime = _secondReleaseTime;
            CompactSlots();
            return target;
        }

        // Deleting the first slot promotes the second so the oldest remaining grip stays primary.
        private void CompactSlots()
        {
            if (_firstTarget != null)
                return;

            _firstTarget = _secondTarget;
            _firstHand = _secondHand;
            _secondTarget = null;
            _secondHand = null;
        }
    }
}
