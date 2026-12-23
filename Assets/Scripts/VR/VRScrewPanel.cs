using System.Collections;
using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Hinged panel bolted shut by 4 cross-pattern screws (Tool Chest lid or PSU Service Door).
    /// Opens smoothly and unlocks interior rewards once all 4 screws are removed.
    /// </summary>
    public class VRScrewPanel : MonoBehaviour
    {
        [Header("Panel Setup")]
        [SerializeField] private string panelTitle = "Крышка";
        [SerializeField] private VRScrew[] screws = new VRScrew[4];
        [SerializeField] private Transform hingePivot;
        [SerializeField] private Vector3 openEulerOffset = new Vector3(-105f, 0f, 0f);
        [SerializeField] private Collider doorBlockerCollider;
        [SerializeField] private Grabbable[] unlockOnOpen;
        [SerializeField] private Text statusLabel;
        [SerializeField] private VRHingedDoor hingedDoor;

        [Header("Electromagnetic Lock (PSU Circuit Gate)")]
        [SerializeField] private bool startsElectroLocked;
        [SerializeField] private Renderer electroLockLed;
        [SerializeField] private Transform electroLockBolt;
        [SerializeField] private Vector3 boltRetractedLocalOffset = new Vector3(0.32f, 0f, 0f);
        [SerializeField] private string electroLockMessage = "Щиток заблокирован электрозамком — сначала восстанови цепь БП!";

        private Quaternion _closedRot;
        private Quaternion _openRot;
        private Coroutine _animRoutine;
        private Coroutine _boltRoutine;
        private Vector3 _boltLockedLocalPos;
        private bool _boltPosCached;
        private MaterialPropertyBlock _lockMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public bool IsOpened { get; private set; }
        public bool IsElectromagneticallyLocked { get; private set; }
        public string ElectroLockMessage => electroLockMessage;
        public int UnscrewedCount
        {
            get
            {
                int c = 0;
                if (screws == null) return 0;
                for (int i = 0; i < screws.Length; i++)
                {
                    if (screws[i] != null && screws[i].IsUnscrewed) c++;
                }
                return c;
            }
        }

        private void Awake()
        {
            if (hingedDoor == null) hingedDoor = GetComponent<VRHingedDoor>();
            if (hingePivot != null)
            {
                _closedRot = hingePivot.localRotation;
                _openRot = _closedRot * Quaternion.Euler(openEulerOffset);
            }

            LockProtectedItems(true);
            IsElectromagneticallyLocked = startsElectroLocked;
            CacheBoltPos();
            ApplyElectroLockVisuals(instant: true);
        }

        private void Start()
        {
            RefreshLabel();
        }

        private void OnEnable()
        {
            if (hingedDoor == null) hingedDoor = GetComponent<VRHingedDoor>();
            if (hingedDoor != null)
            {
                hingedDoor.OnLockedInteractAttempt -= HandleLockedDoorInteractAttempt;
                hingedDoor.OnLockedInteractAttempt += HandleLockedDoorInteractAttempt;
            }
        }

        private void OnDisable()
        {
            if (hingedDoor != null)
            {
                hingedDoor.OnLockedInteractAttempt -= HandleLockedDoorInteractAttempt;
            }
        }

        private void HandleLockedDoorInteractAttempt()
        {
            if (IsOpened) return;
            if (UnscrewedCount >= 4 && IsElectromagneticallyLocked)
            {
                ProceduralAudio.Instance.PlayErrorBuzz();
                VRHaptics.PulseBoth(0.55f, 0.35f, 0.10f);
                TriggerJamWobble(null);
                PCRepairGameManager.Instance?.NotifyRepairProgress(
                    "Винты сняты, но люк держит электрозамок — восстанови цепь БП!", true);
            }
            else if (UnscrewedCount < 4)
            {
                ProceduralAudio.Instance.PlayErrorBuzz();
                VRHaptics.PulseBoth(0.45f, 0.30f, 0.08f);
                TriggerJamWobble(null);
                PCRepairGameManager.Instance?.NotifyRepairProgress(
                    $"Сначала открути винты люка ({UnscrewedCount}/4)!", true);
            }
        }

        public void Configure(
            string title,
            VRScrew[] panelScrews,
            Transform hinge,
            Vector3 openEuler,
            Collider blocker,
            Grabbable[] unlockables,
            Text label)
        {
            panelTitle = title;
            screws = panelScrews;
            hingePivot = hinge;
            openEulerOffset = openEuler;
            doorBlockerCollider = blocker;
            unlockOnOpen = unlockables;
            statusLabel = label;

            if (hingePivot != null)
            {
                _closedRot = hingePivot.localRotation;
                _openRot = _closedRot * Quaternion.Euler(openEulerOffset);
            }

            LockProtectedItems(true);
            RefreshLabel();
        }

        public bool CheckCrossPatternAllowed(VRScrew candidate)
        {
            if (candidate == null || screws == null || screws.Length < 4) return true;

            int idx = candidate.CornerIndex;
            bool pairAStarted = IsPairPartiallyDone(0, 1);
            bool pairBStarted = IsPairPartiallyDone(2, 3);

            if (pairAStarted && idx != 0 && idx != 1) return false;
            if (pairBStarted && idx != 2 && idx != 3) return false;
            return true;
        }

        public void NotifyScrewStarted(VRScrew started)
        {
            RefreshDiagonalHighlights();
            RefreshLabel();
        }

        public void NotifyScrewUnscrewed(VRScrew removed)
        {
            RefreshDiagonalHighlights();
            RefreshLabel();

            if (!IsOpened && UnscrewedCount >= 4)
            {
                if (IsElectromagneticallyLocked)
                {
                    TriggerJamWobble(removed);
                    ProceduralAudio.Instance.PlayErrorBuzz();
                    VRHaptics.PulseBoth(0.55f, 0.35f, 0.10f);
                    PCRepairGameManager.Instance?.NotifyRepairProgress(
                        "Винты сняты, но люк держит электрозамок — восстанови цепь БП!", true);
                }
                else
                {
                    OpenPanel();
                }
            }
        }

        public void TriggerJamWobble(VRScrew attempted)
        {
            RefreshDiagonalHighlights();
            if (hingePivot == null || IsOpened) return;
            if (_animRoutine != null) StopCoroutine(_animRoutine);
            _animRoutine = StartCoroutine(JamWobbleRoutine());
        }

        public bool ForceOpenForTest(ScrewHeadType head)
        {
            if (IsOpened) return true;
            if (screws == null || screws.Length < 4) return false;

            int[] diagOrder = new int[] { 0, 1, 2, 3 };
            for (int i = 0; i < diagOrder.Length; i++)
            {
                VRScrew s = screws[diagOrder[i]];
                if (s != null && !s.ForceUnscrewForTest(head))
                {
                    return false;
                }
            }
            return IsOpened;
        }

        private bool IsPairPartiallyDone(int idxA, int idxB)
        {
            VRScrew a = screws[idxA];
            VRScrew b = screws[idxB];
            bool aActive = a != null && (a.IsUnscrewed || a.Progress > 0.05f);
            bool bActive = b != null && (b.IsUnscrewed || b.Progress > 0.05f);
            bool bothDone = (a == null || a.IsUnscrewed) && (b == null || b.IsUnscrewed);
            return (aActive || bActive) && !bothDone;
        }

        private void RefreshDiagonalHighlights()
        {
            if (screws == null || screws.Length < 4) return;
            for (int i = 0; i < 4; i++)
            {
                if (screws[i] != null) screws[i].SetHighlight(false, Color.cyan);
            }

            HighlightPendingPartner(0, 1);
            HighlightPendingPartner(2, 3);
        }

        private void HighlightPendingPartner(int idxA, int idxB)
        {
            VRScrew a = screws[idxA];
            VRScrew b = screws[idxB];
            if (a == null || b == null) return;

            bool aTouched = a.IsUnscrewed || a.Progress > 0.05f;
            bool bTouched = b.IsUnscrewed || b.Progress > 0.05f;
            if (aTouched && !b.IsUnscrewed) b.SetHighlight(true, new Color(0.18f, 0.90f, 1.0f));
            if (bTouched && !a.IsUnscrewed) a.SetHighlight(true, new Color(0.18f, 0.90f, 1.0f));
        }

        private void OpenPanel()
        {
            IsOpened = true;
            if (doorBlockerCollider != null) doorBlockerCollider.enabled = false;
            LockProtectedItems(false);
            RefreshLabel();

            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.75f, 0.6f, 0.14f);
            PCRepairGameManager.Instance?.NotifyRepairProgress($"{panelTitle}: открыто!");

            if (hingedDoor != null)
            {
                hingedDoor.UnlockDoor();
            }
            else if (hingePivot != null)
            {
                if (_animRoutine != null) StopCoroutine(_animRoutine);
                _animRoutine = StartCoroutine(OpenSwingRoutine());
            }
        }

        private void LockProtectedItems(bool locked)
        {
            if (unlockOnOpen == null) return;
            for (int i = 0; i < unlockOnOpen.Length; i++)
            {
                Grabbable g = unlockOnOpen[i];
                if (g == null) continue;

                var rb = g.GetComponent<Rigidbody>();
                if (locked)
                {
                    g.enabled = false;
                    if (rb != null)
                    {
                        rb.isKinematic = false;
                        rb.useGravity = false;
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                        rb.constraints = RigidbodyConstraints.FreezeAll;
                    }
                }
                else
                {
                    if (rb != null)
                    {
                        rb.isKinematic = false;
                        rb.constraints = RigidbodyConstraints.None;
                        rb.useGravity = true;
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }
                    g.ForceDisableKinematicOnDrop = true;
                    g.enabled = true;
                }
            }
        }

        private IEnumerator OpenSwingRoutine()
        {
            Quaternion start = hingePivot.localRotation;
            float elapsed = 0f;
            const float dur = 0.55f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, elapsed / dur);
                hingePivot.localRotation = Quaternion.Slerp(start, _openRot, t);
                yield return null;
            }
            hingePivot.localRotation = _openRot;
            _animRoutine = null;
        }

        private IEnumerator JamWobbleRoutine()
        {
            Quaternion jitter = _closedRot * Quaternion.Euler(openEulerOffset.normalized * 4f);
            hingePivot.localRotation = jitter;
            yield return new WaitForSeconds(0.12f);
            if (!IsOpened) hingePivot.localRotation = _closedRot;
            _animRoutine = null;
        }

        public void ConfigureElectroLock(bool locked, Renderer ledRend, Transform boltTr, Vector3 retractOffset, string reason = null)
        {
            startsElectroLocked = locked;
            IsElectromagneticallyLocked = locked;
            electroLockLed = ledRend;
            electroLockBolt = boltTr;
            boltRetractedLocalOffset = retractOffset;
            if (!string.IsNullOrEmpty(reason)) electroLockMessage = reason;
            _boltPosCached = false;
            CacheBoltPos();
            ApplyElectroLockVisuals(instant: true);
        }

        public void SetElectromagneticLock(bool locked, bool playFeedback = false)
        {
            if (IsElectromagneticallyLocked == locked) return;
            IsElectromagneticallyLocked = locked;
            CacheBoltPos();
            ApplyElectroLockVisuals(instant: false);
            RefreshLabel();

            if (!locked && !IsOpened && UnscrewedCount >= 4)
            {
                OpenPanel();
            }
            else if (playFeedback)
            {
                if (ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayClick();
                VRHaptics.PulseBoth(0.60f, 0.50f, 0.12f);
            }
        }

        private void CacheBoltPos()
        {
            if (_boltPosCached || electroLockBolt == null) return;
            _boltLockedLocalPos = electroLockBolt.localPosition;
            _boltPosCached = true;
        }

        private void ApplyElectroLockVisuals(bool instant)
        {
            if (electroLockLed != null)
            {
                if (_lockMpb == null) _lockMpb = new MaterialPropertyBlock();
                Color c = IsElectromagneticallyLocked
                    ? new Color(0.95f, 0.24f, 0.18f, 1f)
                    : new Color(0.18f, 0.92f, 0.52f, 1f);
                electroLockLed.GetPropertyBlock(_lockMpb);
                _lockMpb.SetColor(BaseColorId, c);
                _lockMpb.SetColor(ColorId, c);
                _lockMpb.SetColor(EmissionColorId, c * (IsElectromagneticallyLocked ? 1.1f : 2.0f));
                electroLockLed.SetPropertyBlock(_lockMpb);
            }

            if (electroLockBolt != null)
            {
                Vector3 target = IsElectromagneticallyLocked
                    ? _boltLockedLocalPos
                    : _boltLockedLocalPos + boltRetractedLocalOffset;

                if (_boltRoutine != null)
                {
                    StopCoroutine(_boltRoutine);
                    _boltRoutine = null;
                }

                if (instant || !Application.isPlaying || !gameObject.activeInHierarchy)
                {
                    electroLockBolt.localPosition = target;
                }
                else
                {
                    _boltRoutine = StartCoroutine(AnimateBoltRoutine(target, 0.32f));
                }
            }
        }

        private IEnumerator AnimateBoltRoutine(Vector3 targetLocalPos, float duration)
        {
            Vector3 start = electroLockBolt.localPosition;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                electroLockBolt.localPosition = Vector3.Lerp(start, targetLocalPos, t);
                yield return null;
            }
            electroLockBolt.localPosition = targetLocalPos;
            _boltRoutine = null;
        }

        private void RefreshLabel()
        {
            if (statusLabel == null) return;
            if (IsOpened)
            {
                statusLabel.text = $"{panelTitle}\nОТКРЫТО ✓";
            }
            else if (UnscrewedCount >= 4 && IsElectromagneticallyLocked)
            {
                statusLabel.text = $"{panelTitle}\nЭлектрозамок (цепь БП)";
            }
            else
            {
                statusLabel.text = $"{panelTitle}\nВинты: {UnscrewedCount}/4";
            }
        }
    }
}
