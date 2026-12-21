using System.Collections;
using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    public enum CircuitOutcome
    {
        DeadEndTop = 0,
        DeadEndMid = 1,
        ResetNode = 2,
        LockNode = 3
    }

    /// <summary>
    /// Wall-mounted 5-switch railway-turnout circuit puzzle inside the PSU enclosure.
    /// Graph (from reference):
    /// - C1: Up -> C2, Down -> C3
    /// - C2: Up -> X(top), Down -> C4
    /// - C3: Up -> C4, Down -> Сброс (resets all switches)
    /// - C4: Up -> C5, Down -> X(mid)
    /// - C5: Up -> Замок (unlocks PSU_Star_Chest), Down -> X(mid)
    /// Linked mechanical rods: C1 <-> C4 and C2 <-> C3.
    /// </summary>
    public class VRCircuitSwitchPuzzle : MonoBehaviour
    {
        [Header("Switch Pivots (C1..C5)")]
        [SerializeField] private Transform[] switchLevers = new Transform[5];
        [SerializeField] private Renderer[] switchRingRenderers = new Renderer[5];
        [SerializeField] private Text[] switchStateLabels = new Text[5];

        [Header("Pipe Path Segment Renderers")]
        [SerializeField] private Renderer pipeTokToC1;
        [SerializeField] private Renderer pipeC1UpToC2;
        [SerializeField] private Renderer pipeC1DownToC3;
        [SerializeField] private Renderer pipeC2UpToXTop;
        [SerializeField] private Renderer pipeC2DownToC4;
        [SerializeField] private Renderer pipeC3UpToC4;
        [SerializeField] private Renderer pipeC3DownToReset;
        [SerializeField] private Renderer pipeC4UpToC5;
        [SerializeField] private Renderer pipeC4DownToXMid;
        [SerializeField] private Renderer pipeC5UpToLock;
        [SerializeField] private Renderer pipeC5DownToXMid;

        [Header("Waypoints & Pulse")]
        [SerializeField] private Transform nodeTok;
        [SerializeField] private Transform[] switchNodes = new Transform[5];
        [SerializeField] private Transform nodeXTop;
        [SerializeField] private Transform nodeXMid;
        [SerializeField] private Transform nodeReset;
        [SerializeField] private Transform nodeLock;
        [SerializeField] private Transform pulseOrb;
        [SerializeField] private Transform pulseButtonCap;
        [SerializeField] private ParticleSystem failSparks;

        [Header("Reward Chest (PSU_Star_Chest)")]
        [SerializeField] private Transform chestLidPivot;
        [SerializeField] private Vector3 chestOpenEulerOffset = new Vector3(-105f, 0f, 0f);
        [SerializeField] private Collider chestBlockerCollider;
        [SerializeField] private Grabbable[] unlockOnSolve;
        [SerializeField] private Renderer lockLedRenderer;
        [SerializeField] private Text statusText;

        [Header("Colors")]
        [SerializeField] private Color idlePipeColor = new Color(0.20f, 0.25f, 0.32f);
        [SerializeField] private Color activePathColor = new Color(0.95f, 0.65f, 0.12f);
        [SerializeField] private Color lockSuccessColor = new Color(0.15f, 0.92f, 0.45f);
        [SerializeField] private Color failErrorColor = new Color(0.95f, 0.20f, 0.16f);

        [Header("Settings")]
        [SerializeField] private float pcInteractDistance = 5.5f;

        // false = Up (upper branch), true = Down (lower branch)
        private readonly bool[] _isDown = new bool[5];
        private readonly bool[] _initialStates = new bool[] { true, false, false, true, true };
        private Quaternion _chestClosedRot;
        private Quaternion _chestOpenRot;
        private Coroutine _pulseRoutine;
        private Coroutine _chestRoutine;
        private Coroutine _buttonAnimRoutine;
        private Vector3 _buttonBaseLocalPos;
        private bool _hasButtonBase;
        private bool _isPulsing;
        private VRPomogator _pomogator;

        public bool IsSolved { get; private set; }
        public bool IsSwitchDown(int index) => index >= 0 && index < 5 && _isDown[index];
        public Transform ChestLidPivot => chestLidPivot;
        public Vector3 ChestOpenEulerOffset => chestOpenEulerOffset;
        public Collider ChestBlockerCollider => chestBlockerCollider;
        public Grabbable[] UnlockOnSolve => unlockOnSolve;
        public Renderer LockLedRenderer => lockLedRenderer;

        private void Awake()
        {
            if (!enabled || !gameObject.activeInHierarchy) return;
            if (chestLidPivot != null)
            {
                _chestClosedRot = chestLidPivot.localRotation;
                _chestOpenRot = _chestClosedRot * Quaternion.Euler(chestOpenEulerOffset);
            }
            if (pulseButtonCap != null)
            {
                _buttonBaseLocalPos = pulseButtonCap.localPosition;
                _hasButtonBase = true;
            }
            LockRewards(true);
            ResetToInitialState(false);
        }

        public void SetPulseButtonCap(Transform cap)
        {
            pulseButtonCap = cap;
            if (pulseButtonCap != null)
            {
                _buttonBaseLocalPos = pulseButtonCap.localPosition;
                _hasButtonBase = true;
            }
        }

        private void Start()
        {
            RefreshVisuals();
        }

        private void OnDisable()
        {
            if (_pulseRoutine != null)
            {
                StopCoroutine(_pulseRoutine);
                _pulseRoutine = null;
            }
            if (_buttonAnimRoutine != null)
            {
                StopCoroutine(_buttonAnimRoutine);
                _buttonAnimRoutine = null;
            }
            _isPulsing = false;
            if (pulseOrb != null) pulseOrb.gameObject.SetActive(false);
            if (_hasButtonBase && pulseButtonCap != null)
            {
                pulseButtonCap.localPosition = _buttonBaseLocalPos;
            }
        }

        private void Update()
        {
            HandlePcInput();
            AnimateSwitchLevers();
        }

        public void Configure(
            Transform[] levers,
            Renderer[] rings,
            Text[] labels,
            Renderer tokC1,
            Renderer c1C2,
            Renderer c1C3,
            Renderer c2X,
            Renderer c2C4,
            Renderer c3C4,
            Renderer c3Reset,
            Renderer c4C5,
            Renderer c4X,
            Renderer c5Lock,
            Renderer c5X,
            Transform tTok,
            Transform[] swNodes,
            Transform tXTop,
            Transform tXMid,
            Transform tReset,
            Transform tLock,
            Transform orb,
            ParticleSystem sparks,
            Transform lidPivot,
            Vector3 openEuler,
            Collider blocker,
            Grabbable[] unlockables,
            Renderer ledRend,
            Text status)
        {
            switchLevers = levers;
            switchRingRenderers = rings;
            switchStateLabels = labels;
            pipeTokToC1 = tokC1;
            pipeC1UpToC2 = c1C2;
            pipeC1DownToC3 = c1C3;
            pipeC2UpToXTop = c2X;
            pipeC2DownToC4 = c2C4;
            pipeC3UpToC4 = c3C4;
            pipeC3DownToReset = c3Reset;
            pipeC4UpToC5 = c4C5;
            pipeC4DownToXMid = c4X;
            pipeC5UpToLock = c5Lock;
            pipeC5DownToXMid = c5X;
            nodeTok = tTok;
            switchNodes = swNodes;
            nodeXTop = tXTop;
            nodeXMid = tXMid;
            nodeReset = tReset;
            nodeLock = tLock;
            pulseOrb = orb;
            failSparks = sparks;
            chestLidPivot = lidPivot;
            chestOpenEulerOffset = openEuler;
            chestBlockerCollider = blocker;
            unlockOnSolve = unlockables;
            lockLedRenderer = ledRend;
            statusText = status;

            if (chestLidPivot != null)
            {
                _chestClosedRot = chestLidPivot.localRotation;
                _chestOpenRot = _chestClosedRot * Quaternion.Euler(chestOpenEulerOffset);
            }
            LockRewards(!IsSolved);
            ResetToInitialState(false);
        }

        public void ToggleSwitch(int index)
        {
            if (index < 0 || index >= 5 || _isPulsing || IsSolved) return;

            _isDown[index] = !_isDown[index];

            // Linked mechanical rods: C1(0) <-> C4(3) and C2(1) <-> C3(2)
            if (index == 0) _isDown[3] = !_isDown[3];
            else if (index == 3) _isDown[0] = !_isDown[0];
            else if (index == 1) _isDown[2] = !_isDown[2];
            else if (index == 2) _isDown[1] = !_isDown[1];

            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.35f, 0.3f, 0.05f);
            RefreshVisuals();
        }

        public void TriggerCurrentPulse()
        {
            if (_isPulsing || IsSolved) return;
            if (pulseButtonCap != null)
            {
                if (_buttonAnimRoutine != null) StopCoroutine(_buttonAnimRoutine);
                _buttonAnimRoutine = StartCoroutine(AnimateButtonPressRoutine());
            }
            if (_pulseRoutine != null) StopCoroutine(_pulseRoutine);
            _pulseRoutine = StartCoroutine(RunPulseRoutine());
        }

        private IEnumerator AnimateButtonPressRoutine()
        {
            if (!_hasButtonBase)
            {
                _buttonBaseLocalPos = pulseButtonCap.localPosition;
                _hasButtonBase = true;
            }

            Vector3 pressedPos = _buttonBaseLocalPos + new Vector3(0f, 0f, 0.065f);
            float t = 0f;
            while (t < 0.08f)
            {
                t += Time.deltaTime;
                pulseButtonCap.localPosition = Vector3.Lerp(_buttonBaseLocalPos, pressedPos, t / 0.08f);
                yield return null;
            }
            t = 0f;
            while (t < 0.14f)
            {
                t += Time.deltaTime;
                pulseButtonCap.localPosition = Vector3.Lerp(pressedPos, _buttonBaseLocalPos, t / 0.14f);
                yield return null;
            }
            pulseButtonCap.localPosition = _buttonBaseLocalPos;
            _buttonAnimRoutine = null;
        }

        public void ToggleSwitchForTest(int index)
        {
            ToggleSwitch(index);
        }

        public CircuitOutcome TriggerPulseInstantForTest()
        {
            CircuitOutcome outcome = EvaluatePath(out Transform[] _, out Renderer[] _);
            ApplyOutcome(outcome);
            return outcome;
        }

        public CircuitOutcome GetActiveOutcome()
        {
            return EvaluatePath(out Transform[] _, out Renderer[] _);
        }

        public void ResetToInitialState(bool playAudio = true)
        {
            for (int i = 0; i < 5; i++)
            {
                _isDown[i] = _initialStates[i];
            }
            if (pulseOrb != null) pulseOrb.gameObject.SetActive(false);
            if (playAudio)
            {
                ProceduralAudio.Instance.PlayClick();
                VRHaptics.PulseBoth(0.45f, 0.4f, 0.08f);
            }
            RefreshVisuals();
            if (statusText != null && !IsSolved)
            {
                statusText.text = playAudio
                    ? "СБРОС СХЕМЫ!\nВсе стрелки возвращены"
                    : "ЦЕПЬ ГОТОВА\nПоверни стрелки C1..C5 и нажми ТОК";
            }
        }

        private CircuitOutcome EvaluatePath(out Transform[] waypoints, out Renderer[] pipes)
        {
            // Node 0: Tok -> C1 (0)
            Transform t0 = nodeTok != null ? nodeTok : transform;
            Transform c1 = GetSwitchNode(0);

            if (!_isDown[0])
            {
                // C1 Up -> C2 (1)
                Transform c2 = GetSwitchNode(1);
                if (!_isDown[1])
                {
                    // C2 Up -> X top
                    Transform xTop = nodeXTop != null ? nodeXTop : c2;
                    waypoints = new[] { t0, c1, c2, xTop };
                    pipes = new[] { pipeTokToC1, pipeC1UpToC2, pipeC2UpToXTop };
                    return CircuitOutcome.DeadEndTop;
                }
                else
                {
                    // C2 Down -> C4 (3)
                    Transform c4 = GetSwitchNode(3);
                    return EvaluateFromC4(new[] { t0, c1, c2, c4 },
                        new[] { pipeTokToC1, pipeC1UpToC2, pipeC2DownToC4 }, out waypoints, out pipes);
                }
            }
            else
            {
                // C1 Down -> C3 (2)
                Transform c3 = GetSwitchNode(2);
                if (!_isDown[2])
                {
                    // C3 Up -> C4 (3)
                    Transform c4 = GetSwitchNode(3);
                    return EvaluateFromC4(new[] { t0, c1, c3, c4 },
                        new[] { pipeTokToC1, pipeC1DownToC3, pipeC3UpToC4 }, out waypoints, out pipes);
                }
                else
                {
                    // C3 Down -> Reset
                    Transform rst = nodeReset != null ? nodeReset : c3;
                    waypoints = new[] { t0, c1, c3, rst };
                    pipes = new[] { pipeTokToC1, pipeC1DownToC3, pipeC3DownToReset };
                    return CircuitOutcome.ResetNode;
                }
            }
        }

        private CircuitOutcome EvaluateFromC4(
            Transform[] prefixNodes,
            Renderer[] prefixPipes,
            out Transform[] waypoints,
            out Renderer[] pipes)
        {
            if (_isDown[3])
            {
                // C4 Down -> X mid
                Transform xMid = nodeXMid != null ? nodeXMid : prefixNodes[prefixNodes.Length - 1];
                waypoints = AppendNode(prefixNodes, xMid);
                pipes = AppendPipe(prefixPipes, pipeC4DownToXMid);
                return CircuitOutcome.DeadEndMid;
            }

            // C4 Up -> C5 (4)
            Transform c5 = GetSwitchNode(4);
            Transform[] withC5 = AppendNode(prefixNodes, c5);
            Renderer[] pipesToC5 = AppendPipe(prefixPipes, pipeC4UpToC5);

            if (!_isDown[4])
            {
                // C5 Up -> Lock (Замок)
                Transform lck = nodeLock != null ? nodeLock : c5;
                waypoints = AppendNode(withC5, lck);
                pipes = AppendPipe(pipesToC5, pipeC5UpToLock);
                return CircuitOutcome.LockNode;
            }
            else
            {
                // C5 Down -> X mid
                Transform xMid = nodeXMid != null ? nodeXMid : c5;
                waypoints = AppendNode(withC5, xMid);
                pipes = AppendPipe(pipesToC5, pipeC5DownToXMid);
                return CircuitOutcome.DeadEndMid;
            }
        }

        private IEnumerator RunPulseRoutine()
        {
            _isPulsing = true;
            ProceduralAudio.Instance.PlayClick();
            SetAllPipesColor(idlePipeColor);
            CircuitOutcome outcome = EvaluatePath(out Transform[] waypoints, out Renderer[] pipes);

            if (waypoints != null && waypoints.Length > 1)
            {
                if (pulseOrb != null) pulseOrb.gameObject.SetActive(true);
                for (int seg = 0; seg < waypoints.Length - 1; seg++)
                {
                    if (pipes != null && seg < pipes.Length)
                    {
                        SetRendererColor(pipes[seg], activePathColor, 1.5f);
                    }
                    Transform a = waypoints[seg];
                    Transform b = waypoints[seg + 1];
                    if (a == null || b == null) continue;
                    float t = 0f;
                    const float segDur = 0.18f;
                    while (t < segDur)
                    {
                        t += Time.deltaTime;
                        if (pulseOrb != null)
                        {
                            pulseOrb.position = Vector3.Lerp(a.position, b.position, Mathf.Clamp01(t / segDur));
                        }
                        yield return null;
                    }
                }
                if (pulseOrb != null) pulseOrb.gameObject.SetActive(false);
            }

            if (outcome != CircuitOutcome.LockNode)
            {
                if (outcome == CircuitOutcome.DeadEndTop || outcome == CircuitOutcome.DeadEndMid)
                {
                    ApplyOutcome(outcome, refreshNow: false);
                    yield return new WaitForSeconds(0.45f);
                    RefreshVisuals();
                }
                else
                {
                    yield return new WaitForSeconds(0.35f);
                    ApplyOutcome(outcome, refreshNow: true);
                }
            }
            else
            {
                ApplyOutcome(outcome, refreshNow: true);
            }

            _isPulsing = false;
            _pulseRoutine = null;
        }

        private void ApplyOutcome(CircuitOutcome outcome, bool refreshNow = true)
        {
            switch (outcome)
            {
                case CircuitOutcome.LockNode:
                    SolveAndOpenChest();
                    break;
                case CircuitOutcome.ResetNode:
                    ResetToInitialState(true);
                    PCRepairGameManager.Instance?.NotifyRepairProgress("Цепь БП: сработал сброс схемы!", true);
                    break;
                case CircuitOutcome.DeadEndTop:
                case CircuitOutcome.DeadEndMid:
                    ProceduralAudio.Instance.PlayElectricShock();
                    VRHaptics.PulseBoth(0.6f, 0.5f, 0.15f);
                    if (failSparks != null)
                    {
                        Transform endT = outcome == CircuitOutcome.DeadEndTop ? nodeXTop : nodeXMid;
                        if (endT != null) failSparks.transform.position = endT.position;
                        failSparks.Emit(18);
                    }
                    if (statusText != null)
                    {
                        statusText.text = "ТУПИК (X)!\nТок не дошёл до замка — измени стрелки";
                    }
                    PCRepairGameManager.Instance?.NotifyRepairProgress("Цепь БП: тупик (X)!", true);
                    break;
            }
            if (refreshNow) RefreshVisuals();
        }

        private void SolveAndOpenChest()
        {
            if (IsSolved) return;
            IsSolved = true;
            if (chestBlockerCollider != null) chestBlockerCollider.enabled = false;
            LockRewards(false);

            ProceduralAudio.Instance.PlaySuccess();
            VRHaptics.PulseBoth(0.85f, 0.7f, 0.18f);

            if (statusText != null)
            {
                statusText.text = "ЗАМОК ОТКРЫТ ✓\nВозьми отвёртку-звёздочку (★) из сундука!";
            }

            PCRepairGameManager.Instance?.NotifyRepairProgress("Цепь БП замкнута! Сундук со звёздочкой (★) открыт ✓");

            if (chestLidPivot != null)
            {
                if (_chestRoutine != null) StopCoroutine(_chestRoutine);
                _chestRoutine = StartCoroutine(OpenChestRoutine());
            }
        }

        private IEnumerator OpenChestRoutine()
        {
            Quaternion start = chestLidPivot.localRotation;
            float elapsed = 0f;
            const float dur = 0.6f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, elapsed / dur);
                chestLidPivot.localRotation = Quaternion.Slerp(start, _chestOpenRot, t);
                yield return null;
            }
            chestLidPivot.localRotation = _chestOpenRot;
            _chestRoutine = null;
        }

        private void LockRewards(bool locked)
        {
            if (unlockOnSolve == null) return;
            for (int i = 0; i < unlockOnSolve.Length; i++)
            {
                Grabbable g = unlockOnSolve[i];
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

        private void AnimateSwitchLevers()
        {
            if (switchLevers == null) return;
            for (int i = 0; i < 5 && i < switchLevers.Length; i++)
            {
                Transform lever = switchLevers[i];
                if (lever == null) continue;
                // Board faces local +Z or rotated -X: rotate lever needle around local Z
                float targetZ = _isDown[i] ? -28f : 28f;
                Quaternion targetRot = Quaternion.Euler(0f, 0f, targetZ);
                lever.localRotation = Quaternion.Slerp(lever.localRotation, targetRot, Time.deltaTime * 14f);
            }
        }

        private void RefreshVisuals()
        {
            SetAllPipesColor(idlePipeColor);

            if (IsSolved)
            {
                EvaluatePath(out Transform[] _, out Renderer[] activePipes);
                if (activePipes != null)
                {
                    for (int i = 0; i < activePipes.Length; i++)
                    {
                        SetRendererColor(activePipes[i], lockSuccessColor, 1.8f);
                    }
                }
            }

            if (switchRingRenderers != null)
            {
                for (int i = 0; i < 5 && i < switchRingRenderers.Length; i++)
                {
                    Color ringCol = IsSolved ? lockSuccessColor : new Color(0.95f, 0.72f, 0.20f);
                    SetRendererColor(switchRingRenderers[i], ringCol, 0.7f);
                }
            }

            if (switchStateLabels != null)
            {
                for (int i = 0; i < 5 && i < switchStateLabels.Length; i++)
                {
                    if (switchStateLabels[i] != null)
                    {
                        string arrow = _isDown[i] ? "↓ ВНИЗ" : "↑ ВВЕРХ";
                        switchStateLabels[i].text = $"C{i + 1}\n{arrow}";
                    }
                }
            }

            if (lockLedRenderer != null)
            {
                Color lockCol = IsSolved ? lockSuccessColor : new Color(0.14f, 0.72f, 0.34f);
                SetRendererColor(lockLedRenderer, lockCol, IsSolved ? 2.0f : 0.75f);
            }
        }

        private void SetAllPipesColor(Color col)
        {
            SetRendererColor(pipeTokToC1, col, 0f);
            SetRendererColor(pipeC1UpToC2, col, 0f);
            SetRendererColor(pipeC1DownToC3, col, 0f);
            SetRendererColor(pipeC2UpToXTop, col, 0f);
            SetRendererColor(pipeC2DownToC4, col, 0f);
            SetRendererColor(pipeC3UpToC4, col, 0f);
            SetRendererColor(pipeC3DownToReset, col, 0f);
            SetRendererColor(pipeC4UpToC5, col, 0f);
            SetRendererColor(pipeC4DownToXMid, col, 0f);
            SetRendererColor(pipeC5UpToLock, col, 0f);
            SetRendererColor(pipeC5DownToXMid, col, 0f);
        }

        private static void SetRendererColor(Renderer r, Color c, float emissionBoost)
        {
            if (r == null) return;
            Material m = Application.isPlaying ? r.material : r.sharedMaterial;
            if (m == null) return;
            m.color = c;
            if (emissionBoost > 0.01f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * emissionBoost);
            }
            else
            {
                m.SetColor("_EmissionColor", Color.black);
            }
        }

        private void HandlePcInput()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            if (Vector3.Distance(cam.transform.position, transform.position) > pcInteractDistance + 2.5f) return;

            bool interactPressed = WasInteractPressed();
            if (interactPressed)
            {
                Ray ray = new Ray(cam.transform.position, cam.transform.forward);
                RaycastHit[] hits = Physics.RaycastAll(ray, pcInteractDistance, ~0, QueryTriggerInteraction.Collide);
                if (hits != null && hits.Length > 0)
                {
                    VRCircuitSwitchHitbox bestHitbox = null;
                    float bestDist = float.MaxValue;
                    for (int i = 0; i < hits.Length; i++)
                    {
                        var hitbox = hits[i].collider.GetComponent<VRCircuitSwitchHitbox>();
                        if (hitbox != null && hitbox.OwnerPuzzle == this && hits[i].distance < bestDist)
                        {
                            bestDist = hits[i].distance;
                            bestHitbox = hitbox;
                        }
                    }
                    if (bestHitbox != null)
                    {
                        bestHitbox.Activate();
                        return;
                    }
                }
            }

            // Number shortcuts 1..5 for switches & T for Ток pulse on PC when looking near board
            if (_pomogator == null) _pomogator = FindFirstObjectByType<VRPomogator>();
            if (_pomogator != null && _pomogator.IsMenuOpen) return;

            if (WasDigitPressed(0)) ToggleSwitch(0);
            else if (WasDigitPressed(1)) ToggleSwitch(1);
            else if (WasDigitPressed(2)) ToggleSwitch(2);
            else if (WasDigitPressed(3)) ToggleSwitch(3);
            else if (WasDigitPressed(4)) ToggleSwitch(4);
            else if (WasPulseKeyPressed()) TriggerCurrentPulse();
        }

        private Transform GetSwitchNode(int idx)
        {
            if (switchNodes != null && idx >= 0 && idx < switchNodes.Length && switchNodes[idx] != null)
            {
                return switchNodes[idx];
            }
            return transform;
        }

        private static Transform[] AppendNode(Transform[] arr, Transform extra)
        {
            Transform[] res = new Transform[arr.Length + 1];
            for (int i = 0; i < arr.Length; i++) res[i] = arr[i];
            res[arr.Length] = extra;
            return res;
        }

        private static Renderer[] AppendPipe(Renderer[] arr, Renderer extra)
        {
            Renderer[] res = new Renderer[arr.Length + 1];
            for (int i = 0; i < arr.Length; i++) res[i] = arr[i];
            res[arr.Length] = extra;
            return res;
        }

        private static bool WasInteractPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
            {
                return true;
            }
            if (UnityEngine.InputSystem.Mouse.current != null &&
                UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E) || Input.GetMouseButtonDown(0)) return true;
#endif
            return false;
        }

        private static bool WasPulseKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.tKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.T)) return true;
#endif
            return false;
        }

        private static bool WasDigitPressed(int idx)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null)
            {
                if (idx == 0 && kb.digit1Key.wasPressedThisFrame) return true;
                if (idx == 1 && kb.digit2Key.wasPressedThisFrame) return true;
                if (idx == 2 && kb.digit3Key.wasPressedThisFrame) return true;
                if (idx == 3 && kb.digit4Key.wasPressedThisFrame) return true;
                if (idx == 4 && kb.digit5Key.wasPressedThisFrame) return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Alpha1 + idx)) return true;
#endif
            return false;
        }
    }
}
