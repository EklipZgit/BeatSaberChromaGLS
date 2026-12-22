#if !V1_29_1
using Unity.Collections;
using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGrabbable
    {
        private int _ownColliderInstanceId;
        private int _wallColliderInstanceId;
        private int _floorColliderInstanceId;
        private volatile float _inverseInertiaScale = 1f;
        private float _cubeImpactRotationalResistance = FerrofluidGrabPhysics.DefaultCubeImpactRotationalResistance;
        private bool _contactModifySubscribed;
        private bool _sphereContactBody;
        private FerrofluidMenuLightContacts? _menuLightContacts;
        private volatile float _contactDeltaTime;
        private volatile float _contactWallRestitution = FerrofluidGrabPhysics.FloorRestitution;
        private volatile float _contactWallFriction = FerrofluidGrabPhysics.WallFriction;
        private volatile float _contactWallLockAngleDegrees = FerrofluidGrabPhysics.DefaultWallLockAngleDegrees;
        private volatile float _contactSphereRestitution = FerrofluidGrabPhysics.SphereRestitution;
        private volatile float _contactNativeBounceThreshold = 2f;
#if PRE_V1_40_8
        private volatile float _contactVelocityX;
        private volatile float _contactVelocityY;
        private volatile float _contactVelocityZ;
        private volatile float _contactAngularVelocityX;
        private volatile float _contactAngularVelocityY;
        private volatile float _contactAngularVelocityZ;
#endif
#if !PRE_V1_40_8
        private volatile bool _spinImpactActive;
        private volatile float _contactMaximumKickSpeed;
        private float _cubeImpactMaximumKickSpeed = FerrofluidGrabPhysics.DefaultCubeImpactMaximumKickSpeed;
        private float _ownMass;
        private float _speculativeContactOffset;
        private float _sphereSpeculativeContactOffset;
#endif

        private void InitializeContactModification()
        {
            CacheContactPhysicsValues();
            _wallColliderInstanceId = _world != null ? _world.ConfigureEnclosure(_enclosure) : 0;
            _menuLightContacts = _world?.MenuLightContacts;
            if (_grabShape.IsSphere)
            {
                SphereCollider collider = _colliderObject!.GetComponent<SphereCollider>();
                collider.hasModifiableContacts = true;
                _ownColliderInstanceId = collider.GetInstanceID();
                _sphereContactBody = true;
#if !PRE_V1_40_8
                _sphereSpeculativeContactOffset = collider.contactOffset + Physics.defaultContactOffset;
#endif
            }

            if (!_grabShape.IsSphere)
            {
                _cubeCollider.hasModifiableContacts = true;
                _ownColliderInstanceId = _cubeCollider.GetInstanceID();
#if !PRE_V1_40_8
                _ownMass = _body.mass;
                _speculativeContactOffset = _cubeCollider.contactOffset + Physics.defaultContactOffset;
#endif
            }

            SubscribeContactModification();
        }

        private void CacheFloorContactId(Collider floorCollider)
        {
            _floorColliderInstanceId = floorCollider.GetInstanceID();
        }

        private void UpdateInverseInertiaScale(float deltaTime)
        {
#if !PRE_V1_40_8
            _contactMaximumKickSpeed = _cubeImpactMaximumKickSpeed;
#endif
            bool eligible = !_grabShape.IsSphere
#if PRE_V1_40_8
                && _attachTransform == null
#endif
                && _spinTestPhase == SpinPhase.Idle;
            Vector3 localAngularVelocity = Quaternion.Inverse(_body.rotation) * _body.angularVelocity;
            bool active = eligible
                && FerrofluidGrabPhysics.IsCubeImpactSpinActive(localAngularVelocity);
#if !PRE_V1_40_8
            _spinImpactActive = active;
#endif
            _inverseInertiaScale = active
                ? FerrofluidGrabPhysics.EvaluateConfiguredCubeImpactInverseInertiaScale(localAngularVelocity, _cubeImpactRotationalResistance)
                : 1f;
        }

        private void SubscribeContactModification()
        {
            if (_contactModifySubscribed || _ownColliderInstanceId == 0 || !isActiveAndEnabled)
                return;
            Physics.ContactModifyEvent += OnContactModify;
            Physics.ContactModifyEventCCD += OnContactModifyCCD;
            _contactModifySubscribed = true;
        }

        private void UnsubscribeContactModification()
        {
            if (!_contactModifySubscribed)
                return;
            Physics.ContactModifyEvent -= OnContactModify;
            Physics.ContactModifyEventCCD -= OnContactModifyCCD;
            _contactModifySubscribed = false;
        }

        private static bool IsContactIgnored(ulong ignoredMask, bool[]? ignoredContacts, int index)
            => index < 64
                ? (ignoredMask & (1UL << index)) != 0UL
                : ignoredContacts != null && ignoredContacts[index];

        private static void MarkContactIgnored(ref ulong ignoredMask, bool[]? ignoredContacts, int index)
        {
            if (index < 64)
                ignoredMask |= 1UL << index;
            else if (ignoredContacts != null)
                ignoredContacts[index] = true;
        }

        private bool TryFindRibbonCollider(int colliderInstanceId, out RibbonColliderInfo ribbon)
        {
            RibbonColliderInfo[] ribbons = _menuLightContacts != null
                ? _menuLightContacts.RibbonColliders
                : System.Array.Empty<RibbonColliderInfo>();
            for (int i = 0; i < ribbons.Length; i++)
            {
                if (ribbons[i].ColliderInstanceId != colliderInstanceId)
                    continue;

                ribbon = ribbons[i];
                return true;
            }

            ribbon = default;
            return false;
        }

        internal void SetNativeBounceThreshold(float bounceThreshold)
        {
            _nativeBounceThreshold = bounceThreshold;
            _contactNativeBounceThreshold = bounceThreshold;
        }

        private void CacheContactPhysicsValues()
        {
            float baseRestitution = _grabShape.IsSphere ? _sphereRestitution : _cubeRestitution;
            _contactWallRestitution = FerrofluidGrabPhysics.EvaluateWallRestitution(baseRestitution, _wallRestitutionScale);
            _contactWallFriction = _wallFriction;
            _contactWallLockAngleDegrees = _wallLockAngleDegrees;
            _contactSphereRestitution = _sphereRestitution;
        }

        private Vector3 ReadOwnLinearVelocity(ModifiableContactPair pair, bool first)
        {
#if PRE_V1_40_8
            return new Vector3(_contactVelocityX, _contactVelocityY, _contactVelocityZ);
#else
            return first ? pair.bodyVelocity : pair.otherBodyVelocity;
#endif
        }

        private Vector3 ReadOwnAngularVelocity(ModifiableContactPair pair, bool first)
        {
#if PRE_V1_40_8
            return new Vector3(_contactAngularVelocityX, _contactAngularVelocityY, _contactAngularVelocityZ);
#else
            return first ? pair.bodyAngularVelocity : pair.otherBodyAngularVelocity;
#endif
        }

        private Vector3 EvaluateOwnContactPointVelocity(ModifiableContactPair pair, bool first, Vector3 point)
        {
            Vector3 ownPosition = first ? pair.position : pair.otherPosition;
            return ReadOwnLinearVelocity(pair, first)
                + Vector3.Cross(ReadOwnAngularVelocity(pair, first), point - ownPosition);
        }

        private void GateNativeBounceThreshold(ModifiableContactPair pair, bool first, float normalSign)
        {
            for (int c = 0; c < pair.contactCount; c++)
            {
                Vector3 inwardNormal = pair.GetNormal(c) * normalSign;
                if (IsBelowNativeBounceThreshold(pair, c, first, inwardNormal))
                    pair.SetBounciness(c, 0f);
            }
        }

        private void ModifyCubeFloorContacts(ModifiableContactPair pair, bool first, float normalSign)
        {
            GateNativeBounceThreshold(pair, first, normalSign);

            // A nearby corner can be lifting while the solver loads a different, separated
            // corner. Giving that predictive contact friction can turn the cube before it lands.
            for (int c = 0; c < pair.contactCount; c++)
            {
                if (pair.GetSeparation(c) <= CubeFrictionContactGap)
                    continue;

                pair.SetStaticFriction(c, 0f);
                pair.SetDynamicFriction(c, 0f);
            }
        }

        private bool IsBelowNativeBounceThreshold(ModifiableContactPair pair, int index, bool first, Vector3 inwardNormal)
        {
            Vector3 point = pair.GetPoint(index);
            Vector3 ownPointVelocity = EvaluateOwnContactPointVelocity(pair, first, point);
            bool otherHasBody = (first ? pair.otherBodyInstanceID : pair.bodyInstanceID) != 0;
            Vector3 otherPointVelocity = Vector3.zero;
#if !PRE_V1_40_8
            if (otherHasBody)
            {
                Vector3 otherPosition = first ? pair.otherPosition : pair.position;
                Vector3 otherLinearVelocity = first ? pair.otherBodyVelocity : pair.bodyVelocity;
                Vector3 otherAngularVelocity = first ? pair.otherBodyAngularVelocity : pair.bodyAngularVelocity;
                otherPointVelocity = otherLinearVelocity + Vector3.Cross(otherAngularVelocity, point - otherPosition);
            }
#endif

            Vector3 relativePointVelocity = ownPointVelocity - otherPointVelocity;
            float gravityStep = otherHasBody
                ? 0f
                : FerrofluidGrabPhysics.GravityMagnitude * _contactDeltaTime * Mathf.Max(0f, inwardNormal.y);
            float closingAfterGravity = -Vector3.Dot(relativePointVelocity, inwardNormal) + gravityStep;
            return closingAfterGravity < _contactNativeBounceThreshold;
        }

        // Physics-thread callback: only cached IDs, mass, offset, and the volatile spin state may be read here.
        private void OnContactModify(PhysicsScene scene, NativeArray<ModifiableContactPair> contacts)
            => ModifyContacts(contacts, isCcd: false);

        private void OnContactModifyCCD(PhysicsScene scene, NativeArray<ModifiableContactPair> contacts)
            => ModifyContacts(contacts, isCcd: true);

        private void ModifyContacts(NativeArray<ModifiableContactPair> contacts, bool isCcd)
        {
#if FERROFLUID_TWEAKS
            FerrofluidStutterCounters.IncrementContactModify(contacts.Length);
#endif
            if (_sphereContactBody)
            {
                OnSphereContactModify(contacts, isCcd);
                return;
            }

            float scale = _inverseInertiaScale;
#if PRE_V1_40_8
            if (scale >= 1f && _wallColliderInstanceId == 0 && _menuLightContacts == null)
                return;
#endif
#if !PRE_V1_40_8
            bool spinActive = _spinImpactActive;
            float maximumKick = _contactMaximumKickSpeed;
            float deltaTime = _contactDeltaTime;
#endif

            for (int i = 0; i < contacts.Length; i++)
            {
                ModifiableContactPair pair = contacts[i];
                bool first = pair.colliderInstanceID == _ownColliderInstanceId;
                if (!first && pair.otherColliderInstanceID != _ownColliderInstanceId)
                    continue;

                float normalSign = (first ? 1f : -1f) * (isCcd ? -1f : 1f);
                bool floor = pair.colliderInstanceID == _floorColliderInstanceId
                    || pair.otherColliderInstanceID == _floorColliderInstanceId;
                if (floor)
                {
                    ModifyCubeFloorContacts(pair, first, normalSign);
                    continue;
                }

                int otherColliderInstanceId = first ? pair.otherColliderInstanceID : pair.colliderInstanceID;
                int contactCount = pair.contactCount;
                ulong ignoredMask = 0UL;
                bool[]? ignoredContacts = contactCount > 64 ? new bool[contactCount] : null;
                bool wall = pair.colliderInstanceID == _wallColliderInstanceId
                    || pair.otherColliderInstanceID == _wallColliderInstanceId;
                if (wall)
                {
                    bool anyAligned = false;
                    for (int c = 0; c < contactCount; c++)
                    {
                        if (!FerrofluidGrabPhysics.TryResolveCubeWallContactNormal(
                            _enclosure,
                            pair.GetPoint(c),
                            pair.GetNormal(c) * normalSign,
                            out _))
                        {
                            continue;
                        }

                        anyAligned = true;
                        break;
                    }

                    Vector3 ownLinearVelocity = ReadOwnLinearVelocity(pair, first);
                    Vector3 ownAngularVelocity = ReadOwnAngularVelocity(pair, first);
                    Vector3 ownPosition = first ? pair.position : pair.otherPosition;
                    float wallDeltaTime = _contactDeltaTime;
                    bool anyPenetrating = false;
                    float minimumPositiveSeparation = float.MaxValue;
                    for (int c = 0; c < contactCount; c++)
                    {
                        bool aligned = FerrofluidGrabPhysics.TryResolveCubeWallContactNormal(
                            _enclosure,
                            pair.GetPoint(c),
                            pair.GetNormal(c) * normalSign,
                            out Vector3 expectedNormal);
                        float separation = pair.GetSeparation(c);
                        if (!aligned && (separation > 0f || anyAligned))
                        {
                            pair.IgnoreContact(c);
                            MarkContactIgnored(ref ignoredMask, ignoredContacts, c);
                            continue;
                        }

                        Vector3 contactPointVelocity = ownLinearVelocity
                            + Vector3.Cross(ownAngularVelocity, pair.GetPoint(c) - ownPosition);
                        float closingPoint = Mathf.Max(0f, -Vector3.Dot(contactPointVelocity, expectedNormal));
                        float tangentialSpeed = FerrofluidGrabPhysics.EvaluateHorizontalTangentialSpeed(ownLinearVelocity, expectedNormal);
                        float contactRestitution = FerrofluidGrabPhysics.EvaluateWallBounceRestitution(
                            closingPoint,
                            tangentialSpeed,
                            _contactWallRestitution,
                            _contactWallLockAngleDegrees);
                        float reachableSeparation = closingPoint * wallDeltaTime;
#if !PRE_V1_40_8
                        reachableSeparation += _speculativeContactOffset;
#endif
                        if (separation > 0f && (closingPoint <= 0f || separation > reachableSeparation))
                        {
                            pair.IgnoreContact(c);
                            MarkContactIgnored(ref ignoredMask, ignoredContacts, c);
                            continue;
                        }

                        pair.SetNormal(c, expectedNormal * normalSign);
                        pair.SetBounciness(c, contactRestitution);
                        pair.SetStaticFriction(c, _contactWallFriction);
                        pair.SetDynamicFriction(c, _contactWallFriction);
                        if (separation <= 0f)
                        {
                            anyPenetrating = true;
                        }
                        else if (contactRestitution > 0f
                            && separation <= closingPoint * wallDeltaTime
                            && separation < minimumPositiveSeparation)
                        {
                            minimumPositiveSeparation = separation;
                        }
                    }

                    if (!anyPenetrating && minimumPositiveSeparation < float.MaxValue)
                    {
                        for (int c = 0; c < contactCount; c++)
                        {
                            if (IsContactIgnored(ignoredMask, ignoredContacts, c))
                                continue;

                            pair.SetSeparation(c, Mathf.Max(0f, pair.GetSeparation(c) - minimumPositiveSeparation));
                        }
                    }
                }
                else if (TryFindRibbonCollider(otherColliderInstanceId, out RibbonColliderInfo ribbon))
                {
                    for (int c = 0; c < contactCount; c++)
                    {
                        Vector3 inwardNormal = pair.GetNormal(c) * normalSign;
                        if (!FerrofluidGrabPhysics.TryCleanRibbonContactNormal(
                            ribbon.Position,
                            ribbon.Rotation,
                            ribbon.InverseRotation,
                            ribbon.CurveCoefficient,
                            ribbon.LeftExtent,
                            ribbon.RightExtent,
                            pair.GetPoint(c),
                            inwardNormal,
                            pair.GetSeparation(c),
                            out Vector3 cleanedNormal))
                        {
                            pair.IgnoreContact(c);
                            MarkContactIgnored(ref ignoredMask, ignoredContacts, c);
                            continue;
                        }

                        if (cleanedNormal != inwardNormal)
                            pair.SetNormal(c, cleanedNormal * normalSign);
                    }
                }

                if (!wall)
                {
                    for (int c = 0; c < contactCount; c++)
                    {
                        if (IsContactIgnored(ignoredMask, ignoredContacts, c))
                            continue;

                        Vector3 inwardNormal = pair.GetNormal(c) * normalSign;
                        if (IsBelowNativeBounceThreshold(pair, c, first, inwardNormal))
                            pair.SetBounciness(c, 0f);
                    }
                }

#if !PRE_V1_40_8
                int acceptedCount = 0;
                Vector3 relativeBodyVelocity = first
                    ? pair.bodyVelocity - pair.otherBodyVelocity
                    : pair.otherBodyVelocity - pair.bodyVelocity;
                for (int c = 0; c < contactCount; c++)
                {
                    if (IsContactIgnored(ignoredMask, ignoredContacts, c))
                        continue;

                    Vector3 normal = pair.GetNormal(c) * normalSign;
                    float closing = Mathf.Max(0f, -Vector3.Dot(relativeBodyVelocity, normal));
                    if (!FerrofluidGrabPhysics.ShouldIgnoreCubeSpeculativeContact(pair.GetSeparation(c), closing, deltaTime, _speculativeContactOffset))
                        acceptedCount++;
                }

                for (int c = 0; c < contactCount; c++)
                {
                    if (IsContactIgnored(ignoredMask, ignoredContacts, c))
                        continue;

                    Vector3 normal = pair.GetNormal(c) * normalSign;
                    float closing = Mathf.Max(0f, -Vector3.Dot(relativeBodyVelocity, normal));
                    if (FerrofluidGrabPhysics.ShouldIgnoreCubeSpeculativeContact(pair.GetSeparation(c), closing, deltaTime, _speculativeContactOffset))
                    {
                        pair.IgnoreContact(c);
                        continue;
                    }

                    if (spinActive)
                    {
                        float cap = FerrofluidGrabPhysics.EvaluateConfiguredCubeImpactMaxImpulse(_ownMass, closing, pair.GetBounciness(c), acceptedCount, maximumKick);
                        pair.SetMaxImpulse(c, Mathf.Min(pair.GetMaxImpulse(c), cap));
                    }
                }

                if (acceptedCount == 0)
                    continue;
#endif

                // Native walls use the body's real inertia; scaling their persistent
                // contacts can add kinetic energy during rapid corner strikes.
                if (!wall && scale < 1f)
                {
                    ModifiableMassProperties mass = pair.massProperties;
                    if (first)
                        mass.inverseInertiaScale *= scale;
                    else
                        mass.otherInverseInertiaScale *= scale;
                    pair.massProperties = mass;
                }
            }
        }

        // Static supports may combine above the sphere's own material. Scale only its
        // pair in the solver; shared support materials and cube contacts stay unchanged.
        private void OnSphereContactModify(NativeArray<ModifiableContactPair> contacts, bool isCcd)
        {
            for (int i = 0; i < contacts.Length; i++)
            {
                ModifiableContactPair pair = contacts[i];
                bool first = pair.colliderInstanceID == _ownColliderInstanceId;
                if (!first && pair.otherColliderInstanceID != _ownColliderInstanceId)
                    continue;
                float normalSign = (first ? 1f : -1f) * (isCcd ? -1f : 1f);
                if ((first ? pair.otherBodyInstanceID : pair.bodyInstanceID) != 0)
                {
                    GateNativeBounceThreshold(pair, first, normalSign);
                    continue;
                }

                bool floor = pair.colliderInstanceID == _floorColliderInstanceId
                    || pair.otherColliderInstanceID == _floorColliderInstanceId;
                if (_skipSphereFloorContacts && floor)
                {
                    for (int c = 0; c < pair.contactCount; c++)
                        pair.IgnoreContact(c);
                    continue;
                }

                bool wall = pair.colliderInstanceID == _wallColliderInstanceId
                    || pair.otherColliderInstanceID == _wallColliderInstanceId;
                if (wall)
                {
                    Vector3 sphereCenter = first ? pair.position : pair.otherPosition;
                    FerrofluidGrabPhysics.EvaluateSphereEnclosureWallContact(
                        _enclosure,
                        sphereCenter,
                        _grabShape.Radius,
                        out Vector3 exactPoint,
                        out Vector3 exactInward,
                        out float exactSeparation);
                    if (pair.contactCount > 0)
                    {
                        Vector3 bodyVelocity = ReadOwnLinearVelocity(pair, first);
                        float incomingNormalSpeed = Mathf.Max(0f, -Vector3.Dot(bodyVelocity, exactInward));
                        float wallDeltaTime = _contactDeltaTime;
                        if (exactSeparation > 0f
                            && (incomingNormalSpeed <= 0f || exactSeparation > incomingNormalSpeed * wallDeltaTime))
                        {
                            for (int c = 0; c < pair.contactCount; c++)
                                pair.IgnoreContact(c);
                            continue;
                        }

                        float tangentialSpeed = FerrofluidGrabPhysics.EvaluateHorizontalTangentialSpeed(bodyVelocity, exactInward);
                        float restitution = FerrofluidGrabPhysics.EvaluateWallBounceRestitution(
                            incomingNormalSpeed,
                            tangentialSpeed,
                            _contactWallRestitution,
                            _contactWallLockAngleDegrees);
                        float resolvedSeparation = restitution > 0f && exactSeparation > 0f
                            ? 0f
                            : exactSeparation;
                        pair.SetPoint(0, exactPoint);
                        pair.SetNormal(0, exactInward * normalSign);
                        pair.SetSeparation(0, resolvedSeparation);
                        pair.SetBounciness(0, restitution);
                        pair.SetStaticFriction(0, _contactWallFriction);
                        pair.SetDynamicFriction(0, _contactWallFriction);
                        for (int c = 1; c < pair.contactCount; c++)
                            pair.IgnoreContact(c);
                    }

                    continue;
                }

                if (floor)
                {
                    for (int c = 0; c < pair.contactCount; c++)
                    {
                        Vector3 inwardNormal = pair.GetNormal(c) * normalSign;
                        float contactRestitution = IsBelowNativeBounceThreshold(pair, c, first, inwardNormal)
                            ? 0f
                            : FerrofluidGrabPhysics.EvaluateSphereContactRestitution(pair.GetBounciness(c), _contactSphereRestitution);
                        pair.SetBounciness(c, contactRestitution);
                    }

                    continue;
                }

                float minimumSeparation = float.MaxValue;
                for (int c = 0; c < pair.contactCount; c++)
                    minimumSeparation = Mathf.Min(minimumSeparation, pair.GetSeparation(c));

                int otherColliderInstanceId = first ? pair.otherColliderInstanceID : pair.colliderInstanceID;
                bool ribbonFound = TryFindRibbonCollider(otherColliderInstanceId, out RibbonColliderInfo ribbon);
#if !PRE_V1_40_8
                Vector3 relativeBodyVelocity = first
                    ? pair.bodyVelocity - pair.otherBodyVelocity
                    : pair.otherBodyVelocity - pair.bodyVelocity;
                float deltaTime = _contactDeltaTime;
#endif
                for (int c = 0; c < pair.contactCount; c++)
                {
                    float separation = pair.GetSeparation(c);
                    Vector3 inwardNormal = pair.GetNormal(c) * normalSign;
                    if (ribbonFound)
                    {
                        if (!FerrofluidGrabPhysics.TryCleanRibbonContactNormal(
                            ribbon.Position,
                            ribbon.Rotation,
                            ribbon.InverseRotation,
                            ribbon.CurveCoefficient,
                            ribbon.LeftExtent,
                            ribbon.RightExtent,
                            pair.GetPoint(c),
                            inwardNormal,
                            separation,
                            out Vector3 cleanedNormal))
                        {
                            pair.IgnoreContact(c);
                            continue;
                        }

                        if (cleanedNormal != inwardNormal)
                        {
                            inwardNormal = cleanedNormal;
                            pair.SetNormal(c, cleanedNormal * normalSign);
                        }
                    }

#if !PRE_V1_40_8
                    float closing = Mathf.Max(0f, -Vector3.Dot(relativeBodyVelocity, inwardNormal));
                    if (FerrofluidGrabPhysics.ShouldIgnoreSphereSpeculativeContact(
                        separation,
                        minimumSeparation,
                        closing,
                        deltaTime,
                        _sphereSpeculativeContactOffset))
                    {
                        pair.IgnoreContact(c);
                        continue;
                    }
#else
                    if (separation > minimumSeparation + FerrofluidGrabPhysics.SphereMeshContactSeparationWindow)
                    {
                        pair.IgnoreContact(c);
                        continue;
                    }
#endif
                    float contactRestitution = IsBelowNativeBounceThreshold(pair, c, first, inwardNormal)
                        ? 0f
                        : FerrofluidGrabPhysics.EvaluateSphereContactRestitution(pair.GetBounciness(c), _contactSphereRestitution);
                    pair.SetBounciness(c, contactRestitution);
                }
            }
        }
    }
}
#endif
