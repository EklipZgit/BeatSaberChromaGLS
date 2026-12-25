#if FERROFLUID_CUBE_REPLAY && FERROFLUID_TWEAKS && V1_44_1
using System.Text;
using UnityEngine;

namespace ChromaGLS.Settings
{
    internal sealed partial class FerrofluidGrabbable
    {
        private StringBuilder? _cubeReplayContacts;
        private int _cubeReplayStep;
        private float _cubeReplayTime;
        private float _cubeReplayDelta;
        private CubeReplayMotion _cubeReplayStart;
        private CubeReplayMotion _cubeReplayBeforeSolve;
        private CubeReplayMotion _cubeReplayAfterSolve;
        private bool _cubeReplayHeld;
        private bool _cubeReplayWasMoving;

        internal void BeginCubeReplayStep(float time, float delta)
        {
            if (_grabShape.IsSphere)
                return;

            if (_cubeReplayContacts == null)
            {
                _cubeReplayContacts = new StringBuilder(1024);
                Plugin.Log?.Info(
                    $"[ChromaGLS Cube Replay] enabled body={name} id={_body.GetInstanceID()} developmentPlayer={Debug.isDebugBuild}");
            }

            _cubeReplayStep++;
            _cubeReplayTime = time;
            _cubeReplayDelta = delta;
            _cubeReplayHeld = IsHeld;
            _cubeReplayStart = new CubeReplayMotion(_body);
        }

        internal void CaptureCubeReplayBeforeSolve()
        {
            if (_cubeReplayContacts != null)
                _cubeReplayBeforeSolve = new CubeReplayMotion(_body);
        }

        internal void CaptureCubeReplayAfterSolve()
        {
            if (_cubeReplayContacts != null)
                _cubeReplayAfterSolve = new CubeReplayMotion(_body);
        }

        private void CaptureCubeReplayContact(Collision collision, bool isStay)
        {
            if (_cubeReplayContacts == null
                || (isStay && !_cubeReplayStart.IsMoving && _body.linearVelocity.sqrMagnitude < 0.000001f))
            {
                return;
            }

            Collider other = collision.collider;
            _cubeReplayContacts.AppendLine(
                $"  contact stay={isStay} other={other.name}#{other.GetInstanceID()} floor={other == _floorCollider} relativeV={collision.relativeVelocity:F6} impulse={collision.impulse:F6}");
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint point = collision.GetContact(i);
                _cubeReplayContacts.AppendLine(
                    $"    point={point.point:F6} normal={point.normal:F6} separation={point.separation:F6} impulse={point.impulse:F6}");
            }
        }

        internal void WriteCubeReplayStep()
        {
            if (_cubeReplayContacts == null)
                return;

            CubeReplayMotion end = new(_body);
            bool moving = _cubeReplayHeld || _cubeReplayStart.IsMoving || end.IsMoving;
            bool report = moving || _cubeReplayWasMoving || _cubeReplayContacts.Length != 0;
            _cubeReplayWasMoving = moving;
            if (!report)
                return;

            PhysicsMaterial material = _cubeCollider.sharedMaterial;
            string grip = _cubeReplayHeld
                ? $"  grip localAnchor={_bodyAnchor:F6} target={_previousPivotTarget:F6} targetV={_previousPivotTargetVelocity:F6} " +
                    $"secondaryLocalAnchor={_secondaryBodyAnchor:F6} secondaryTarget={_secondaryPreviousPivotTarget:F6}\n"
                : string.Empty;
            Plugin.Log?.Info(
                $"[ChromaGLS Cube Replay] body={name} id={_body.GetInstanceID()} step={_cubeReplayStep} frame={Time.frameCount} " +
                $"t={_cubeReplayTime:F6} dt={_cubeReplayDelta:F6} held={_cubeReplayHeld} secondGrip={HasSecondaryGrip} " +
                $"floorY={_enclosure.FloorY:F6} size={transform.lossyScale:F6} roundness={_configuredRoundness:F6} " +
                $"mass={_body.mass:F6} restitution={_cubeRestitution:F6} material={material.name} " +
                $"staticFriction={material.staticFriction:F6} dynamicFriction={material.dynamicFriction:F6} " +
                $"forceStick={_forceStick:F6} spinStick={_spinStick:F6}\n{grip}" +
                $"  start {_cubeReplayStart}\n  preSolve {_cubeReplayBeforeSolve}\n  postSolve {_cubeReplayAfterSolve}\n" +
                $"  end {end}\n{_cubeReplayContacts}");
            _cubeReplayContacts.Clear();
        }

        private readonly struct CubeReplayMotion
        {
            private readonly Vector3 _position;
            private readonly Quaternion _rotation;
            private readonly Vector3 _velocity;
            private readonly Vector3 _angularVelocity;

            internal CubeReplayMotion(Rigidbody body)
            {
                _position = body.position;
                _rotation = body.rotation;
                _velocity = body.linearVelocity;
                _angularVelocity = body.angularVelocity;
            }

            internal bool IsMoving => _velocity.sqrMagnitude > 0.000001f || _angularVelocity.sqrMagnitude > 0.000025f;

            public override string ToString()
                => $"pos={_position:F6} rot={_rotation:F6} v={_velocity:F6} w={_angularVelocity:F6}";
        }
    }
}
#endif
