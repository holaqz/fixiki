using System.Collections.Generic;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Chest-mounted VR trigger zone following the HMD torso position and yaw.
    /// Touching the chest badge with either hand + pressing Trigger or Grip toggles Big/Small scale.
    /// </summary>
    public class VRChestScaleTrigger : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private VRScaleModeController scaleController;
        [SerializeField] private Transform headTransform;
        [SerializeField] private Renderer badgeRenderer;

        [Header("Chest Positioning & Activation")]
        [SerializeField] private float chestDropBelowEye = 0.28f;
        [SerializeField] private float chestForwardOffset = 0.14f;
        [SerializeField] private float touchRadius = 0.16f;
        [SerializeField] private float triggerCooldown = 1.0f;

        private readonly List<Grabber> _grabbers = new List<Grabber>();
        private VRInGameMenuController _cachedMenu;
        private VRPomogator _cachedPomogator;
        private bool _leftInside;
        private bool _rightInside;
        private float _lastTriggerTime = -10f;

        public bool IsHandInside => _leftInside || _rightInside;

        private void Awake()
        {
            ResolveRefs();
        }

        private void Start()
        {
            ResolveRefs();
            UpdateVisual(false);
        }

        private void LateUpdate()
        {
            if (headTransform == null) ResolveRefs();
            if (headTransform != null)
            {
                Vector3 fwd = headTransform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                fwd.Normalize();

                transform.position = headTransform.position + fwd * chestForwardOffset + Vector3.down * chestDropBelowEye;
                transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            }

            EvaluateHandPresenceAndInput();
        }

        public void Configure(VRScaleModeController ctrl, Transform head, Renderer badge)
        {
            scaleController = ctrl;
            headTransform = head;
            badgeRenderer = badge;
        }

        public void TriggerChestPressForTest()
        {
            ResolveRefs();
            if (scaleController != null)
            {
                scaleController.ToggleScale();
            }
        }

        private void EvaluateHandPresenceAndInput()
        {
            if (_cachedMenu == null) _cachedMenu = FindFirstObjectByType<VRInGameMenuController>();
            if (_cachedMenu != null && (_cachedMenu.IsPauseOpen || _cachedMenu.IsCompleteOverlayOpen))
            {
                if (_leftInside || _rightInside) UpdateVisual(false);
                _leftInside = false;
                _rightInside = false;
                return;
            }
            if (_cachedPomogator == null) _cachedPomogator = FindFirstObjectByType<VRPomogator>();
            if (_cachedPomogator != null && _cachedPomogator.IsMenuOpen)
            {
                if (_leftInside || _rightInside) UpdateVisual(false);
                _leftInside = false;
                _rightInside = false;
                return;
            }

            bool leftNow = false;
            bool rightNow = false;

            for (int i = 0; i < _grabbers.Count; i++)
            {
                var g = _grabbers[i];
                if (g == null || !g.gameObject.activeInHierarchy || g.HoldingItem) continue;

                float dist = Vector3.Distance(g.transform.position, transform.position);
                if (dist <= touchRadius)
                {
                    if (g.HandSide == ControllerHand.Left) leftNow = true;
                    else if (g.HandSide == ControllerHand.Right) rightNow = true;
                }
            }

            if (leftNow && !_leftInside)
            {
                VRHaptics.Pulse(ControllerHand.Left, 0.25f, 0.2f, 0.04f);
            }
            if (rightNow && !_rightInside)
            {
                VRHaptics.Pulse(ControllerHand.Right, 0.25f, 0.2f, 0.04f);
            }

            if ((leftNow || rightNow) != (_leftInside || _rightInside))
            {
                UpdateVisual(leftNow || rightNow);
            }

            _leftInside = leftNow;
            _rightInside = rightNow;

            if ((!_leftInside && !_rightInside) || Time.unscaledTime - _lastTriggerTime < triggerCooldown)
            {
                return;
            }

            var input = InputBridge.Instance;
            if (input == null) return;

            bool leftPressed = _leftInside && (input.LeftTriggerDown || input.LeftGripDown);
            bool rightPressed = _rightInside && (input.RightTriggerDown || input.RightGripDown);

            if (leftPressed || rightPressed)
            {
                _lastTriggerTime = Time.unscaledTime;
                VRHaptics.Pulse(leftPressed ? ControllerHand.Left : ControllerHand.Right, 0.55f, 0.5f, 0.08f);
                scaleController?.ToggleScale();
            }
        }

        private void UpdateVisual(bool highlighted)
        {
            if (badgeRenderer == null) return;
            Material m = Application.isPlaying ? badgeRenderer.material : badgeRenderer.sharedMaterial;
            if (m == null) return;

            Color c = highlighted ? new Color(0.25f, 1.0f, 0.55f, 0.85f) : new Color(0.15f, 0.78f, 1.0f, 0.55f);
            m.color = c;
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * (highlighted ? 2.2f : 0.9f));
        }

        private void ResolveRefs()
        {
            if (scaleController == null)
            {
                scaleController = GetComponentInParent<VRScaleModeController>();
                if (scaleController == null) scaleController = FindFirstObjectByType<VRScaleModeController>();
            }

            if (headTransform == null)
            {
                var cam = Camera.main;
                if (cam != null) headTransform = cam.transform;
            }

            if (_grabbers.Count == 0)
            {
                Transform root = scaleController != null ? scaleController.transform : transform.root;
                if (root != null)
                {
                    _grabbers.AddRange(root.GetComponentsInChildren<Grabber>(true));
                }
            }
        }
    }
}
