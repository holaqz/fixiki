using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MicroRepair
{
    public class PlayerInteraction : MonoBehaviour
    {
        [Header("Interaction Settings")]
        [SerializeField] private float rayDistance = 5.0f;
        [SerializeField] private LayerMask interactableLayers = ~0; // default all
        [SerializeField] private Camera playerCamera;
        [SerializeField] private PlayerInventory inventory;

        [Header("Vacuum Settings")]
        [SerializeField] private float vacuumSpeed = 1.1f; // per second

        // Current HUD feedback
        public string CurrentHint { get; private set; } = "";
        public float CurrentProgress { get; private set; } = 0f;
        public bool IsBusy { get; private set; } = false;

        private FixableCapacitor _activeCapacitor;
        private DustPile _lockedDustTarget;

        private void Awake()
        {
            if (playerCamera == null) playerCamera = Camera.main;
            if (inventory == null) inventory = GetComponent<PlayerInventory>();
        }

        private void Update()
        {
            if (playerCamera == null)
            {
                playerCamera = Camera.main;
                if (playerCamera == null) return;
            }

            PerformRaycast();
        }

        private void PerformRaycast()
        {
            Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit hit;

            bool isHoldingLMB = false;
            bool isEPressed = false;

#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse != null) isHoldingLMB = mouse.leftButton.isPressed;

            var kb = Keyboard.current;
            if (kb != null) isEPressed = kb.eKey.wasPressedThisFrame;
#endif

            CurrentHint = "";
            CurrentProgress = 0f;
            IsBusy = false;

            // Assisted vacuum lock: keep sucking current dust pile while holding LMB if looking generally at it
            if (_lockedDustTarget != null && isHoldingLMB && !_lockedDustTarget.IsCleaned && _lockedDustTarget.gameObject.activeInHierarchy && inventory != null && inventory.CurrentTool == ToolType.Vacuum)
            {
                Vector3 toDust = _lockedDustTarget.transform.position - ray.origin;
                float angle = Vector3.Angle(ray.direction, toDust);
                if (angle < 45f && toDust.magnitude <= rayDistance * 1.3f)
                {
                    HandleDustInteraction(_lockedDustTarget, true);
                    return;
                }
            }
            _lockedDustTarget = null;

            // Wide suction SphereCast for vacuum, precise ray for soldering
            float castRadius = (inventory != null && inventory.CurrentTool == ToolType.Vacuum) ? 0.35f : 0.05f;
            if (Physics.SphereCast(ray, castRadius, out hit, rayDistance, interactableLayers))
            {
                // Check if hit dust
                DustPile dust = hit.collider.GetComponentInParent<DustPile>();
                if (dust != null && !dust.IsCleaned)
                {
                    if (isHoldingLMB) _lockedDustTarget = dust;
                    HandleDustInteraction(dust, isHoldingLMB);
                    return;
                }

                // Check if hit capacitor
                FixableCapacitor cap = hit.collider.GetComponentInParent<FixableCapacitor>();
                if (cap != null)
                {
                    HandleCapacitorInteraction(cap, isHoldingLMB, isEPressed);
                    return;
                }
            }

            // If we were heating a capacitor and stopped aiming at it or let go
            if (_activeCapacitor != null)
            {
                _activeCapacitor.StopSolderHeat();
                _activeCapacitor = null;
            }

            ProceduralAudio.Instance.SetLoopingSound(false, true);
        }

        private void HandleDustInteraction(DustPile dust, bool isHoldingLMB)
        {
            if (_activeCapacitor != null)
            {
                _activeCapacitor.StopSolderHeat();
                _activeCapacitor = null;
            }

            if (inventory == null || inventory.CurrentTool != ToolType.Vacuum)
            {
                CurrentHint = "Переключитесь на Пылесос [1]";
                ProceduralAudio.Instance.SetLoopingSound(false, true);
                return;
            }

            if (isHoldingLMB)
            {
                dust.Clean(vacuumSpeed * Time.deltaTime);
                ProceduralAudio.Instance.SetLoopingSound(true, true);
                CurrentHint = "Уборка пыли...";
                IsBusy = true;
            }
            else
            {
                ProceduralAudio.Instance.SetLoopingSound(false, true);
                CurrentHint = "[Зажмите ЛКМ] Пылесосить пыль";
            }
        }

        private void HandleCapacitorInteraction(FixableCapacitor cap, bool isHoldingLMB, bool isEPressed)
        {
            ProceduralAudio.Instance.SetLoopingSound(false, true);

            switch (cap.State)
            {
                case CapacitorState.Dusty:
                    if (_activeCapacitor != null) { _activeCapacitor.StopSolderHeat(); _activeCapacitor = null; }
                    int remaining = cap.RemainingDustCount;
                    CurrentHint = (remaining > 0)
                        ? $"Сначала уберите пыль пылесосом [1]! (Осталось кучек: {remaining})"
                        : "Сначала уберите пыль пылесосом [1]!";
                    break;

                case CapacitorState.BrokenSoldered:
                    if (inventory == null || inventory.CurrentTool != ToolType.SolderingIron)
                    {
                        if (_activeCapacitor != null) { _activeCapacitor.StopSolderHeat(); _activeCapacitor = null; }
                        CurrentHint = "Переключитесь на Паяльник [2]";
                    }
                    else
                    {
                        if (isHoldingLMB)
                        {
                            _activeCapacitor = cap;
                            cap.ApplySolderHeat(Time.deltaTime);
                            CurrentProgress = cap.SolderProgress;
                            CurrentHint = $"Выпаивание контактов ({Mathf.RoundToInt(CurrentProgress * 100)}%)";
                            IsBusy = true;
                        }
                        else
                        {
                            if (_activeCapacitor != null) { _activeCapacitor.StopSolderHeat(); _activeCapacitor = null; }
                            CurrentHint = "[Зажмите ЛКМ] Выпаять контакты";
                        }
                    }
                    break;

                case CapacitorState.BrokenLoose:
                    if (_activeCapacitor != null) { _activeCapacitor.StopSolderHeat(); _activeCapacitor = null; }
                    CurrentHint = "[E] Забрать старый конденсатор";
                    if (isEPressed)
                    {
                        cap.TryRemoveBrokenCapacitor();
                    }
                    break;

                case CapacitorState.EmptySocket:
                    if (_activeCapacitor != null) { _activeCapacitor.StopSolderHeat(); _activeCapacitor = null; }
                    if (inventory != null && (inventory.CurrentTool == ToolType.NewCapacitor || inventory.hasNewCapacitor))
                    {
                        CurrentHint = "[E] Установить новый конденсатор";
                        if (isEPressed)
                        {
                            if (cap.TryInsertNewCapacitor())
                            {
                                inventory.ConsumeNewCapacitor();
                            }
                        }
                    }
                    else
                    {
                        CurrentHint = "Возьмите новый конденсатор [3]";
                    }
                    break;

                case CapacitorState.NewPlaced:
                    if (inventory == null || inventory.CurrentTool != ToolType.SolderingIron)
                    {
                        if (_activeCapacitor != null) { _activeCapacitor.StopSolderHeat(); _activeCapacitor = null; }
                        CurrentHint = "Переключитесь на Паяльник [2]";
                    }
                    else
                    {
                        if (isHoldingLMB)
                        {
                            _activeCapacitor = cap;
                            cap.ApplySolderHeat(Time.deltaTime);
                            CurrentProgress = cap.SolderProgress;
                            CurrentHint = $"Запаивание контактов ({Mathf.RoundToInt(CurrentProgress * 100)}%)";
                            IsBusy = true;
                        }
                        else
                        {
                            if (_activeCapacitor != null) { _activeCapacitor.StopSolderHeat(); _activeCapacitor = null; }
                            CurrentHint = "[Зажмите ЛКМ] Запаять контакты";
                        }
                    }
                    break;

                case CapacitorState.Repaired:
                    if (_activeCapacitor != null) { _activeCapacitor.StopSolderHeat(); _activeCapacitor = null; }
                    CurrentHint = "Система исправна! Компьютер включен!";
                    break;
            }
        }
    }
}
