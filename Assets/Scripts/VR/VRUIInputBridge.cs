using System.Collections.Generic;
using BNG;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UnityEngine.XR;

namespace MicroRepair.VR
{
    /// <summary>
    /// Ensures BNG's VRUISystem laser pointer drives all WorldSpace UI Canvases in VR
    /// (disabling conflicting InputSystemUIInputModule) and provides seamless desktop
    /// mouse / crosshair raycast clicking for testing without a headset.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class VRUIInputBridge : MonoBehaviour
    {
        private const float MaxLaserLength = 5.5f;

        [Header("Pointer Visibility")]
        [SerializeField] private bool alwaysShowRightPointer;
        [SerializeField] private float idlePointerLength = 2.4f;

        private static readonly List<Canvas> _registeredCanvases = new List<Canvas>();
        private static VRUIInputBridge _activeInstance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _registeredCanvases.Clear();
            _activeInstance = null;
        }

        private VRUISystem _vrUiSystem;
        private UIPointer _rightPointer;
        private UIPointer _leftPointer;
        private Camera _cachedCamera;
        private GameObject _hoveredSelectableGo;
        private PointerEventData _desktopEventData;
        private bool _pointersBound;
        private bool _isHubScene;
        private bool _temporaryAlwaysShow;
        private float _lastClickTime = -10f;

        public static IReadOnlyList<Canvas> RegisteredCanvases => _registeredCanvases;
        public bool AlwaysShowActivePointer => alwaysShowRightPointer || _isHubScene || _temporaryAlwaysShow;

        public void SetAlwaysShowRightPointer(bool value)
        {
            alwaysShowRightPointer = value;
            ApplyPointerVisibility();
        }

        public static void SetTemporaryAlwaysShowPointer(bool active)
        {
            if (_activeInstance != null)
            {
                _activeInstance._temporaryAlwaysShow = active;
                _activeInstance.ApplyPointerVisibility();
            }
        }

        public static void RegisterCanvas(Canvas canvas)
        {
            if (canvas == null) return;
            if (!_registeredCanvases.Contains(canvas))
            {
                _registeredCanvases.Add(canvas);
            }
            if (Application.isPlaying)
            {
                if (_activeInstance != null && !_activeInstance._pointersBound)
                {
                    _activeInstance.BindPointersAndCanvases();
                }
                var vrUi = _activeInstance != null && _activeInstance._vrUiSystem != null
                    ? _activeInstance._vrUiSystem
                    : FindFirstObjectByType<VRUISystem>();
                if (vrUi != null)
                {
                    vrUi.AddCanvas(canvas);
                }
            }
        }

        public static void UnregisterCanvas(Canvas canvas)
        {
            if (canvas == null) return;
            _registeredCanvases.Remove(canvas);
        }

        private void Awake()
        {
            _activeInstance = this;
            DisableConflictingEventSystems();

            _vrUiSystem = GetComponent<VRUISystem>();
            _isHubScene = alwaysShowRightPointer || FindFirstObjectByType<VRHubController>() != null;
            _registeredCanvases.RemoveAll(c => c == null);
        }

        private void DisableConflictingEventSystems()
        {
            var allModules = FindObjectsByType<InputSystemUIInputModule>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < allModules.Length; i++)
            {
                if (allModules[i] != null && allModules[i].enabled)
                {
                    allModules[i].enabled = false;
                }
            }

            var allEventSystems = FindObjectsByType<EventSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < allEventSystems.Length; i++)
            {
                EventSystem es = allEventSystems[i];
                if (es != null && es.gameObject != gameObject)
                {
                    es.enabled = false;
                    es.gameObject.SetActive(false);
                }
            }

            EventSystem ownEs = GetComponent<EventSystem>();
            if (ownEs != null && (EventSystem.current == null || EventSystem.current.gameObject != gameObject))
            {
                EventSystem.current = ownEs;
            }
        }

        private void OnDestroy()
        {
            if (_activeInstance == this)
            {
                _activeInstance = null;
            }
        }

        private void Start()
        {
            DisableConflictingEventSystems();
            if (!_isHubScene && (alwaysShowRightPointer || FindFirstObjectByType<VRHubController>() != null))
            {
                _isHubScene = true;
            }
            BindPointersAndCanvases();
        }

        private float _nextPointerBindTime;
        private readonly List<Selectable> _selectableScratch = new List<Selectable>(32);

        private void Update()
        {
            if (!_pointersBound && Time.unscaledTime >= _nextPointerBindTime)
            {
                _nextPointerBindTime = Time.unscaledTime + 0.5f;
                BindPointersAndCanvases();
            }

            if (XRSettings.isDeviceActive)
            {
                UpdateVrHandSwitch();
                ClearDesktopHover();
                return;
            }

            UpdateDesktopCanvasInteraction();
        }

        public void BindPointersAndCanvases()
        {
            if (_vrUiSystem == null) _vrUiSystem = GetComponent<VRUISystem>();
            if (_vrUiSystem == null) return;

            var ptrs = FindObjectsByType<UIPointer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < ptrs.Length; i++)
            {
                UIPointer p = ptrs[i];
                if (p == null) continue;
                p.FixedPointerLength = idlePointerLength;
                p.LineDistanceModifier = 1.0f;

                if (p.ControllerSide == ControllerHand.Right)
                {
                    _rightPointer = p;
                    _vrUiSystem.RightPointerTransform = p.transform;
                }
                else if (p.ControllerSide == ControllerHand.Left)
                {
                    _leftPointer = p;
                    _vrUiSystem.LeftPointerTransform = p.transform;
                }
            }

            if (_rightPointer != null)
            {
                _rightPointer.gameObject.SetActive(true);
                if (_leftPointer != null) _leftPointer.gameObject.SetActive(false);
                _vrUiSystem.SelectedHand = ControllerHand.Right;
                _vrUiSystem.ControllerInput = new List<ControllerBinding> { ControllerBinding.RightTrigger };
                _vrUiSystem.UpdateControllerHand(ControllerHand.Right);
                _pointersBound = true;
            }
            else if (_leftPointer != null)
            {
                _leftPointer.gameObject.SetActive(true);
                _vrUiSystem.SelectedHand = ControllerHand.Left;
                _vrUiSystem.ControllerInput = new List<ControllerBinding> { ControllerBinding.LeftTrigger };
                _vrUiSystem.UpdateControllerHand(ControllerHand.Left);
                _pointersBound = true;
            }

            ApplyPointerVisibility();

            for (int i = _registeredCanvases.Count - 1; i >= 0; i--)
            {
                Canvas c = _registeredCanvases[i];
                if (c == null)
                {
                    _registeredCanvases.RemoveAt(i);
                    continue;
                }
                _vrUiSystem.AddCanvas(c);
            }
        }

        private void ApplyPointerVisibility()
        {
            if (_vrUiSystem == null) return;
            bool keepActiveHandVisible = AlwaysShowActivePointer;
            if (_rightPointer != null)
            {
                _rightPointer.HidePointerIfNoObjectsFound = !(keepActiveHandVisible && _vrUiSystem.SelectedHand == ControllerHand.Right);
            }
            if (_leftPointer != null)
            {
                _leftPointer.HidePointerIfNoObjectsFound = !(keepActiveHandVisible && _vrUiSystem.SelectedHand == ControllerHand.Left);
            }
        }

        private bool HasAnyActiveRegisteredCanvas()
        {
            for (int i = 0; i < _registeredCanvases.Count; i++)
            {
                Canvas c = _registeredCanvases[i];
                if (c != null && c.gameObject.activeInHierarchy && c.enabled) return true;
            }
            return false;
        }

        private void UpdateVrHandSwitch()
        {
            if (_vrUiSystem == null || InputBridge.Instance == null) return;
            if (!AlwaysShowActivePointer && !HasAnyActiveRegisteredCanvas()) return;

            if (_leftPointer != null && InputBridge.Instance.LeftTriggerDown && _vrUiSystem.SelectedHand != ControllerHand.Left)
            {
                if (_rightPointer != null) _rightPointer.gameObject.SetActive(false);
                _leftPointer.gameObject.SetActive(true);
                _vrUiSystem.SelectedHand = ControllerHand.Left;
                _vrUiSystem.ControllerInput = new List<ControllerBinding> { ControllerBinding.LeftTrigger };
                _vrUiSystem.UpdateControllerHand(ControllerHand.Left);
                ApplyPointerVisibility();
            }
            else if (_rightPointer != null && InputBridge.Instance.RightTriggerDown && _vrUiSystem.SelectedHand != ControllerHand.Right)
            {
                if (_leftPointer != null) _leftPointer.gameObject.SetActive(false);
                _rightPointer.gameObject.SetActive(true);
                _vrUiSystem.SelectedHand = ControllerHand.Right;
                _vrUiSystem.ControllerInput = new List<ControllerBinding> { ControllerBinding.RightTrigger };
                _vrUiSystem.UpdateControllerHand(ControllerHand.Right);
                ApplyPointerVisibility();
            }
        }

        private void UpdateDesktopCanvasInteraction()
        {
            Camera cam = GetMainCamera();
            if (cam == null || _registeredCanvases.Count == 0)
            {
                ClearDesktopHover();
                return;
            }

            Ray ray;
            bool leftClickDown;
            bool leftClickHeld;

#if ENABLE_INPUT_SYSTEM
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            bool rightLookHeld = mouse != null && mouse.rightButton.isPressed;
            if (!rightLookHeld && mouse != null && Cursor.lockState != CursorLockMode.Locked)
            {
                Vector2 mPos = mouse.position.ReadValue();
                ray = cam.ScreenPointToRay(mPos);
            }
            else
            {
                ray = new Ray(cam.transform.position, cam.transform.forward);
            }
            leftClickDown = (mouse != null && mouse.leftButton.wasPressedThisFrame)
                || (kb != null && kb.eKey.wasPressedThisFrame);
            leftClickHeld = mouse != null && mouse.leftButton.isPressed;
#else
            bool rightLookHeld = Input.GetMouseButton(1);
            if (!rightLookHeld && Cursor.lockState != CursorLockMode.Locked)
            {
                ray = cam.ScreenPointToRay(Input.mousePosition);
            }
            else
            {
                ray = new Ray(cam.transform.position, cam.transform.forward);
            }
            leftClickDown = Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.E);
            leftClickHeld = Input.GetMouseButton(0);
#endif

            Selectable bestSelectable = null;
            float bestDist = MaxLaserLength + 1.5f;
            Vector3 bestHitWorld = Vector3.zero;

            for (int i = _registeredCanvases.Count - 1; i >= 0; i--)
            {
                Canvas c = _registeredCanvases[i];
                if (c == null)
                {
                    _registeredCanvases.RemoveAt(i);
                    continue;
                }
                if (!c.gameObject.activeInHierarchy || !c.enabled || c.renderMode != RenderMode.WorldSpace) continue;

                RectTransform canvasRt = c.transform as RectTransform;
                if (canvasRt == null) continue;

                Plane plane = new Plane(-canvasRt.forward, canvasRt.position);
                if (!plane.Raycast(ray, out float enter) || enter <= 0.05f || enter >= bestDist) continue;

                Vector3 hitWorld = ray.origin + ray.direction * enter;
                Vector3 hitLocal = canvasRt.InverseTransformPoint(hitWorld);
                if (!canvasRt.rect.Contains(new Vector2(hitLocal.x, hitLocal.y))) continue;

                // Pick topmost active Selectable (Button/Slider/Toggle) whose rect contains hitWorld
                _selectableScratch.Clear();
                c.GetComponentsInChildren<Selectable>(false, _selectableScratch);
                Selectable localBest = null;
                int bestHierarchyScore = -1;
                for (int s = 0; s < _selectableScratch.Count; s++)
                {
                    Selectable sel = _selectableScratch[s];
                    if (sel == null || !sel.IsInteractable() || !sel.gameObject.activeInHierarchy) continue;

                    RectTransform srt = sel.transform as RectTransform;
                    if (srt == null) continue;
                    Vector3 sLocal = srt.InverseTransformPoint(hitWorld);
                    if (!srt.rect.Contains(new Vector2(sLocal.x, sLocal.y))) continue;

                    int score = sel.transform.GetSiblingIndex();
                    Transform pt = sel.transform.parent;
                    int depth = 0;
                    while (pt != null && pt != canvasRt)
                    {
                        depth++;
                        pt = pt.parent;
                    }
                    int totalScore = depth * 100 + score;
                    if (totalScore >= bestHierarchyScore)
                    {
                        bestHierarchyScore = totalScore;
                        localBest = sel;
                    }
                }

                if (localBest != null)
                {
                    bestDist = enter;
                    bestSelectable = localBest;
                    bestHitWorld = hitWorld;
                }
            }

            if (_desktopEventData == null && EventSystem.current != null)
            {
                _desktopEventData = new PointerEventData(EventSystem.current);
            }

            GameObject newHover = bestSelectable != null ? bestSelectable.gameObject : null;
            if (newHover != _hoveredSelectableGo)
            {
                if (_hoveredSelectableGo != null && _desktopEventData != null)
                {
                    ExecuteEvents.Execute(_hoveredSelectableGo, _desktopEventData, ExecuteEvents.pointerExitHandler);
                }
                _hoveredSelectableGo = newHover;
                if (_hoveredSelectableGo != null && _desktopEventData != null)
                {
                    ExecuteEvents.Execute(_hoveredSelectableGo, _desktopEventData, ExecuteEvents.pointerEnterHandler);
                }
            }

            if (bestSelectable == null) return;

            if (bestSelectable is UnityEngine.UI.Slider slider && (leftClickDown || leftClickHeld))
            {
                RectTransform srt = slider.transform as RectTransform;
                if (srt != null)
                {
                    Vector3 local = srt.InverseTransformPoint(bestHitWorld);
                    float norm = Mathf.InverseLerp(srt.rect.xMin, srt.rect.xMax, local.x);
                    slider.normalizedValue = Mathf.Clamp01(norm);
                }
                return;
            }

            if (!leftClickDown || Time.unscaledTime - _lastClickTime < 0.14f) return;
            _lastClickTime = Time.unscaledTime;

            if (bestSelectable is UnityEngine.UI.Button btn)
            {
                btn.onClick?.Invoke();
            }
            else if (bestSelectable is Toggle tog)
            {
                tog.isOn = !tog.isOn;
            }
        }

        private void ClearDesktopHover()
        {
            if (_hoveredSelectableGo != null && _desktopEventData != null)
            {
                ExecuteEvents.Execute(_hoveredSelectableGo, _desktopEventData, ExecuteEvents.pointerExitHandler);
            }
            _hoveredSelectableGo = null;
        }

        private Camera GetMainCamera()
        {
            if (_cachedCamera == null || !_cachedCamera.isActiveAndEnabled)
            {
                _cachedCamera = Camera.main;
            }
            return _cachedCamera;
        }
    }
}
