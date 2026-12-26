using System.Collections;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    public enum PlayerScaleMode
    {
        BigHuman = 0,
        SmallFixik = 1
    }

    /// <summary>
    /// Handles comfort-faded switching between Big Human (1:1 Workshop) and Small Fixik (inside giant PC).
    /// Keeps XR_Rig_Fixiki at uniform scale = 1.0 by moving between appropriately scaled environments.
    /// </summary>
    public class VRScaleModeController : MonoBehaviour
    {
        [Header("Spawn Anchors")]
        [SerializeField] private Transform bigSpawnPoint;
        [SerializeField] private Transform smallSpawnPoint;

        [Header("Player & Fade")]
        [SerializeField] private BNGPlayerController playerController;
        [SerializeField] private CharacterController characterController;
        [SerializeField] private ScreenFader screenFader;
        [SerializeField] private float fadeHoldSeconds = 0.2f;
        [SerializeField] private float switchCooldown = 0.7f;

        [Header("Scale Controls")]
        [SerializeField] private BNG.Button bigScaleButton;
        [SerializeField] private BNG.Button smallScaleButton;
        [SerializeField] private bool startInBigMode = true;
        [SerializeField] private bool enableKeyboardTab = true;
        [SerializeField] private bool enableControllerToggle = false;

        private PlayerScaleMode _currentMode = PlayerScaleMode.BigHuman;
        private bool _isTransitioning;
        private float _lastSwitchTime = -10f;
        private bool _listenersBound;
        private bool _hasSavedSmallPose;
        private Vector3 _savedSmallPos;
        private float _savedSmallYaw;
        private VRGrappleHook _grappleHook;
        private VRInGameMenuController _inGameMenu;

        public PlayerScaleMode CurrentMode => _currentMode;
        public bool IsBigMode => _currentMode == PlayerScaleMode.BigHuman;
        public bool IsSmallMode => _currentMode == PlayerScaleMode.SmallFixik;
        public bool IsTransitioning => _isTransitioning;
        public bool HasSavedSmallPose => _hasSavedSmallPose;

        private void Awake()
        {
            ResolvePlayerRefs();
        }

        private void OnEnable()
        {
            BindButtonListeners();
        }

        private void Start()
        {
            ResolvePlayerRefs();
            BindButtonListeners();

            PlayerScaleMode initial = (VRGameSession.HasInstance && VRGameSession.Instance.StartInsidePc)
                ? PlayerScaleMode.SmallFixik
                : (startInBigMode ? PlayerScaleMode.BigHuman : PlayerScaleMode.SmallFixik);
            ApplyTeleportImmediate(initial, isStartup: true);
        }

        private void OnDisable()
        {
            UnbindButtonListeners();
            if (_isTransitioning)
            {
                StopAllCoroutines();
                _isTransitioning = false;
                if (screenFader != null) screenFader.DoFadeOut();
            }
        }

        private void Update()
        {
            if (_isTransitioning || Time.unscaledTime - _lastSwitchTime < switchCooldown)
            {
                return;
            }

            if (_inGameMenu != null && _inGameMenu.IsPauseOpen)
            {
                return;
            }

            bool toggleRequested = false;

            if (enableKeyboardTab)
            {
#if ENABLE_INPUT_SYSTEM
                if (UnityEngine.InputSystem.Keyboard.current != null &&
                    UnityEngine.InputSystem.Keyboard.current.tabKey.wasPressedThisFrame)
                {
                    toggleRequested = true;
                }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKeyDown(KeyCode.Tab))
                {
                    toggleRequested = true;
                }
#endif
            }

            if (!toggleRequested && enableControllerToggle && InputBridge.Instance != null)
            {
                if (InputBridge.Instance.BButtonDown || InputBridge.Instance.YButtonDown)
                {
                    toggleRequested = true;
                }
            }

            if (toggleRequested)
            {
                ToggleScale();
            }
        }

        public void Configure(
            Transform bigSpawn,
            Transform smallSpawn,
            BNG.Button workshopToSmallBtn = null,
            BNG.Button pcToBigBtn = null,
            bool startBig = true)
        {
            UnbindButtonListeners();
            bigSpawnPoint = bigSpawn;
            smallSpawnPoint = smallSpawn;
            bigScaleButton = workshopToSmallBtn;
            smallScaleButton = pcToBigBtn;
            startInBigMode = startBig;
            ResolvePlayerRefs();
            BindButtonListeners();
        }

        public void ToggleScale()
        {
            if (IsBigMode)
            {
                SwitchToSmall();
            }
            else
            {
                SwitchToBig();
            }
        }

        public void SwitchToBig()
        {
            RequestSwitch(PlayerScaleMode.BigHuman);
        }

        public void SwitchToSmall()
        {
            RequestSwitch(PlayerScaleMode.SmallFixik);
        }

        /// <summary>
        /// Instant non-coroutined switch used for automated Play Mode tests and startup positioning.
        /// </summary>
        public void SnapImmediateForTest(PlayerScaleMode targetMode)
        {
            if (_isTransitioning)
            {
                StopAllCoroutines();
                _isTransitioning = false;
            }

            if (_grappleHook != null) _grappleHook.CancelGrapple();
            ReleaseHeldItems();
            ApplyTeleportImmediate(targetMode);
            if (screenFader != null)
            {
                screenFader.DoFadeOut();
            }
        }

        private void RequestSwitch(PlayerScaleMode targetMode)
        {
            if (_isTransitioning || _currentMode == targetMode)
            {
                return;
            }

            if (_inGameMenu == null) _inGameMenu = FindFirstObjectByType<VRInGameMenuController>();
            if (_inGameMenu != null && (_inGameMenu.IsPauseOpen || _inGameMenu.IsCompleteOverlayOpen))
            {
                return;
            }

            if (Time.unscaledTime - _lastSwitchTime < switchCooldown)
            {
                return;
            }

            Transform destination = targetMode == PlayerScaleMode.BigHuman ? bigSpawnPoint : smallSpawnPoint;
            if (destination == null)
            {
                Debug.LogWarning($"[VRScaleModeController] Missing spawn point for {targetMode}.");
                return;
            }

            if (_grappleHook != null) _grappleHook.CancelGrapple();
            _lastSwitchTime = Time.unscaledTime;
            StartCoroutine(SwitchRoutine(targetMode));
        }

        private IEnumerator SwitchRoutine(PlayerScaleMode targetMode)
        {
            _isTransitioning = true;
            ResolvePlayerRefs();
            ReleaseHeldItems();

            if (screenFader != null)
            {
                screenFader.DoFadeIn();
                yield return new WaitForSecondsRealtime(fadeHoldSeconds);
            }

            ApplyTeleportImmediate(targetMode);
            VRHaptics.PulseBoth(0.25f, 0.25f, 0.06f);

            yield return new WaitForEndOfFrame();

            if (screenFader != null)
            {
                screenFader.DoFadeOut();
            }

            _isTransitioning = false;
        }

        private void ApplyTeleportImmediate(PlayerScaleMode targetMode, bool isStartup = false)
        {
            ResolvePlayerRefs();

            if (!isStartup && _currentMode == PlayerScaleMode.SmallFixik && targetMode != PlayerScaleMode.SmallFixik && playerController != null)
            {
                Transform saveSource = characterController != null ? characterController.transform : playerController.transform;
                _savedSmallPos = saveSource.position;
                _savedSmallYaw = saveSource.eulerAngles.y;
                _hasSavedSmallPose = true;
            }

            _currentMode = targetMode;

            Transform destination = targetMode == PlayerScaleMode.BigHuman ? bigSpawnPoint : smallSpawnPoint;
            if ((destination != null || (targetMode == PlayerScaleMode.SmallFixik && _hasSavedSmallPose)) && playerController != null)
            {
                Transform moveTarget = characterController != null ? characterController.transform : playerController.transform;
                if (characterController != null)
                {
                    characterController.enabled = false;
                }

                if (targetMode == PlayerScaleMode.SmallFixik && _hasSavedSmallPose)
                {
                    moveTarget.position = _savedSmallPos;
                    moveTarget.eulerAngles = new Vector3(0f, _savedSmallYaw, 0f);
                }
                else if (destination != null)
                {
                    Vector3 targetPos = destination.position;
                    if (characterController != null)
                    {
                        float footOffset = characterController.center.y - (characterController.height * 0.5f);
                        targetPos.y = destination.position.y + 0.05f - footOffset;
                    }

                    moveTarget.position = targetPos;
                    moveTarget.eulerAngles = new Vector3(0f, destination.eulerAngles.y, 0f);
                }

                playerController.LastTeleportTime = Time.time;

                Rigidbody rb = moveTarget.GetComponent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }

                if (characterController != null)
                {
                    characterController.enabled = true;
                }
            }

            PCRepairGameManager.Instance?.NotifyScaleChanged(targetMode);
        }

        private void ReleaseHeldItems()
        {
            if (playerController == null) return;

            Grabber[] grabbers = playerController.GetComponentsInChildren<Grabber>(true);
            for (int i = 0; i < grabbers.Length; i++)
            {
                if (grabbers[i] != null && grabbers[i].HeldGrabbable != null)
                {
                    grabbers[i].TryRelease();
                }
            }
        }

        private void ResolvePlayerRefs()
        {
            if (playerController == null)
            {
                playerController = FindFirstObjectByType<BNGPlayerController>();
            }

            if (characterController == null && playerController != null)
            {
                characterController = playerController.GetComponent<CharacterController>();
            }

            if (screenFader == null)
            {
                screenFader = FindFirstObjectByType<ScreenFader>();
            }

            if (_grappleHook == null)
            {
                _grappleHook = FindFirstObjectByType<VRGrappleHook>();
            }

            if (_inGameMenu == null)
            {
                _inGameMenu = FindFirstObjectByType<VRInGameMenuController>();
            }
        }

        private void BindButtonListeners()
        {
            if (_listenersBound) return;
            if (bigScaleButton != null)
            {
                bigScaleButton.onButtonDown.AddListener(SwitchToSmall);
            }

            if (smallScaleButton != null)
            {
                smallScaleButton.onButtonDown.AddListener(SwitchToBig);
            }

            _listenersBound = true;
        }

        private void UnbindButtonListeners()
        {
            if (!_listenersBound) return;
            if (bigScaleButton != null)
            {
                bigScaleButton.onButtonDown.RemoveListener(SwitchToSmall);
            }

            if (smallScaleButton != null)
            {
                smallScaleButton.onButtonDown.RemoveListener(SwitchToBig);
            }

            _listenersBound = false;
        }
    }
}
