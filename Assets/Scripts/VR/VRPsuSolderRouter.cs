using System;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Dual-pad solder bridge router for the PSU Stabilizer puzzle.
    /// Soldering one pad automatically clears the opposite pad to prevent shorts;
    /// heating the currently soldered pad desolders it back to -1.
    /// </summary>
    public class VRPsuSolderRouter : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Color IdlePadColor = new Color(0.95f, 0.68f, 0.18f, 1f);
        private static readonly Color HeatingPadColor = new Color(1.00f, 0.52f, 0.12f, 1f);
        private static readonly Color ActivePadColor = new Color(0.20f, 0.90f, 0.65f, 1f);

        [Header("Router References")]
        [SerializeField] private string routerId = "Router";
        [SerializeField] private Transform[] padPoints = new Transform[2];
        [SerializeField] private GameObject[] solderBlobs = new GameObject[2];
        [SerializeField] private Renderer[] padRings = new Renderer[2];
        [SerializeField] private ParticleSystem solderSparks;

        [Header("Soldering Tuning")]
        [SerializeField] private float ironContactRadius = 0.24f;
        [SerializeField] private float heatRequiredSeconds = 0.45f;
        [SerializeField] private float pcInteractRadius = 2.8f;

        private int _activePadIndex = -1;
        private int _heatingPadIndex = -1;
        private float _heatProgress;
        private bool _loopActive;
        private bool _permanentlyLocked;
        private int _waitReleasePad = -1;
        private float _sparkAccum;

        private VRSolderingIron _iron;
        private float _nextIronSearchTime;
        private MaterialPropertyBlock _mpb;

        public event Action<VRPsuSolderRouter> OnRouterChanged;

        public string RouterId => routerId;
        public int ActivePadIndex => _activePadIndex;

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            RefreshBlobsAndRings();
        }

        private void OnDisable()
        {
            StopHeating();
        }

        public void LockPermanently()
        {
            _permanentlyLocked = true;
            StopHeating();
            RefreshBlobsAndRings();
        }

        public void UnlockForReset()
        {
            _permanentlyLocked = false;
            StopHeating();
            RefreshBlobsAndRings();
        }

        private void Update()
        {
            if (_permanentlyLocked) return;
            VRSolderingIron iron = GetSolderingIron();
            bool ironHeld = iron != null && iron.IsHeldByPlayer;
            int targetPad = ironHeld ? FindTargetPad(iron) : -1;

            if (targetPad < 0)
            {
                _waitReleasePad = -1;
                if (_heatingPadIndex >= 0 || _loopActive)
                {
                    StopHeating();
                    RefreshBlobsAndRings();
                }
                return;
            }

            if (_waitReleasePad == targetPad)
            {
                if (_loopActive) StopHeating();
                return;
            }

            Transform padT = GetPadTransform(targetPad);
            Vector3 padPos = padT != null ? padT.position : transform.position;

            PCRepairGameManager mgr = PCRepairGameManager.Instance;
            if (mgr != null && !mgr.IsPowerCut && mgr.BlockIfLivePower(iron.Grabbable, padPos))
            {
                _waitReleasePad = targetPad;
                StopHeating();
                RefreshBlobsAndRings();
                return;
            }

            if (_heatingPadIndex != targetPad)
            {
                _heatingPadIndex = targetPad;
                _heatProgress = 0f;
            }

            SetLoopActive(true);
            _heatProgress += Time.deltaTime;
            _sparkAccum += Time.deltaTime;

            ControllerHand hand = iron.HoldingHand;
            if (hand != ControllerHand.None)
            {
                VRHaptics.Pulse(hand, 0.55f, 0.35f, 0.05f);
            }

            if (solderSparks != null && _sparkAccum >= 0.08f)
            {
                _sparkAccum = 0f;
                solderSparks.transform.position = padPos;
                solderSparks.Emit(2);
            }

            float pulse = 0.8f + 1.4f * Mathf.Clamp01(_heatProgress / Mathf.Max(0.05f, heatRequiredSeconds));
            ApplyPadRingColor(targetPad, HeatingPadColor, pulse);

            if (_heatProgress >= heatRequiredSeconds)
            {
                CompleteHeatOnPad(targetPad);
            }
        }

        public void Configure(
            string id,
            Transform pad0,
            Transform pad1,
            GameObject blob0,
            GameObject blob1,
            Renderer ring0,
            Renderer ring1,
            ParticleSystem sparks)
        {
            routerId = id;
            padPoints = new[] { pad0, pad1 };
            solderBlobs = new[] { blob0, blob1 };
            padRings = new[] { ring0, ring1 };
            solderSparks = sparks;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            RefreshBlobsAndRings();
        }

        public void ForceSetPadForTest(int padIndex)
        {
            if (padIndex < -1 || padIndex > 1) padIndex = -1;
            StopHeating();
            _activePadIndex = padIndex;
            RefreshBlobsAndRings();
            OnRouterChanged?.Invoke(this);
        }

        private void CompleteHeatOnPad(int padIndex)
        {
            StopHeating();
            _waitReleasePad = padIndex;

            if (_activePadIndex != padIndex)
            {
                // Snap blob to chosen pad and automatically clear opposite pad (anti-short)
                _activePadIndex = padIndex;
                ProceduralAudio.Instance.PlayClick();
                if (_iron != null && _iron.HoldingHand != ControllerHand.None)
                {
                    VRHaptics.Pulse(_iron.HoldingHand, 0.75f, 0.65f, 0.09f);
                }
            }
            else
            {
                // Heating already soldered pad desolders it back to -1
                _activePadIndex = -1;
                ProceduralAudio.Instance.PlayClick();
                if (_iron != null && _iron.HoldingHand != ControllerHand.None)
                {
                    VRHaptics.Pulse(_iron.HoldingHand, 0.45f, 0.35f, 0.06f);
                }
            }

            if (solderSparks != null)
            {
                Transform padT = GetPadTransform(padIndex);
                if (padT != null) solderSparks.transform.position = padT.position;
                solderSparks.Emit(10);
            }

            RefreshBlobsAndRings();
            OnRouterChanged?.Invoke(this);
        }

        private int FindTargetPad(VRSolderingIron iron)
        {
            // VR physical tip contact
            Vector3 tipPos = iron.TipWorldPosition;
            int bestPad = -1;
            float bestDist = ironContactRadius;
            for (int i = 0; i < 2; i++)
            {
                Transform pt = GetPadTransform(i);
                if (pt == null) continue;
                float d = Vector3.Distance(tipPos, pt.position);
                if (d <= bestDist)
                {
                    bestDist = d;
                    bestPad = i;
                }
            }
            if (bestPad >= 0) return bestPad;

            // PC fallback: aim at pad within pcInteractRadius and hold LMB or E
            if (!IsPcSolderHeld()) return -1;
            Camera cam = Camera.main;
            if (cam == null) return -1;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            float bestRayOffset = 0.22f;
            for (int i = 0; i < 2; i++)
            {
                Transform pt = GetPadTransform(i);
                if (pt == null) continue;
                float dist = Vector3.Distance(cam.transform.position, pt.position);
                if (dist > pcInteractRadius) continue;

                float proj = Vector3.Dot(pt.position - ray.origin, ray.direction);
                if (proj < 0f || proj > pcInteractRadius) continue;

                Vector3 closest = ray.origin + ray.direction * proj;
                float offset = Vector3.Distance(closest, pt.position);
                if (offset <= bestRayOffset)
                {
                    bestRayOffset = offset;
                    bestPad = i;
                }
            }
            return bestPad;
        }

        private VRSolderingIron GetSolderingIron()
        {
            if (_iron != null) return _iron;
            if (Time.time < _nextIronSearchTime) return null;
            _nextIronSearchTime = Time.time + 0.5f;
            _iron = FindFirstObjectByType<VRSolderingIron>();
            return _iron;
        }

        private Transform GetPadTransform(int idx)
        {
            if (padPoints == null || idx < 0 || idx >= padPoints.Length) return null;
            return padPoints[idx];
        }

        private void StopHeating()
        {
            _heatingPadIndex = -1;
            _heatProgress = 0f;
            _sparkAccum = 0f;
            SetLoopActive(false);
        }

        private void SetLoopActive(bool active)
        {
            if (_loopActive == active) return;
            _loopActive = active;
            if (active || ProceduralAudio.HasInstance)
            {
                ProceduralAudio.Instance.SetLoopingSound(active, false);
            }
        }

        private void RefreshBlobsAndRings()
        {
            for (int i = 0; i < 2; i++)
            {
                bool active = i == _activePadIndex;
                if (solderBlobs != null && i < solderBlobs.Length && solderBlobs[i] != null)
                {
                    solderBlobs[i].SetActive(active);
                }

                if (active)
                {
                    ApplyPadRingColor(i, ActivePadColor, 1.3f);
                }
                else
                {
                    ApplyPadRingColor(i, IdlePadColor, 0.55f);
                }
            }
        }

        private void ApplyPadRingColor(int idx, Color c, float emissionBoost)
        {
            if (padRings == null || idx < 0 || idx >= padRings.Length) return;
            Renderer r = padRings[idx];
            if (r == null) return;

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, c);
            _mpb.SetColor(ColorId, c);
            _mpb.SetColor(EmissionColorId, c * emissionBoost);
            r.SetPropertyBlock(_mpb);
        }

        private static bool IsPcSolderHeld()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Mouse.current != null &&
                UnityEngine.InputSystem.Mouse.current.leftButton.isPressed)
            {
                return true;
            }
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.isPressed)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetMouseButton(0) || Input.GetKey(KeyCode.E)) return true;
#endif
            return false;
        }
    }
}
