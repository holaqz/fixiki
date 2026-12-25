using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Exposed frayed cable hazard inside the PC case.
    /// Sparks intermittently while power is ON. Once power is cut, the player wraps
    /// it 3 full turns with VRTapeRollTool (orbiting the cable in VR or holding E / scrolling on PC).
    /// </summary>
    public class VRFrayedCableTask : MonoBehaviour
    {
        [Header("Cable & Visuals")]
        [SerializeField] private Transform cableCenter;
        [SerializeField] private GameObject[] bareCopperVisuals;
        [SerializeField] private Transform[] wrapBandVisuals;
        [SerializeField] private ParticleSystem liveSparks;
        [SerializeField] private Light sparkLight;
        [SerializeField] private LineRenderer wrapRibbonLine;
        [SerializeField] private VRTapeRollTool tapeTool;

        [Header("Wrap Tuning")]
        [SerializeField] private float vrWrapRadius = 0.52f;
        [SerializeField] private float pcWrapRadius = 2.8f;
        [SerializeField] private int requiredTurns = 3;
        [SerializeField] private float pcWrapDegPerSec = 486f; // 3 turns in ~2.2s
        [SerializeField] private float scrollWrapDegrees = 135f;

        private float _accumulatedDegrees;
        private float _lastAudioDegStep;
        private bool _hasPrevAngle;
        private float _prevOrbitAngle;
        private float _nextSparkTime;
        private float _sparkLightOffTime = -1f;
        private Vector3[] _bandBaseScales;
        private PCRepairGameManager _mgr;

        public bool IsRepaired { get; private set; }
        public Transform CableCenter => cableCenter != null ? cableCenter : transform;
        public bool CanBeSabotaged => (IsRepaired || _accumulatedDegrees >= 180f) && gameObject.activeInHierarchy;
        public float WrapProgress => Mathf.Clamp01(_accumulatedDegrees / Mathf.Max(1f, requiredTurns * 360f));
        public int WrappedBands
        {
            get
            {
                if (IsRepaired) return wrapBandVisuals != null ? wrapBandVisuals.Length : 3;
                float p = WrapProgress;
                int count = 0;
                if (p >= 0.33f) count++;
                if (p >= 0.66f) count++;
                if (p >= 1.0f) count++;
                return count;
            }
        }

        private void Awake()
        {
            CacheBandScales();
        }

        private void Start()
        {
            _mgr = PCRepairGameManager.Instance;
            _nextSparkTime = Time.time + Random.Range(0.9f, 2.0f);
            RefreshWrapVisuals();
            HideRibbon();
            if (sparkLight != null) sparkLight.enabled = false;
        }

        private void Update()
        {
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;

            if (sparkLight != null && sparkLight.enabled && Time.time >= _sparkLightOffTime)
            {
                sparkLight.enabled = false;
            }

            if (IsRepaired)
            {
                HideRibbon();
                return;
            }

            bool powerCut = _mgr != null && _mgr.IsPowerCut;
            if (!powerCut && Time.time >= _nextSparkTime)
            {
                _nextSparkTime = Time.time + Random.Range(1.3f, 2.5f);
                EmitSparkFlash(10, 4.5f, 0.09f);
            }

            if (tapeTool == null || !tapeTool.IsBeingHeld)
            {
                _hasPrevAngle = false;
                HideRibbon();
                return;
            }

            Vector3 center = cableCenter != null ? cableCenter.position : transform.position;
            Vector3 tapePos = tapeTool.TapeWorldPos;
            float distVr = Vector3.Distance(tapePos, center);
            bool inVrZone = distVr <= vrWrapRadius;

            bool pcLookingNear = false;
            bool pcInputActive = false;
            if (!inVrZone && Camera.main != null)
            {
                Vector3 toCable = center - Camera.main.transform.position;
                float distCam = toCable.magnitude;
                if (distCam <= pcWrapRadius && distCam > 0.01f)
                {
                    float dot = Vector3.Dot(Camera.main.transform.forward, toCable / distCam);
                    if (dot > 0.72f)
                    {
                        pcLookingNear = true;
                        pcInputActive = IsEHeld() || Mathf.Abs(ReadMouseScrollSign()) > 0.01f;
                    }
                }
            }

            if (!inVrZone && !pcInputActive)
            {
                _hasPrevAngle = false;
                HideRibbon();
                return;
            }

            if (!powerCut && _mgr != null)
            {
                _hasPrevAngle = false;
                HideRibbon();
                EmitSparkFlash(22, 8.0f, 0.16f);
                _mgr.BlockIfLivePower(tapeTool.Grabbable, center);
                return;
            }

            if (inVrZone)
            {
                Vector3 rel = tapePos - center;
                Vector3 upAxis = cableCenter != null ? cableCenter.up : Vector3.up;
                Vector3 fwdAxis = cableCenter != null ? cableCenter.forward : Vector3.forward;
                float y = Vector3.Dot(rel, upAxis);
                float z = Vector3.Dot(rel, fwdAxis);

                if (y * y + z * z > 0.0004f)
                {
                    float angle = Mathf.Atan2(y, z) * Mathf.Rad2Deg;
                    if (_hasPrevAngle)
                    {
                        float dAngle = Mathf.Abs(Mathf.DeltaAngle(_prevOrbitAngle, angle));
                        if (dAngle >= 2.0f && dAngle <= 90.0f)
                        {
                            AdvanceWrapDegrees(dAngle, VRHaptics.GetHoldingHand(tapeTool.Grabbable));
                            _prevOrbitAngle = angle;
                        }
                        else if (dAngle > 90.0f)
                        {
                            _prevOrbitAngle = angle;
                        }
                    }
                    else
                    {
                        _prevOrbitAngle = angle;
                        _hasPrevAngle = true;
                    }
                }

                DrawRibbon(center, tapePos);
            }
            else if (pcLookingNear && pcInputActive)
            {
                _hasPrevAngle = false;
                float dDeg = 0f;
                if (IsEHeld()) dDeg += pcWrapDegPerSec * Time.deltaTime;
                if (Mathf.Abs(ReadMouseScrollSign()) > 0.01f) dDeg += scrollWrapDegrees;

                if (dDeg > 0f)
                {
                    AdvanceWrapDegrees(dDeg, VRHaptics.GetHoldingHand(tapeTool.Grabbable));
                }

                float orbitRad = (_accumulatedDegrees) * Mathf.Deg2Rad;
                Vector3 upAxis = cableCenter != null ? cableCenter.up : Vector3.up;
                Vector3 fwdAxis = cableCenter != null ? cableCenter.forward : Vector3.forward;
                Vector3 rightAxis = cableCenter != null ? cableCenter.right : Vector3.right;
                float xOff = Mathf.Lerp(-0.28f, 0.28f, WrapProgress);
                Vector3 orbPos = center + rightAxis * xOff + (fwdAxis * Mathf.Cos(orbitRad) + upAxis * Mathf.Sin(orbitRad)) * 0.26f;
                DrawRibbon(center + rightAxis * xOff, orbPos);
            }
        }

        public void Configure(
            Transform center,
            GameObject[] bareCopper,
            Transform[] bands,
            ParticleSystem sparks,
            Light sLight,
            LineRenderer ribbon,
            VRTapeRollTool tool)
        {
            cableCenter = center;
            bareCopperVisuals = bareCopper;
            wrapBandVisuals = bands;
            liveSparks = sparks;
            sparkLight = sLight;
            wrapRibbonLine = ribbon;
            tapeTool = tool;
            CacheBandScales();
            RefreshWrapVisuals();
        }

        public void EmitShortCircuitBurst()
        {
            EmitSparkFlash(28, 9.5f, 0.20f);
            ProceduralAudio.Instance.PlayElectricShock();
        }

        public bool AdvanceWrapForTest(float degrees)
        {
            if (IsRepaired) return true;
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            if (_mgr != null && !_mgr.IsPowerCut)
            {
                Vector3 center = cableCenter != null ? cableCenter.position : transform.position;
                EmitSparkFlash(18, 7.0f, 0.14f);
                _mgr.BlockIfLivePower(tapeTool != null ? tapeTool.Grabbable : null, center);
                return false;
            }

            AdvanceWrapDegrees(degrees, ControllerHand.None);
            return true;
        }

        public bool SabotageStripTape()
        {
            if (!CanBeSabotaged) return false;
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            IsRepaired = false;
            _accumulatedDegrees = 0f;
            _lastAudioDegStep = 0f;
            _hasPrevAngle = false;
            HideRibbon();
            RefreshWrapVisuals();
            if (_mgr == null || !_mgr.IsPowerCut)
            {
                EmitSparkFlash(18, 6.5f, 0.16f);
            }
            _mgr?.NotifyRepairProgress("Саботажник сорвал изоленту с провода!", true);
            return true;
        }

        public bool ForceCompleteForTest()
        {
            return AdvanceWrapForTest(requiredTurns * 360f + 1f) && IsRepaired;
        }

        private void AdvanceWrapDegrees(float dDeg, ControllerHand hand)
        {
            if (IsRepaired || dDeg <= 0f) return;

            _accumulatedDegrees = Mathf.Min(_accumulatedDegrees + dDeg, requiredTurns * 360f);

            if (_accumulatedDegrees - _lastAudioDegStep >= 45f)
            {
                _lastAudioDegStep = _accumulatedDegrees;
                ProceduralAudio.Instance.PlayTapeWrap();
                if (hand != ControllerHand.None)
                {
                    VRHaptics.Pulse(hand, 0.28f, 0.22f, 0.035f);
                }
            }

            RefreshWrapVisuals();

            if (_accumulatedDegrees >= requiredTurns * 360f - 0.5f)
            {
                CompleteRepair(hand);
            }
        }

        private void CompleteRepair(ControllerHand hand)
        {
            IsRepaired = true;
            _accumulatedDegrees = requiredTurns * 360f;
            HideRibbon();
            if (sparkLight != null) sparkLight.enabled = false;
            if (liveSparks != null) liveSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            RefreshWrapVisuals();

            ProceduralAudio.Instance.PlayClick();
            if (hand != ControllerHand.None)
            {
                VRHaptics.Pulse(hand, 0.65f, 0.55f, 0.12f);
            }
            else
            {
                VRHaptics.PulseBoth(0.6f, 0.5f, 0.12f);
            }

            PCRepairGameManager.Instance?.NotifyRepairProgress("Провод заизолирован ✓");
        }

        private void RefreshWrapVisuals()
        {
            if (bareCopperVisuals != null)
            {
                for (int i = 0; i < bareCopperVisuals.Length; i++)
                {
                    if (bareCopperVisuals[i] != null)
                    {
                        bareCopperVisuals[i].SetActive(!IsRepaired);
                    }
                }
            }

            if (wrapBandVisuals != null)
            {
                float progress = WrapProgress;
                float step = 1f / Mathf.Max(1, wrapBandVisuals.Length);
                for (int i = 0; i < wrapBandVisuals.Length; i++)
                {
                    Transform b = wrapBandVisuals[i];
                    if (b == null) continue;
                    float segStart = i * step;
                    float segT = IsRepaired ? 1f : Mathf.Clamp01((progress - segStart) / step);
                    bool show = segT > 0.02f;
                    b.gameObject.SetActive(show);
                    if (show && _bandBaseScales != null && i < _bandBaseScales.Length)
                    {
                        Vector3 baseS = _bandBaseScales[i];
                        float radialScale = Mathf.Lerp(0.75f, 1.0f, segT);
                        b.localScale = new Vector3(baseS.x * radialScale, baseS.y * Mathf.Lerp(0.35f, 1.0f, segT), baseS.z * radialScale);
                    }
                }
            }
        }

        private void CacheBandScales()
        {
            if (wrapBandVisuals == null)
            {
                _bandBaseScales = new Vector3[0];
                return;
            }
            _bandBaseScales = new Vector3[wrapBandVisuals.Length];
            for (int i = 0; i < wrapBandVisuals.Length; i++)
            {
                _bandBaseScales[i] = wrapBandVisuals[i] != null ? wrapBandVisuals[i].localScale : Vector3.one;
            }
        }

        private void EmitSparkFlash(int count, float intensity, float duration)
        {
            if (liveSparks != null)
            {
                liveSparks.Emit(count);
            }
            if (sparkLight != null)
            {
                sparkLight.enabled = true;
                sparkLight.intensity = intensity;
                _sparkLightOffTime = Time.time + duration;
            }
        }

        private void DrawRibbon(Vector3 start, Vector3 end)
        {
            if (wrapRibbonLine == null) return;
            wrapRibbonLine.enabled = true;
            wrapRibbonLine.SetPosition(0, start);
            wrapRibbonLine.SetPosition(1, end);
        }

        private void HideRibbon()
        {
            if (wrapRibbonLine != null && wrapRibbonLine.enabled)
            {
                wrapRibbonLine.enabled = false;
            }
        }

        private static bool IsEHeld()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.isPressed)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.E)) return true;
#endif
            return false;
        }

        private static float ReadMouseScrollSign()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Mouse.current != null)
            {
                float y = UnityEngine.InputSystem.Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(y) > 0.01f) return Mathf.Sign(y);
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            float legacyY = Input.mouseScrollDelta.y;
            if (Mathf.Abs(legacyY) > 0.01f) return Mathf.Sign(legacyY);
#endif
            return 0f;
        }
    }
}
