using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Diagnostic multimeter inside the walk-in PSU enclosure.
    /// Continuity / Ohmmeter mode requires physical probe contact on fuse clips/contacts
    /// (and uses its own internal battery with PSU power OFF) to distinguish OL vs 0.0 Ω.
    /// </summary>
    public class VRMultimeterTool : MonoBehaviour
    {
        [Header("Multimeter Components")]
        [SerializeField] private Grabbable grabbable;
        [SerializeField] private Transform redProbeTip;
        [SerializeField] private Text lcdText;
        [SerializeField] private float probeRadius = 0.14f;
        [SerializeField] private float pcProbeRadius = 0.65f;

        private VRFuseSlot[] _cachedSlots;
        private VRFuseItem[] _cachedFuses;
        private VRFuseSlot _lastProbedSlot;
        private VRFuseItem _lastProbedItem;
        private float _lastFeedbackTime = -10f;
        private bool _showingReading;

        private void Awake()
        {
            if (grabbable == null) grabbable = GetComponent<Grabbable>();
        }

        private void Start()
        {
            ResetLcdIdle();
        }

        private void Update()
        {
            bool held = grabbable != null && grabbable.enabled && grabbable.BeingHeld;
            if (!held)
            {
                _lastProbedSlot = null;
                _lastProbedItem = null;
                if (_showingReading) ResetLcdIdle();
                return;
            }

            VRFuseSlot slot = FindProbeTarget(out bool viaKey);
            if (slot != null)
            {
                _lastProbedItem = null;
                if (viaKey || slot != _lastProbedSlot)
                {
                    _lastProbedSlot = slot;
                    ProbeInternal(slot, VRHaptics.GetHoldingHand(grabbable));
                }
                return;
            }

            _lastProbedSlot = null;

            VRFuseItem looseItem = FindLooseFuseTarget();
            if (looseItem != null)
            {
                if (looseItem != _lastProbedItem)
                {
                    _lastProbedItem = looseItem;
                    ProbeLooseFuse(looseItem, VRHaptics.GetHoldingHand(grabbable));
                }
                return;
            }

            _lastProbedItem = null;
            if (_showingReading)
            {
                ResetLcdIdle();
            }
        }

        public void Configure(Grabbable grab, Transform tip, Text screenText)
        {
            grabbable = grab;
            redProbeTip = tip;
            lcdText = screenText;
        }

        public bool ProbeSlotForTest(VRFuseSlot slot)
        {
            if (slot == null) return false;
            return ProbeInternal(slot, ControllerHand.None);
        }

        private void ResetLcdIdle()
        {
            _showingReading = false;
            if (lcdText != null)
            {
                lcdText.text = "---\nЩУП К ПРЕДУ";
                lcdText.color = new Color(0.85f, 0.92f, 1.0f);
            }
        }

        private bool ProbeInternal(VRFuseSlot slot, ControllerHand hand)
        {
            var mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut)
            {
                _lastProbedSlot = null;
                mgr.BlockIfLivePower(grabbable, slot.ProbeContactPosition);
                return false;
            }

            slot.ProbeWithMultimeter(out bool isBlown, out int requiredAmps);
            _showingReading = true;

            if (lcdText != null)
            {
                if (isBlown)
                {
                    lcdText.text = $"OL !\nОБРЫВ ({requiredAmps}A)";
                    lcdText.color = new Color(1.0f, 0.25f, 0.20f);
                }
                else
                {
                    lcdText.text = $"0.0 Ω\n{slot.SlotLabel}: ЦЕЛ ✓";
                    lcdText.color = new Color(0.25f, 0.95f, 0.45f);
                }
            }

            EmitProbeFeedback(hand, isBlown,
                isBlown
                    ? $"Обрыв в слоте {slot.SlotLabel} (нужен {requiredAmps}A)! Вытащи и замени."
                    : $"Слот {slot.SlotLabel} в норме (0.0 Ω). Проверь другой!");

            return isBlown;
        }

        private void ProbeLooseFuse(VRFuseItem item, ControllerHand hand)
        {
            bool isBlown = item.IsBlown;
            _showingReading = true;

            if (lcdText != null)
            {
                if (isBlown)
                {
                    lcdText.text = "OL !\nСГОРЕЛ";
                    lcdText.color = new Color(1.0f, 0.25f, 0.20f);
                }
                else
                {
                    lcdText.text = "0.0 Ω\nЦЕЛ ✓";
                    lcdText.color = new Color(0.25f, 0.95f, 0.45f);
                }
            }

            EmitProbeFeedback(hand, isBlown,
                isBlown
                    ? "Прозвонка: предохранитель сгорел (OL !)"
                    : "Прозвонка: предохранитель исправен (0.0 Ω)");
        }

        private void EmitProbeFeedback(ControllerHand hand, bool isBlown, string message)
        {
            if (Time.unscaledTime - _lastFeedbackTime <= 0.35f) return;
            _lastFeedbackTime = Time.unscaledTime;
            ProceduralAudio.Instance.PlayClick();
            if (hand != ControllerHand.None)
            {
                VRHaptics.Pulse(hand, isBlown ? 0.8f : 0.3f, isBlown ? 0.6f : 0.25f, isBlown ? 0.12f : 0.04f);
            }
            PCRepairGameManager.Instance?.NotifyRepairProgress(message);
        }

        private VRFuseSlot FindProbeTarget(out bool viaKey)
        {
            viaKey = false;

            // Physical shield door blocks probing slots until opened
            var qm = PCRepairGameManager.Instance != null ? PCRepairGameManager.Instance.PsuQuestManager : null;
            if (qm != null && !qm.IsFuseShieldOpened)
            {
                return null;
            }

            if (_cachedSlots == null || _cachedSlots.Length == 0)
            {
                _cachedSlots = FindObjectsByType<VRFuseSlot>(FindObjectsSortMode.None);
            }

            Vector3 tipPos = redProbeTip != null ? redProbeTip.position : transform.position;
            VRFuseSlot nearest = null;
            float bestDist = probeRadius;

            for (int i = 0; i < _cachedSlots.Length; i++)
            {
                VRFuseSlot s = _cachedSlots[i];
                if (s == null || !s.gameObject.activeInHierarchy) continue;
                float d = s.GetDistanceToFuseContacts(tipPos);
                if (d <= bestDist)
                {
                    bestDist = d;
                    nearest = s;
                }
            }

            if (nearest != null) return nearest;

            // PC fallback: requires pressing E while standing close with probe aimed directly at the fuse slot
            if (WasProbeKeyPressed() && Camera.main != null)
            {
                Vector3 camPos = Camera.main.transform.position;
                Vector3 camFwd = Camera.main.transform.forward;
                float bestScore = float.MaxValue;
                for (int i = 0; i < _cachedSlots.Length; i++)
                {
                    VRFuseSlot s = _cachedSlots[i];
                    if (s == null || !s.gameObject.activeInHierarchy) continue;
                    float tipDist = s.GetDistanceToFuseContacts(tipPos);
                    if (tipDist <= pcProbeRadius)
                    {
                        Vector3 toSlot = (s.ProbeContactPosition - camPos).normalized;
                        float dot = Vector3.Dot(camFwd, toSlot);
                        if (dot > 0.80f && tipDist < bestScore)
                        {
                            bestScore = tipDist;
                            nearest = s;
                            viaKey = true;
                        }
                    }
                }
            }

            return nearest;
        }

        private VRFuseItem FindLooseFuseTarget()
        {
            if (_cachedFuses == null || _cachedFuses.Length == 0)
            {
                _cachedFuses = FindObjectsByType<VRFuseItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            }
            Vector3 tipPos = redProbeTip != null ? redProbeTip.position : transform.position;
            VRFuseItem nearest = null;
            float bestDist = probeRadius;
            for (int i = 0; i < _cachedFuses.Length; i++)
            {
                VRFuseItem item = _cachedFuses[i];
                if (item == null || !item.gameObject.activeInHierarchy || item.IsSeatedInSlot) continue;
                float d = Vector3.Distance(tipPos, item.transform.position);
                if (d <= bestDist)
                {
                    bestDist = d;
                    nearest = item;
                }
            }
            return nearest;
        }

        private static bool WasProbeKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E))
            {
                return true;
            }
#endif
            return false;
        }
    }
}
