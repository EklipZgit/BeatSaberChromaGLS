#if !V1_29_1
using Unity.Collections;
using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGrabbable
    {
        private int _ownColliderInstanceId;
        private int _floorColliderInstanceId;
        private volatile float _inverseInertiaScale = 1f;
        private float _cubeImpactRotationalResistance = FerrofluidGrabPhysics.DefaultCubeImpactRotationalResistance;
        private bool _contactModifySubscribed;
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
                && FerrofluidGrabPhysics.EvaluateCubeImpactInverseInertiaScale(localAngularVelocity) < 1f;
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
            float scale = _inverseInertiaScale;
#if PRE_V1_40_8
            if (scale >= 1f)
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

                if (scale < 1f)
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
    }
}
#endif
