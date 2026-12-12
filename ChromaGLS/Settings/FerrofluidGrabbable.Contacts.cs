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
#if !PRE_V1_40_8
        private volatile float _contactDeltaTime;
        private volatile bool _spinImpactActive;
        private volatile float _contactMaximumKickSpeed;
        private float _cubeImpactMaximumKickSpeed = FerrofluidGrabPhysics.DefaultCubeImpactMaximumKickSpeed;
        private float _ownMass;
        private float _speculativeContactOffset;
#endif

        private void InitializeContactModification()
        {
            _wallColliderInstanceId = _world != null ? _world.ConfigureEnclosure(_enclosure) : 0;
            if (_grabShape.IsSphere)
            {
                SphereCollider collider = _colliderObject!.GetComponent<SphereCollider>();
                collider.hasModifiableContacts = true;
                _ownColliderInstanceId = collider.GetInstanceID();
                _sphereContactBody = true;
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
            _contactDeltaTime = deltaTime;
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
            Physics.ContactModifyEventCCD += OnContactModify;
            _contactModifySubscribed = true;
        }

        private void UnsubscribeContactModification()
        {
            if (!_contactModifySubscribed)
                return;
            Physics.ContactModifyEvent -= OnContactModify;
            Physics.ContactModifyEventCCD -= OnContactModify;
            _contactModifySubscribed = false;
        }

        // Physics-thread callback: only cached IDs, mass, offset, and the volatile spin state may be read here.
        private void OnContactModify(PhysicsScene scene, NativeArray<ModifiableContactPair> contacts)
        {
#if FERROFLUID_TWEAKS
            FerrofluidStutterCounters.IncrementContactModify(contacts.Length);
#endif
            if (_sphereContactBody)
            {
                OnSphereContactModify(contacts);
                return;
            }

            float scale = _inverseInertiaScale;
#if PRE_V1_40_8
            if (scale >= 1f && _wallColliderInstanceId == 0)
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
                if (pair.colliderInstanceID == _floorColliderInstanceId
                    || pair.otherColliderInstanceID == _floorColliderInstanceId)
                    continue;

                bool first = pair.colliderInstanceID == _ownColliderInstanceId;
                if (!first && pair.otherColliderInstanceID != _ownColliderInstanceId)
                    continue;

                bool wall = pair.colliderInstanceID == _wallColliderInstanceId
                    || pair.otherColliderInstanceID == _wallColliderInstanceId;
                if (wall)
                {
                    for (int c = 0; c < pair.contactCount; c++)
                    {
                        pair.SetBounciness(c, FerrofluidGrabPhysics.EvaluateWallRestitution(false));
                        pair.SetStaticFriction(c, FerrofluidGrabPhysics.WallFriction);
                        pair.SetDynamicFriction(c, FerrofluidGrabPhysics.WallFriction);
                    }
                }

#if !PRE_V1_40_8
                int acceptedCount = 0;
                Vector3 relativeVelocity = pair.bodyVelocity - pair.otherBodyVelocity;
                int contactCount = pair.contactCount;
                for (int c = 0; c < contactCount; c++)
                {
                    Vector3 normal = pair.GetNormal(c);
                    float closing = Mathf.Max(0f, -Vector3.Dot(relativeVelocity, normal));
                    if (!FerrofluidGrabPhysics.ShouldIgnoreCubeSpeculativeContact(pair.GetSeparation(c), closing, deltaTime, _speculativeContactOffset))
                        acceptedCount++;
                }

                for (int c = 0; c < contactCount; c++)
                {
                    Vector3 normal = pair.GetNormal(c);
                    float closing = Mathf.Max(0f, -Vector3.Dot(relativeVelocity, normal));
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
        private void OnSphereContactModify(NativeArray<ModifiableContactPair> contacts)
        {
            for (int i = 0; i < contacts.Length; i++)
            {
                ModifiableContactPair pair = contacts[i];
                bool first = pair.colliderInstanceID == _ownColliderInstanceId;
                if (!first && pair.otherColliderInstanceID != _ownColliderInstanceId)
                    continue;
                if ((first ? pair.otherBodyInstanceID : pair.bodyInstanceID) != 0)
                    continue;

                if (_skipSphereFloorContacts
                    && (pair.colliderInstanceID == _floorColliderInstanceId || pair.otherColliderInstanceID == _floorColliderInstanceId))
                {
                    for (int c = 0; c < pair.contactCount; c++)
                        pair.IgnoreContact(c);
                    continue;
                }

                bool wall = pair.colliderInstanceID == _wallColliderInstanceId
                    || pair.otherColliderInstanceID == _wallColliderInstanceId;
                for (int c = 0; c < pair.contactCount; c++)
                {
                    float restitution = wall
                        ? FerrofluidGrabPhysics.EvaluateWallRestitution(true)
                        : FerrofluidGrabPhysics.EvaluateSphereContactRestitution(pair.GetBounciness(c));
                    pair.SetBounciness(c, restitution);
                    if (wall)
                    {
                        pair.SetStaticFriction(c, FerrofluidGrabPhysics.WallFriction);
                        pair.SetDynamicFriction(c, FerrofluidGrabPhysics.WallFriction);
                    }
                }
            }
        }
    }
}
#endif
