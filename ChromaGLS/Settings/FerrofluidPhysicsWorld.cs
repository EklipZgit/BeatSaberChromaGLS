using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRUIControls;

namespace ChromaGLS.Settings
{
    // Owns the isolated local physics scene that simulates the ferrofluid bodies so fast-spinning
    // cubes can be integrated at substep rates without changing the shared fixed timestep.
    internal sealed class FerrofluidPhysicsWorld : System.IDisposable
    {
        private const int MaximumBodyCount = 4;

        private readonly Scene _scene;
        private readonly PhysicsScene _physicsScene;
        private readonly FerrofluidGrabbable?[] _bodies = new FerrofluidGrabbable?[MaximumBodyCount];
        private readonly RaycastHit[] _grabSweepHits = new RaycastHit[32];
        private readonly List<PhysicsRaycasterWithCache> _trackedRaycasters = new(4);
        private int _bodyCount;
        private bool _disposed;
#if !V1_29_1
        private float _wallFriction = FerrofluidGrabPhysics.WallFriction;
#endif
        private FerrofluidCameraCollision? _cameraCollision;
        private bool _cameraCollisionConfigured;
        private FerrofluidMenuNoteContacts? _noteContacts;
        private readonly FerrofluidMenuLightContacts _menuLightContacts;
#if !V1_29_1
        private FerrofluidEnclosureContacts? _enclosureContacts;
#endif

        internal FerrofluidPhysicsWorld()
        {
            _scene = SceneManager.CreateScene(
                "ChromaGLS Ferrofluid Physics",
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            _physicsScene = _scene.GetPhysicsScene();
            _menuLightContacts = new FerrofluidMenuLightContacts(this);
        }

        // Null whenever no ferrofluid bodies are simulated so the UI raycast patch stays inert.
        internal static FerrofluidPhysicsWorld? Active { get; private set; }

        internal Scene Scene => _scene;

        internal FerrofluidMenuLightContacts MenuLightContacts => _menuLightContacts;

        // Only roots created for this world may move; visual and raycast roots never do.
        internal void MoveRootToScene(GameObject root)
            => SceneManager.MoveGameObjectToScene(root, _scene);

#if !V1_29_1
        internal int ConfigureEnclosure(FerrofluidGrabEnclosure enclosure)
        {
            _enclosureContacts ??= new FerrofluidEnclosureContacts(this, enclosure);
            _enclosureContacts.SetFriction(_wallFriction);
            return _enclosureContacts.ColliderInstanceId;
        }

#endif

        internal void ConfigureWallFriction(float friction)
        {
#if !V1_29_1
            _wallFriction = Mathf.Clamp01(friction);
            _enclosureContacts?.SetFriction(_wallFriction);
#endif
        }

        internal void Register(FerrofluidGrabbable body)
        {
            if (_bodyCount >= MaximumBodyCount)
                return;

            _bodies[_bodyCount++] = body;
            Active = this;
            ClearTrackedRaycasterCaches();
        }

        internal void Unregister(FerrofluidGrabbable body)
        {
            for (int i = 0; i < _bodyCount; i++)
            {
                if (!ReferenceEquals(_bodies[i], body))
                    continue;

                for (int j = i; j + 1 < _bodyCount; j++)
                    _bodies[j] = _bodies[j + 1];
                _bodyCount--;
                _bodies[_bodyCount] = null;
                if (_bodyCount == 0 && ReferenceEquals(Active, this))
                    Active = null;

                ClearTrackedRaycasterCaches();
                return;
            }
        }

        internal void SetCameraCollision(FerrofluidCameraCollision camera)
        {
            camera.ConfigurePhysicsWorld(this);
            _cameraCollision = camera;
            _cameraCollisionConfigured = true;
        }

        internal void SetNoteContacts(FerrofluidMenuNoteContacts contacts)
        {
            contacts.CreateProxies(this);
            _noteContacts = contacts;
        }

        internal void TransferGrabSweep(
            FerrofluidGrabbable source,
            Vector3 start,
            Vector3 displacement,
            Vector3 velocity,
            float frameSeconds)
        {
            if (_bodyCount < 2)
                return;

            float distance = displacement.magnitude;
            Vector3 direction = displacement / distance;
            FerrofluidGrabShape shape = source.GrabShape;
            const int mask = 1 << FerrofluidGrabPhysics.EnclosureLayer;
            int hits = shape.IsSphere
                ? _physicsScene.SphereCast(start, shape.Radius, direction, _grabSweepHits, distance, mask, QueryTriggerInteraction.Ignore)
                : _physicsScene.BoxCast(start, shape.HalfExtents, direction, _grabSweepHits, source.PhysicsBody.rotation, distance, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                RaycastHit hit = _grabSweepHits[i];
                Collider collider = hit.collider;
                if (hit.distance <= 0f || collider.attachedRigidbody == null || collider == source.BodyCollider)
                    continue;

                for (int b = 0; b < _bodyCount; b++)
                {
                    FerrofluidGrabbable target = _bodies[b]!;
                    if (target.BodyCollider != collider)
                        continue;

                    float remainingSeconds = frameSeconds * (1f - (hit.distance / distance));
                    target.ApplyGrabSweepContact(hit.point, -hit.normal, velocity, remainingSeconds);
                    break;
                }
            }
        }

        internal void Step(float deltaTime, float unscaledDeltaTime, float sampleTime)
        {
            if (_bodyCount == 0)
                return;

#if FERROFLUID_TWEAKS
            long stepStartTicks = FerrofluidStutterCounters.BeginTimer();
#endif
            for (int i = 0; i < _bodyCount; i++)
                _bodies[i]!.CapturePreviousPhysicsPose();

            _noteContacts?.SyncProxies();
            if (_cameraCollisionConfigured)
                _cameraCollision!.SampleMotionEndpoints();

            int stepCount = 1;
            for (int i = 0; i < _bodyCount; i++)
                stepCount = Mathf.Max(stepCount, _bodies[i]!.EvaluatePhysicsSubsteps(deltaTime));

            float subDt = deltaTime / stepCount;
            float subUnscaledDt = unscaledDeltaTime / stepCount;
            float stepStart = sampleTime - unscaledDeltaTime;
#if !V1_29_1
            float previousBounceThreshold = Physics.bounceThreshold;
            for (int i = 0; i < _bodyCount; i++)
                _bodies[i]!.SetNativeBounceThreshold(previousBounceThreshold);
#endif
#if !PRE_V1_40_8
            // Beat Saber disables collision callbacks globally. Enable them for our local scene,
            // then restore the game's setting before any other scene can simulate.
            bool invokeCollisionCallbacks = Physics.invokeCollisionCallbacks;
            if (!invokeCollisionCallbacks)
                Physics.invokeCollisionCallbacks = true;
            try
            {
#endif
#if !V1_29_1
            try
            {
                Physics.bounceThreshold = Mathf.Min(previousBounceThreshold, FerrofluidGrabPhysics.MinimumWallBounceThreshold);
#endif
#pragma warning disable SA1137 // Elements should have the same indentation
                for (int i = 0; i < stepCount; i++)
                {
                    if (_cameraCollisionConfigured)
                        _cameraCollision!.AdvanceSubstepPosition((i + 1f) / stepCount);
                    float subSampleTime = stepStart + (subUnscaledDt * (i + 1));
                    for (int b = 0; b < _bodyCount; b++)
                    {
#if FERROFLUID_CUBE_REPLAY && FERROFLUID_TWEAKS && V1_44_1
                        _bodies[b]!.BeginCubeReplayStep(subSampleTime, subDt);
#endif
                        _bodies[b]!.AdvancePhysics(subDt, subSampleTime);
#if FERROFLUID_CUBE_REPLAY && FERROFLUID_TWEAKS && V1_44_1
                        _bodies[b]!.CaptureCubeReplayBeforeSolve();
#endif
                    }
#if FERROFLUID_TWEAKS
                    long simStartTicks = FerrofluidStutterCounters.BeginTimer();
#endif
                    _physicsScene.Simulate(subDt);
#if FERROFLUID_TWEAKS
                    FerrofluidStutterCounters.AddPhysXSimulate(simStartTicks);
#endif
                    for (int b = 0; b < _bodyCount; b++)
                    {
#if FERROFLUID_CUBE_REPLAY && FERROFLUID_TWEAKS && V1_44_1
                        _bodies[b]!.CaptureCubeReplayAfterSolve();
#endif
                        _bodies[b]!.CompletePhysicsContacts();
#if FERROFLUID_CUBE_REPLAY && FERROFLUID_TWEAKS && V1_44_1
                        _bodies[b]!.WriteCubeReplayStep();
#endif
                        _bodies[b]!.CaptureCurrentPhysicsPose(subDt);
                    }
                }
#pragma warning restore SA1137
#if !V1_29_1
            }
            finally
            {
                Physics.bounceThreshold = previousBounceThreshold;
            }
#endif
#if !PRE_V1_40_8
            }
            finally
            {
                if (!invokeCollisionCallbacks)
                    Physics.invokeCollisionCallbacks = false;
            }
#endif

            for (int b = 0; b < _bodyCount; b++)
                _bodies[b]!.CompleteSurfaceMotion(deltaTime);
#if FERROFLUID_TWEAKS
            FerrofluidStutterCounters.AddPhysicsStep(stepStartTicks, stepCount);
#endif
        }

        internal void Render(float alpha)
        {
            for (int i = 0; i < _bodyCount; i++)
                _bodies[i]!.RenderPhysicsPose(alpha);
        }

        // Probe only registered grabbable toy colliders; static enclosure walls, floor, camera,
        // menu-light, and note-contact proxies in this isolated scene must never block menu UI.
        internal bool Raycast(Ray ray, out RaycastHit hit, float distance, int mask)
        {
            hit = default;
            if (distance <= 0f || _bodyCount == 0)
                return false;

            bool found = false;
            float bestDistance = distance;
            for (int i = 0; i < _bodyCount; i++)
            {
                Collider? collider = _bodies[i]!.BodyCollider;
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
                    continue;
                if ((mask & (1 << collider.gameObject.layer)) == 0)
                    continue;
                if (!collider.Raycast(ray, out RaycastHit candidate, bestDistance))
                    continue;
                if (found && candidate.distance >= bestDistance)
                    continue;

                hit = candidate;
                bestDistance = candidate.distance;
                found = true;
            }

            return found;
        }

        internal void TrackRaycaster(PhysicsRaycasterWithCache instance)
        {
            foreach (PhysicsRaycasterWithCache tracked in _trackedRaycasters)
            {
                if (ReferenceEquals(tracked, instance))
                    return;
            }

            _trackedRaycasters.Add(instance);
        }

        // Cached UI hits keep pointing at colliders that have moved scenes or ceased to exist.
        internal void ClearTrackedRaycasterCaches()
        {
            foreach (PhysicsRaycasterWithCache instance in _trackedRaycasters)
            {
                instance._cachedRaycasts.Clear();
                instance._lastFrameCount = -1;
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            if (ReferenceEquals(Active, this))
                Active = null;

            ClearTrackedRaycasterCaches();
            _trackedRaycasters.Clear();
            for (int i = 0; i < _bodyCount; i++)
                _bodies[i] = null;
            _bodyCount = 0;
            _cameraCollision = null;
            _cameraCollisionConfigured = false;
            _noteContacts = null;
#if !V1_29_1
            _enclosureContacts?.Dispose();
            _enclosureContacts = null;
#endif
            _menuLightContacts.Dispose();
            if (_scene.IsValid() && _scene.isLoaded)
            {
                foreach (GameObject root in _scene.GetRootGameObjects())
                    root.SetActive(false);
                SceneManager.UnloadSceneAsync(_scene);
            }
        }
    }

    // Publishes interpolated visual poses between parent physics steps; must run before
    // EventSystem so hovered poses and the rendered pose come from the same interpolation.
    // Disabled whenever unbound, so a missing world can never be rendered.
    [DefaultExecutionOrder(-1000)]
    internal sealed class FerrofluidPhysicsRenderDriver : MonoBehaviour
    {
        private FerrofluidPhysicsWorld _world = null!;

        internal void Bind(FerrofluidPhysicsWorld world)
            => _world = world;

        internal void Unbind()
            => _world = null!;

        private void Update()
            => _world.Render(Mathf.Clamp01(
                (Time.time - Time.fixedTime) / Time.fixedDeltaTime));
    }
}
