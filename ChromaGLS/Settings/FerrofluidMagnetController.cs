using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR;
using VRUIControls;

namespace ChromaGLS.Settings
{
    // The active UI pointer aims one magnet. The other controller supplies a magnet at its hand position.
    internal sealed partial class FerrofluidMagnetController
    {
        internal const float SecondaryPointerFadeDistance = 0.5f;
        private const float PointerTriggerThreshold = 0.1f;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int FadeStartId = Shader.PropertyToID("_FadeStartNormalizedDistance");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        private readonly Transform? _leftPointer;
        private readonly Transform? _rightPointer;
        private readonly List<RaycastResult>? _raycastScratch;
        private readonly PointerEventData? _hoverEventData;
        private readonly Transform? _playerAnchor;
        private readonly MenuPlayerController? _menuPlayerController;
        private readonly VRPointer? _vrPointer;
        private readonly EventSystem? _eventSystem;
        private readonly Component? _leftHand;
        private readonly Component? _rightHand;
        private readonly bool _hasControllers;
        private GameObject? _secondaryBeamRoot;
        private MeshRenderer? _secondaryBeamRenderer;
        private Material? _secondaryBeamMaterial;
        private MaterialPropertyBlock? _secondaryBeamBlock;
        private Transform? _secondaryBeamParent;
#if V1_29_1 && FERROFLUID_TWEAKS
        private readonly FirstPersonFlyingController? _fpfc;
#endif

        private FerrofluidMagnetController(
            Transform? leftPointer,
            Transform? rightPointer,
            Transform? playerAnchor,
            MenuPlayerController? menuPlayerController = null,
            VRPointer? vrPointer = null,
            Component? leftHand = null,
            Component? rightHand = null,
#if V1_29_1 && FERROFLUID_TWEAKS
            FirstPersonFlyingController? fpfc = null,
#endif
            bool enableHoverRaycast = false)
        {
            _leftPointer = leftPointer;
            _rightPointer = rightPointer;
            _playerAnchor = playerAnchor;
            _menuPlayerController = menuPlayerController;
            _vrPointer = vrPointer;
            _eventSystem = vrPointer != null ? vrPointer.GetComponent<EventSystem>() : null;
            _leftHand = leftHand;
            _rightHand = rightHand;
#if V1_29_1 && FERROFLUID_TWEAKS
            _fpfc = fpfc;
#endif
            _hasControllers = vrPointer != null && _eventSystem != null && leftHand != null && rightHand != null;
            if (enableHoverRaycast)
            {
                _raycastScratch = new List<RaycastResult>(8);
                _hoverEventData = new PointerEventData(_eventSystem);
            }
        }

        internal Transform? PlayerAnchor => _playerAnchor;

        // Which hand the pointer currently belongs to, so grab crossings match that hand's own samples.
        internal VRController? LeftController => (VRController?)_leftHand;

        internal VRController? RightController => (VRController?)_rightHand;

        internal bool TryGetHandTriggers(out float leftTrigger, out float rightTrigger)
        {
            if (!_hasControllers)
            {
                leftTrigger = 0f;
                rightTrigger = 0f;
                return false;
            }

            leftTrigger = ((VRController)_leftHand!).triggerValue;
            rightTrigger = ((VRController)_rightHand!).triggerValue;
            return true;
        }

        internal Vector2 SampleForceInput(VRController controller)
            => SampleStick(controller, spinKeys: false);

        internal Vector2 SampleSpinInput(VRController controller)
            => FerrofluidGrabPhysics.EvaluateHoverSpinInput(SampleStick(controller, spinKeys: true));

        internal Vector2 SampleHeldSpinInput(VRController controller)
            => FerrofluidGrabPhysics.EvaluateHeldSpinInput(SampleStick(controller, spinKeys: true), SampleSpinButtonInput(controller));

        internal float SampleGrabDepthInput(VRController holder)
            => FerrofluidGrabPhysics.EvaluateGrabDepthStickInput(SampleRawStick(holder, spinKeys: true).y);

        // The face buttons supply the held grip's vertical spin: A/X matches the old stick-down
        // direction, B/Y the old stick-up, and pressing both cancels.
        private int SampleSpinButtonInput(VRController holder)
        {
            if (!holder.active)
                return 0;

            bool closer;
            bool farther;
#if FERROFLUID_TWEAKS
            if (IsFpfc(holder))
            {
                closer = FerrofluidKeyboardInput.GetKey(KeyCode.Z);
                farther = FerrofluidKeyboardInput.GetKey(KeyCode.X);
            }
            else
#endif
            {
                InputDevice device = InputDevices.GetDeviceAtXRNode(holder.node);
                closer = device.TryGetFeatureValue(CommonUsages.primaryButton, out bool primary) && primary;
                farther = device.TryGetFeatureValue(CommonUsages.secondaryButton, out bool secondary) && secondary;
            }

            return closer == farther
                ? 0
                : closer ? -1 : 1;
        }

        internal Vector3 EvaluatePlayerRight()
        {
            Quaternion headRotation = _menuPlayerController != null ? _menuPlayerController.headRot : Quaternion.identity;
            return FerrofluidGrabPhysics.EvaluatePlayerRight(headRotation);
        }

        internal static FerrofluidMagnetController Create()
        {
            foreach (MenuPlayerController menuPlayerController in FindActiveMenuPlayerControllers())
            {
                VRController leftController = menuPlayerController.leftController;
                VRController rightController = menuPlayerController.rightController;

                // Use Beat Saber's UI ray anchors so the SongCore button and settings preview follow the same pointer.
                Transform? left = leftController != null ? ResolveVirtualPointerTransform(leftController) : null;
                Transform? right = rightController != null ? ResolveVirtualPointerTransform(rightController) : null;
                if (left == null && right == null)
                {
                    continue;
                }

                foreach (VRPointer pointer in Resources.FindObjectsOfTypeAll<VRPointer>())
                {
                    if (pointer.gameObject.activeInHierarchy
                        && (GetSelectedController(pointer) == leftController || GetSelectedController(pointer) == rightController))
                    {
                        Plugin.Log.Info("[ChromaGLS Ferrofluid] magnets use the selected UI pointer and the other controller's hand position, with 0.06s position smoothing.");
#if V1_29_1 && FERROFLUID_TWEAKS
                        return new FerrofluidMagnetController(left, right, menuPlayerController.transform, menuPlayerController, pointer, leftController, rightController, ResolveFpfc(leftController, rightController));
#else
                        return new FerrofluidMagnetController(left, right, menuPlayerController.transform, menuPlayerController, pointer, leftController, rightController);
#endif
                    }
                }
            }

            Plugin.Log.Error("[ChromaGLS Ferrofluid] no active menu controllers were available at effect initialization; virtual-saber magnet disabled for this effect.");
            return new FerrofluidMagnetController(null, null, null);
        }

        // Grab arbitration raycasts every frame; magnet-only controllers skip the hover scratch state.
        internal static FerrofluidMagnetController CreateForGrab()
        {
            FerrofluidMagnetController controller = Create();
            return new FerrofluidMagnetController(
                controller._leftPointer,
                controller._rightPointer,
                controller._playerAnchor,
                controller._menuPlayerController,
                controller._vrPointer,
                controller._leftHand,
                controller._rightHand,
#if V1_29_1 && FERROFLUID_TWEAKS
                controller._fpfc,
#endif
                enableHoverRaycast: true);
        }

        internal static Transform? ResolvePlayerAnchor()
        {
            return FindMenuPlayerController()?.transform;
        }

        // Let the game choose the active hand, including trigger-driven pointer switches.
        internal bool TryGetActiveControllerRay(
            out Vector3 rayOrigin,
            out Vector3 rayDirection)
        {
            if (!_hasControllers || !_vrPointer!.isActiveAndEnabled || !_eventSystem!.isActiveAndEnabled || !GetSelectedController(_vrPointer).active)
            {
                rayOrigin = default;
                rayDirection = default;
                return false;
            }

            Transform controller = GetSelectedController(_vrPointer) == _leftHand ? _leftPointer! : _rightPointer!;
            rayOrigin = controller.position;
            rayDirection = controller.forward.normalized;
            return true;
        }

        // The trigger value of whichever controller the pointer currently selects.
        internal float GetActiveTriggerValue()
        {
            if (!_hasControllers || !_vrPointer!.isActiveAndEnabled || !GetSelectedController(_vrPointer).active)
                return 0f;

            return GetSelectedController(_vrPointer).triggerValue;
        }

        internal bool TryGetInactiveHandPosition(out Vector3 position)
        {
            if (!_hasControllers || !_vrPointer!.isActiveAndEnabled)
            {
                position = default;
                return false;
            }

            VRController hand = (VRController)(GetSelectedController(_vrPointer) == _leftHand ? _rightHand! : _leftHand!);
            position = hand.transform.position;
            return hand.active;
        }

        // The event system's winning raycast is the only object the pointer is actually over,
        // so nearer UI or physics blockers already exclude the primitives.
        internal bool TryGetPointerState(
            out VRController controller,
            out float triggerValue,
            out RaycastResult hovering)
        {
            if (!_hasControllers || !_vrPointer!.isActiveAndEnabled || !_eventSystem!.isActiveAndEnabled || !GetSelectedController(_vrPointer).active)
            {
                controller = null!;
                triggerValue = 0f;
                hovering = default;
                return false;
            }

            controller = GetSelectedController(_vrPointer);
            return TryGetPointerState(controller, out triggerValue, out hovering);
        }

        // Same arbitration raycast as the selected hand, driven by an explicit controller so the
        // non-selected hand can acquire on its own trigger crossing.
        internal bool TryGetPointerState(
            VRController controller,
            out float triggerValue,
            out RaycastResult hovering)
        {
            if (!_hasControllers || !_vrPointer!.isActiveAndEnabled || !_eventSystem!.isActiveAndEnabled || !controller.active)
            {
                triggerValue = 0f;
                hovering = default;
                return false;
            }

            triggerValue = controller.triggerValue;

            // pointingOver can describe the previous EventSystem.Update ray from a different aim,
            // so grab arbitration raycasts itself at the passed controller's current pose.
            if (_hoverEventData == null || _raycastScratch == null)
            {
                hovering = default;
                return true;
            }

            Transform pointer = ResolveVirtualPointerTransform(controller);
            _hoverEventData.pointerCurrentRaycast = new RaycastResult
            {
                worldPosition = pointer.position,
                worldNormal = pointer.forward.normalized,
            };
            _raycastScratch.Clear();
            _eventSystem!.RaycastAll(_hoverEventData, _raycastScratch);
            hovering = default;
            foreach (RaycastResult hit in _raycastScratch)
            {
                if (hit.gameObject != null)
                {
                    hovering = FerrofluidPrimitiveRaycaster.ResolveSurfaceHit(hit, _raycastScratch);
                    break;
                }
            }

            return true;
        }

        internal void SuppressGrabCursor(bool overGrabbable)
        {
            // VRPointer refreshes the dot each input frame. Suppression must not take over its normal visibility.
            if (overGrabbable)
                _vrPointer!._cursorTransform.gameObject.SetActive(false);
        }

        // Pure proximity fade of the non-primary hand's virtual pointer towards the fidget toys:
        // fully faded in once the ray passes inside the outer sphere, smoothly fading out over
        // the next half meter outside it, with a smoothstep forward cone so sweeping sideways
        // past a toy never pops the beam in.
        internal static float EvaluateSecondaryPointerTargetFade(
            Vector3 rayOrigin,
            Vector3 rayDirection,
            Vector3 targetCenter,
            float outerRadius,
            float fadeDistance = SecondaryPointerFadeDistance)
        {
            if (rayDirection.sqrMagnitude < 1e-8f)
                return 0f;

            Vector3 dir = rayDirection.normalized;
            Vector3 toCenter = targetCenter - rayOrigin;
            float centerDistanceSqr = toCenter.sqrMagnitude;
            if (centerDistanceSqr < 1e-8f)
                return 0f;

            float projection = Vector3.Dot(toCenter, dir);
            if (projection <= 0f)
                return 0f;

            float centerDistance = Mathf.Sqrt(centerDistanceSqr);
            float forwardT = Mathf.Clamp01((projection / centerDistance) / 0.25f);
            float forwardWeight = forwardT * forwardT * (3f - (2f * forwardT));
            float perpendicularSqr = Mathf.Max(0f, centerDistanceSqr - (projection * projection));
            float outsideDistance = Mathf.Sqrt(perpendicularSqr) - Mathf.Max(outerRadius, 0f);
            float distanceWeight;
            if (outsideDistance <= 0f)
            {
                distanceWeight = 1f;
            }
            else if (fadeDistance <= 0f || outsideDistance >= fadeDistance)
            {
                distanceWeight = 0f;
            }
            else
            {
                float t = outsideDistance / fadeDistance;
                distanceWeight = 1f - (t * t * (3f - (2f * t)));
            }

            return distanceWeight * forwardWeight;
        }

        internal static float EvaluateSecondaryPointerFade(
            Vector3 rayOrigin,
            Vector3 rayDirection,
            Vector4[] targets,
            int targetCount,
            float fadeDistance = SecondaryPointerFadeDistance)
        {
            float strongest = 0f;
            for (int index = 0; index < targetCount && index < targets.Length; index++)
            {
                Vector4 target = targets[index];
                float fade = EvaluateSecondaryPointerTargetFade(
                    rayOrigin,
                    rayDirection,
                    new Vector3(target.x, target.y, target.z),
                    target.w,
                    fadeDistance);
                strongest = Mathf.Max(strongest, fade);
            }

            return strongest;
        }

        // One owned beam serves both dual-grab aiming and proximity fade, so the two never
        // double-draw and Beat Saber's own laser pointers stay untouched.
        internal RaycastResult UpdateSecondaryPointer(float leftTrigger, float rightTrigger, Vector4[] targets, int targetCount)
        {
            if (!_hasControllers || !_vrPointer!.isActiveAndEnabled || !_eventSystem!.isActiveAndEnabled)
            {
                HideSecondaryPointer();
                return default;
            }

            VRController selected = GetSelectedController(_vrPointer);
            VRController other = (VRController)(ReferenceEquals(selected, _leftHand) ? _rightHand! : _leftHand!);
            if (!other.active)
            {
                HideSecondaryPointer();
                return default;
            }

            Transform pointer = ResolveVirtualPointerTransform(other);
            bool dualGrab = selected.active && leftTrigger > PointerTriggerThreshold && rightTrigger > PointerTriggerThreshold;
            float opacity = dualGrab ? 1f : EvaluateSecondaryPointerFade(pointer.position, pointer.forward, targets, targetCount);
            if (opacity <= 0.0001f)
            {
                HideSecondaryPointer();
                return default;
            }

            bool hit = TryGetPointerState(other, out _, out RaycastResult hovering) && hovering.distance > 0f;
            if (!EnsureSecondaryBeam())
                return hovering;

            if (_secondaryBeamParent != pointer)
            {
                _secondaryBeamRoot!.transform.SetParent(pointer, worldPositionStays: false);
                _secondaryBeamRoot.transform.localRotation = Quaternion.identity;
                _secondaryBeamParent = pointer;
            }

            float length = hit ? hovering.distance : _vrPointer._defaultLaserPointerLength;

            _secondaryBeamRoot!.transform.localPosition = new Vector3(0f, 0f, length * 0.5f);
            _secondaryBeamRoot.transform.localScale = new Vector3(_vrPointer._laserPointerWidth, _vrPointer._laserPointerWidth, length);
            _secondaryBeamBlock!.SetFloat(FadeStartId, hit ? Mathf.Epsilon : 1f);
            _secondaryBeamBlock.SetFloat(OpacityId, opacity);
            _secondaryBeamRenderer!.SetPropertyBlock(_secondaryBeamBlock);
            if (!_secondaryBeamRoot.activeSelf)
                _secondaryBeamRoot.SetActive(true);

            return hovering;
        }

        internal void HideSecondaryPointer()
        {
            if (_secondaryBeamRoot != null && _secondaryBeamRoot.activeSelf)
                _secondaryBeamRoot.SetActive(false);
        }

        internal void DisposeSecondaryPointer()
        {
            if (_secondaryBeamRoot != null)
                Object.Destroy(_secondaryBeamRoot);

            if (_secondaryBeamMaterial != null)
                Object.Destroy(_secondaryBeamMaterial);

            _secondaryBeamRoot = null;
            _secondaryBeamRenderer = null;
            _secondaryBeamMaterial = null;
            _secondaryBeamBlock = null;
            _secondaryBeamParent = null;
        }

        // Lazily clones the laser mesh off the game's beam template onto a single owned object
        // with the fade-capable shader; returns false when the template or shader is missing.
        private bool EnsureSecondaryBeam()
        {
            if (_secondaryBeamRoot != null)
                return true;

            VRLaserPointer? template = _vrPointer!._laserPointer != null ? _vrPointer._laserPointer : _vrPointer._laserPointerPrefab;
            if (template == null)
                return false;

            if (!FerrofluidGpuResources.TryGet(out FerrofluidGpuResources? resources)
                || resources!.SecondaryPointerShader == null
                || !resources.SecondaryPointerShader.isSupported)
            {
                return false;
            }

            MeshFilter? templateFilter = template.GetComponent<MeshFilter>();
            if (templateFilter == null || templateFilter.sharedMesh == null || template._renderer == null)
                return false;

            _secondaryBeamMaterial = new Material(resources.SecondaryPointerShader)
            {
                hideFlags = HideFlags.DontSave,
                enableInstancing = true,
            };
            Color beamColor = new(0.1254902f, 0.7529412f, 1f, 0.5019608f);
            Material? templateMaterial = template._renderer.sharedMaterial;
            if (templateMaterial != null && templateMaterial.HasProperty(ColorId))
                beamColor = templateMaterial.color;
            _secondaryBeamMaterial.SetColor(ColorId, beamColor);

            _secondaryBeamRoot = new GameObject("ChromaGLS Secondary Laser Pointer", typeof(MeshFilter), typeof(MeshRenderer))
            {
                layer = template.gameObject.layer,
            };
            _secondaryBeamRoot.GetComponent<MeshFilter>().sharedMesh = templateFilter.sharedMesh;
            _secondaryBeamRenderer = _secondaryBeamRoot.GetComponent<MeshRenderer>();
            _secondaryBeamRenderer.sharedMaterial = _secondaryBeamMaterial;
            _secondaryBeamRenderer.sortingLayerID = template._renderer.sortingLayerID;
            _secondaryBeamRenderer.sortingOrder = template._renderer.sortingOrder;
            _secondaryBeamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _secondaryBeamRenderer.receiveShadows = false;
            _secondaryBeamRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            _secondaryBeamRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            _secondaryBeamBlock = new MaterialPropertyBlock();
            _secondaryBeamRoot.SetActive(false);
            return true;
        }

        // Held objects track the same aim anchor the laser pointer uses.
        internal static Transform GetAttachTransform(VRController controller)
        {
            return ResolveVirtualPointerTransform(controller);
        }

        // Use the rendered world plane because the Transform alone does not include SongCore's menu curvature.
        internal bool TryGetIntersection(
            Vector3 planePoint,
            Vector3 planeNormal,
            out Vector3 worldIntersection)
        {
            if (!TryGetActiveControllerRay(out Vector3 origin, out Vector3 direction))
            {
                worldIntersection = default;
                return false;
            }

            float distance = EvaluateForwardPlaneIntersectionDistance(origin, direction, planePoint, planeNormal);
            if (float.IsPositiveInfinity(distance))
            {
                worldIntersection = default;
                return false;
            }

            worldIntersection = origin + (direction * distance);
            return true;
        }

        private Vector2 SampleStick(VRController controller, bool spinKeys)
            => FerrofluidGrabPhysics.ApplyControllerDeadzone(SampleRawStick(controller, spinKeys));

        private Vector2 SampleRawStick(VRController controller, bool spinKeys)
        {
            if (!controller.active)
                return Vector2.zero;

            Vector2 raw;
#if FERROFLUID_TWEAKS
            if (IsFpfc(controller))
            {
                raw = SampleRoleKeys(spinKeys);
            }
            else
#endif
            {
#if V1_29_1
                raw = new Vector2(controller.horizontalAxisValue, controller.verticalAxisValue);
#else
                raw = controller.thumbstick;
#endif
            }

            return raw;
        }

#if FERROFLUID_TWEAKS
        private bool IsFpfc(VRController controller)
        {
#if V1_29_1
            return _fpfc != null && _fpfc.isActiveAndEnabled;
#else
            return controller.mouseMode;
#endif
        }

        private static Vector2 SampleRoleKeys(bool spinKeys)
        {
            return spinKeys
                ? FerrofluidGrabPhysics.EvaluateControllerKeyVector(
                    FerrofluidKeyboardInput.GetKey(KeyCode.T),
                    FerrofluidKeyboardInput.GetKey(KeyCode.F),
                    FerrofluidKeyboardInput.GetKey(KeyCode.G),
                    FerrofluidKeyboardInput.GetKey(KeyCode.H))
                : FerrofluidGrabPhysics.EvaluateControllerKeyVector(
                    FerrofluidKeyboardInput.GetKey(KeyCode.I),
                    FerrofluidKeyboardInput.GetKey(KeyCode.J),
                    FerrofluidKeyboardInput.GetKey(KeyCode.K),
                    FerrofluidKeyboardInput.GetKey(KeyCode.L));
        }

#if V1_29_1
        private static FirstPersonFlyingController? ResolveFpfc(VRController? leftController, VRController? rightController)
        {
            foreach (FirstPersonFlyingController fpfc in Resources.FindObjectsOfTypeAll<FirstPersonFlyingController>())
            {
                if (fpfc._controller0 == leftController || fpfc._controller1 == leftController
                    || fpfc._controller0 == rightController || fpfc._controller1 == rightController)
                {
                    return fpfc;
                }
            }

            return null;
        }
#endif
#endif

        private static VRController GetSelectedController(VRPointer pointer)
        {
#if V1_29_1
            return pointer.vrController;
#else
            return pointer.lastSelectedVrController;
#endif
        }

        private static MenuPlayerController? FindMenuPlayerController()
        {
            foreach (MenuPlayerController component in FindActiveMenuPlayerControllers())
            {
                return component;
            }

            return null;
        }

        // Skip inactive or controller-less menu players so they cannot hide a later usable rig.
        private static IEnumerable<MenuPlayerController> FindActiveMenuPlayerControllers()
        {
            foreach (MenuPlayerController controller in Resources.FindObjectsOfTypeAll<MenuPlayerController>())
            {
                if (controller.gameObject.activeInHierarchy)
                {
                    yield return controller;
                }
            }
        }

        private static Transform ResolveVirtualPointerTransform(VRController controller)
        {
#if V1_29_1
            return controller.transform;
#else
            return controller.viewAnchorTransform;
#endif
        }

        internal static float EvaluateForwardPlaneIntersectionDistance(
            Vector3 rayOrigin,
            Vector3 rayDirection,
            Vector3 planePoint,
            Vector3 planeNormal)
        {
            Vector3 normalizedDirection = rayDirection.normalized;
            float denominator = Vector3.Dot(normalizedDirection, planeNormal);
            if (Mathf.Abs(denominator) < 0.000001f)
            {
                return float.PositiveInfinity;
            }

            float distance = Vector3.Dot(planePoint - rayOrigin, planeNormal) / denominator;
            return distance > 0f
                ? distance
                : float.PositiveInfinity;
        }
    }
}
