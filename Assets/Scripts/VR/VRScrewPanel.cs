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

        private Quaternion _closedRot;
        private Quaternion _openRot;
        private Coroutine _animRoutine;

        public bool IsOpened { get; private set; }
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
        }

        private void Start()
        {
            RefreshLabel();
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
                OpenPanel();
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

            ProceduralAudio.Instance.PlaySuccess();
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

        private void RefreshLabel()
        {
            if (statusLabel == null) return;
            statusLabel.text = IsOpened
                ? $"{panelTitle}\nОТКРЫТО ✓"
                : $"{panelTitle}\nВинты: {UnscrewedCount}/4";
        }
    }
}
