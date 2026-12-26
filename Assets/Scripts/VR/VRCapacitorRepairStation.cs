using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Bridges FixableCapacitor state transitions to BNG VR interactions:
    /// - Persistent broken capacitor pull-out (stays physically in the world when dropped/thrown).
    /// - Precision manual placement of VR_Spare_Capacitor with position/tilt/lead-yaw tolerance.
    /// - In-slot rotation and pull-out removal while unsoldered (NewPlaced).
    /// - Fresh blown-cap spawning on reversed-polarity blowout without deleting previously extracted caps.
    /// </summary>
    [RequireComponent(typeof(FixableCapacitor))]
    public class VRCapacitorRepairStation : MonoBehaviour
    {
        [Header("VR Components")]
        [SerializeField] private FixableCapacitor capacitor;
        [SerializeField] private Grabbable brokenCapGrabbable;
        [SerializeField] private SnapZone newCapSnapZone;
        [SerializeField] private Grabbable newCapGrabbable;
        [SerializeField] private GameObject emptySocketHologram;
        [SerializeField] private GameObject solderZoneIndicator;
        [SerializeField] private GameObject[] solderZoneIndicators;

        [Header("Extraction Settings")]
        [SerializeField] private float pullOutDistance = 0.22f;
        [SerializeField] private float unsolderedPullOutDistance = 0.24f;

        [Header("Manual Placement Tolerance")]
        [SerializeField] private float placementRadiusXZ = 0.42f;
        [SerializeField] private float placementToleranceY = 0.55f;
        [SerializeField] private float maxTiltDegrees = 36f;
        [SerializeField] private float maxLeadYawErrorDeg = 32f;

        private Vector3 _brokenStartLocalPos;
        private Vector3 _brokenStartWorldPos;
        private bool _brokenStartCaptured;
        private Vector3 _spareOriginPos;
        private Quaternion _spareOriginRot;
        private Transform _spareOriginParent;
        private bool _spareOriginCaptured;
        private GameObject _blownCapTemplate;
        private bool _wasHoldingSpare;
        private bool _wasPlacementValid;
        private bool _blowoutRespawnHandled;
        private float _lastRotateTime = -10f;
        private Renderer _hologramRenderer;
        private Material _hologramMat;
        private bool _hasHologramBaseColor;
        private bool _hologramColorInitialized;
        private Color _lastHologramColor;
        private PCRepairGameManager _mgr;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public FixableCapacitor Capacitor => capacitor;
        public Grabbable BrokenCapGrabbable => brokenCapGrabbable;
        public Grabbable NewCapGrabbable => newCapGrabbable;

        public void SetSpareOrigin(Vector3 worldPos, Quaternion worldRot, Transform parent)
        {
            _spareOriginPos = worldPos;
            _spareOriginRot = worldRot;
            _spareOriginParent = parent;
            _spareOriginCaptured = true;
        }
        public bool CanStealUnsolderedCapacitor => IsPowerSafe && capacitor != null &&
            (capacitor.State == CapacitorState.NewPlaced || capacitor.State == CapacitorState.EmptySocket) &&
            newCapGrabbable != null &&
            newCapGrabbable.enabled &&
            newCapGrabbable.gameObject.activeInHierarchy &&
            !newCapGrabbable.BeingHeld;
        private bool IsPowerSafe => _mgr == null || _mgr.IsPowerCut;

        public void ApplyVrPlacementTolerances()
        {
            placementRadiusXZ = 0.42f;
            placementToleranceY = 0.55f;
            maxTiltDegrees = 36f;
            maxLeadYawErrorDeg = 32f;
            unsolderedPullOutDistance = 0.24f;
        }

        private void Awake()
        {
            if (placementRadiusXZ < 0.35f)
            {
                ApplyVrPlacementTolerances();
            }
            if (capacitor == null)
            {
                capacitor = GetComponent<FixableCapacitor>();
            }
            if (emptySocketHologram != null)
            {
                _hologramRenderer = emptySocketHologram.GetComponent<Renderer>();
            }
        }

        private void OnEnable()
        {
            if (capacitor != null)
            {
                capacitor.OnStateChanged += HandleCapacitorStateChanged;
                capacitor.OnContactProgressChanged += RefreshContactIndicators;
            }
            BindGameManager();
        }

        private void BindGameManager()
        {
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            if (_mgr != null)
            {
                _mgr.OnStateChanged -= HandleGameStateChanged;
                _mgr.OnStateChanged += HandleGameStateChanged;
            }
        }

        private void OnDisable()
        {
            if (capacitor != null)
            {
                capacitor.OnStateChanged -= HandleCapacitorStateChanged;
                capacitor.OnContactProgressChanged -= RefreshContactIndicators;
            }
            if (_mgr != null)
            {
                _mgr.OnStateChanged -= HandleGameStateChanged;
            }
        }

        private void Start()
        {
            if (brokenCapGrabbable != null)
            {
                brokenCapGrabbable.CanBeSnappedToSnapZone = false;
                if (!_brokenStartCaptured)
                {
                    _brokenStartLocalPos = brokenCapGrabbable.transform.localPosition;
                    _brokenStartWorldPos = brokenCapGrabbable.transform.position;
                    _brokenStartCaptured = true;
                    CreateBlownCapTemplate();
                }
            }

            if (newCapGrabbable != null)
            {
                newCapGrabbable.CanBeSnappedToSnapZone = false;
                if (!_spareOriginCaptured)
                {
                    _spareOriginPos = newCapGrabbable.transform.position;
                    _spareOriginRot = newCapGrabbable.transform.rotation;
                    _spareOriginParent = newCapGrabbable.transform.parent;
                    _spareOriginCaptured = true;
                }
            }

            ExcludeCapacitorsFromPlayerPockets();

            if (newCapSnapZone != null)
            {
                newCapSnapZone.enabled = false;
                newCapSnapZone.gameObject.SetActive(false);
            }

            BindGameManager();

            if (capacitor != null)
            {
                HandleCapacitorStateChanged(capacitor.State);
            }
        }

        private void OnDestroy()
        {
            if (_blownCapTemplate != null)
            {
                Destroy(_blownCapTemplate);
            }
        }

        private void Update()
        {
            if (capacitor == null) return;
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;

            CapacitorState state = capacitor.State;
            bool powerSafe = IsPowerSafe;

            if (!powerSafe && _mgr != null)
            {
                if (state == CapacitorState.BrokenLoose && brokenCapGrabbable != null && brokenCapGrabbable.BeingHeld)
                {
                    _mgr.BlockIfLivePower(brokenCapGrabbable, brokenCapGrabbable.transform.position);
                    return;
                }

                if ((state == CapacitorState.EmptySocket || state == CapacitorState.NewPlaced) &&
                    newCapGrabbable != null && newCapGrabbable.BeingHeld)
                {
                    float d = Vector3.Distance(GetCapCylinderWorldCenter(newCapGrabbable.transform), GetSocketWorldCenter());
                    if (d < 0.65f)
                    {
                        _mgr.BlockIfLivePower(newCapGrabbable, GetSocketWorldCenter());
                        return;
                    }
                }
            }

            // 1. Pull out broken/desoldered capacitor (stays in world permanently!)
            if (state == CapacitorState.BrokenLoose && brokenCapGrabbable != null && brokenCapGrabbable.BeingHeld)
            {
                UnlockRigidbodyForFreeHandling(brokenCapGrabbable);
                float dist = Vector3.Distance(brokenCapGrabbable.transform.position, _brokenStartWorldPos);
                if (dist >= pullOutDistance)
                {
                    ExtractBrokenCapacitor();
                }
            }

            // 2. Manual placement into EmptySocket with tolerance + hologram feedback
            if (state == CapacitorState.EmptySocket && newCapGrabbable != null)
            {
                bool heldNow = newCapGrabbable.BeingHeld;
                if (heldNow)
                {
                    HandleInHandRotation(newCapGrabbable);
                    bool valid = EvaluateManualPlacement(newCapGrabbable.transform, out _, out _);
                    UpdateHologramFeedback(valid, GetCapCylinderWorldCenter(newCapGrabbable.transform));
                    if (valid && !_wasPlacementValid)
                    {
                        VRHaptics.Pulse(VRHaptics.GetHoldingHand(newCapGrabbable), 0.30f, 0.22f, 0.04f);
                    }
                    _wasPlacementValid = valid;
                }
                else if (_wasHoldingSpare)
                {
                    _wasPlacementValid = false;
                    if (powerSafe && EvaluateManualPlacement(newCapGrabbable.transform, out bool reversed, out _))
                    {
                        SeatSpareCapacitorInSocket(reversed);
                    }
                    else
                    {
                        SetHologramColor(new Color(0.20f, 0.85f, 0.45f, 0.24f));
                    }
                }
                _wasHoldingSpare = heldNow;
            }
            // 3. Seated & unsoldered (NewPlaced): allow rotation in-slot AND physical removal!
            else if (state == CapacitorState.NewPlaced && newCapGrabbable != null)
            {
                bool heldNow = newCapGrabbable.BeingHeld;
                if (heldNow)
                {
                    UnlockRigidbodyForFreeHandling(newCapGrabbable);
                    HandleInHandRotation(newCapGrabbable);

                    float pullDist = Vector3.Distance(GetCapCylinderWorldCenter(newCapGrabbable.transform), GetSocketWorldCenter());
                    if (pullDist >= unsolderedPullOutDistance)
                    {
                        capacitor.TryRemoveUnsolderedNewCapacitor();
                        PCRepairGameManager.Instance?.NotifyRepairProgress("Конденсатор вынут из слота");
                    }
                }
                else if (_wasHoldingSpare)
                {
                    if (powerSafe && EvaluateManualPlacement(newCapGrabbable.transform, out bool reversed, out _))
                    {
                        SeatSpareCapacitorTransformOnly(reversed);
                        capacitor.UpdateSeatedPolarity(reversed);
                        ProceduralAudio.Instance.PlayClick();
                    }
                    else
                    {
                        capacitor.TryRemoveUnsolderedNewCapacitor();
                        UnlockRigidbodyForFreeHandling(newCapGrabbable);
                    }
                }
                else if (powerSafe && IsLookingCloseAtSocket() && WasQPressed() && Time.unscaledTime - _lastRotateTime > 0.18f)
                {
                    _lastRotateTime = Time.unscaledTime;
                    RotateSeatedCapacitorForTest();
                }

                _wasHoldingSpare = heldNow;
            }
            else
            {
                _wasHoldingSpare = newCapGrabbable != null && newCapGrabbable.BeingHeld;
            }
        }

        public bool SabotageStealUnsolderedCapacitor(out Grabbable stolenCap)
        {
            stolenCap = null;
            if (!CanStealUnsolderedCapacitor) return false;
            stolenCap = newCapGrabbable;

            if (capacitor.State == CapacitorState.NewPlaced)
            {
                capacitor.TryRemoveUnsolderedNewCapacitor();
            }

            UnlockRigidbodyForFreeHandling(newCapGrabbable);
            newCapGrabbable.enabled = true;
            newCapGrabbable.CanBeSnappedToSnapZone = false;
            newCapGrabbable.ForceDisableKinematicOnDrop = true;
            PCRepairGameManager.Instance?.NotifyRepairProgress("Саботажник утащил неприпаянный конденсатор!", true);
            return true;
        }

        public void Configure(
            FixableCapacitor cap,
            Grabbable brokenGrab,
            SnapZone snapZone,
            Grabbable newGrab,
            GameObject hologram,
            GameObject solderIndicator)
        {
            capacitor = cap;
            brokenCapGrabbable = brokenGrab;
            newCapSnapZone = snapZone;
            newCapGrabbable = newGrab;
            emptySocketHologram = hologram;
            solderZoneIndicator = solderIndicator;
        }

        public void SetSolderZoneIndicators(GameObject[] indicators)
        {
            solderZoneIndicators = indicators;
            solderZoneIndicator = null;
            RefreshContactIndicators();
        }

        public Vector3 GetSocketWorldCenter()
        {
            return capacitor != null
                ? capacitor.transform.TransformPoint(new Vector3(0.0f, 2.65f, 0.0f))
                : transform.position;
        }

        public Vector3 GetCapCylinderWorldCenter(Transform capT)
        {
            return capT != null ? capT.TransformPoint(new Vector3(1.02f, 0.0f, 0.0f)) : Vector3.zero;
        }

        public bool EvaluateManualPlacement(Transform capT, out bool isReversed, out string reason)
        {
            isReversed = false;
            reason = string.Empty;
            if (capT == null || capacitor == null)
            {
                reason = "Нет ссылки на конденсатор";
                return false;
            }

            Vector3 socketCenter = GetSocketWorldCenter();
            Vector3 capCenter = GetCapCylinderWorldCenter(capT);

            float dx = capCenter.x - socketCenter.x;
            float dz = capCenter.z - socketCenter.z;
            float distXZ = Mathf.Sqrt(dx * dx + dz * dz);
            if (distXZ > placementRadiusXZ)
            {
                reason = "Смести точнее над слотом";
                return false;
            }

            if (Mathf.Abs(capCenter.y - socketCenter.y) > placementToleranceY)
            {
                reason = "Опусти ниже к контактам";
                return false;
            }

            float tilt = Vector3.Angle(capT.up, Vector3.up);
            if (tilt > maxTiltDegrees)
            {
                reason = "Выровняй конденсатор вертикально";
                return false;
            }

            Vector3 capFwd = capT.forward;
            Vector3 sockFwd = capacitor.transform.forward;
            capFwd.y = 0f;
            sockFwd.y = 0f;
            if (capFwd.sqrMagnitude < 0.0001f || sockFwd.sqrMagnitude < 0.0001f)
            {
                reason = "Неверный угол поворота";
                return false;
            }

            capFwd.Normalize();
            sockFwd.Normalize();
            float dot = Vector3.Dot(capFwd, sockFwd);
            float angle0 = Vector3.Angle(capFwd, sockFwd);
            float leadErr = Mathf.Min(angle0, 180f - angle0);
            if (leadErr > maxLeadYawErrorDeg)
            {
                reason = "Поверни выводами к контактам (Q / колесо)";
                return false;
            }

            isReversed = dot < 0f;
            return true;
        }

        /// <summary>
        /// Detaches the old capacitor from the socket WITHOUT hiding or dropping it from the hand.
        /// Once released, it stays permanently in the world as a physical scrap part.
        /// </summary>
        public bool ExtractBrokenCapacitor()
        {
            if (capacitor == null || capacitor.State != CapacitorState.BrokenLoose) return false;
            if (_mgr != null && _mgr.BlockIfLivePower(brokenCapGrabbable, brokenCapGrabbable != null ? brokenCapGrabbable.transform.position : capacitor.transform.position))
            {
                return false;
            }

            var hand = VRHaptics.GetHoldingHand(brokenCapGrabbable);
            if (brokenCapGrabbable != null)
            {
                brokenCapGrabbable.transform.SetParent(null, true);
                brokenCapGrabbable.UpdateOriginalParent(null);
                brokenCapGrabbable.ForceDisableKinematicOnDrop = true;
                brokenCapGrabbable.enabled = true;

                var rb = brokenCapGrabbable.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.constraints = RigidbodyConstraints.None;
                    rb.useGravity = true;
                    if (!brokenCapGrabbable.BeingHeld)
                    {
                        rb.isKinematic = false;
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }
                }
            }

            bool ok = capacitor.TryRemoveBrokenCapacitor();
            if (ok)
            {
                VRHaptics.Pulse(hand, 0.7f, 0.65f, 0.14f);
                PCRepairGameManager.Instance?.NotifyRepairProgress("Старый конденсатор извлечён");
            }
            return ok;
        }

        public bool InsertNewCapacitorViaSnap()
        {
            return InsertNewCapacitorWithPolarityForTest(false);
        }

        public bool InsertNewCapacitorWithPolarityForTest(bool reversed)
        {
            if (capacitor == null || capacitor.State != CapacitorState.EmptySocket) return false;
            if (_mgr != null && _mgr.BlockIfLivePower(newCapGrabbable, GetSocketWorldCenter()))
            {
                return false;
            }

            return SeatSpareCapacitorInSocket(reversed);
        }

        public bool RotateSeatedCapacitorForTest()
        {
            if (capacitor == null || capacitor.State != CapacitorState.NewPlaced || newCapGrabbable == null) return false;
            bool nextReversed = !capacitor.IsPolarityReversed;
            SeatSpareCapacitorTransformOnly(nextReversed);
            capacitor.UpdateSeatedPolarity(nextReversed);
            ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.25f, 0.2f, 0.04f);
            return true;
        }

        public bool RemoveUnsolderedCapacitorForTest()
        {
            if (capacitor == null || capacitor.State != CapacitorState.NewPlaced) return false;
            bool ok = capacitor.TryRemoveUnsolderedNewCapacitor();
            if (ok && newCapGrabbable != null)
            {
                UnlockRigidbodyForFreeHandling(newCapGrabbable);
                newCapGrabbable.enabled = true;
                var rb = newCapGrabbable.GetComponent<Rigidbody>();
                if (rb != null && !newCapGrabbable.BeingHeld)
                {
                    rb.isKinematic = false;
                    rb.useGravity = true;
                }
            }
            return ok;
        }

        private bool SeatSpareCapacitorInSocket(bool reversed)
        {
            if (newCapGrabbable != null)
            {
                if (newCapGrabbable.BeingHeld)
                {
                    newCapGrabbable.DropItem(false, true);
                }
                newCapGrabbable.transform.SetParent(null, true);
                newCapGrabbable.UpdateOriginalParent(null);
                newCapGrabbable.gameObject.SetActive(true);
                newCapGrabbable.enabled = true;
                SeatSpareCapacitorTransformOnly(reversed);
            }

            bool ok = capacitor.TryInsertNewCapacitor(reversed, useExternalVisual: newCapGrabbable != null);
            if (ok)
            {
                VRHaptics.PulseBoth(0.55f, 0.45f, 0.10f);
                PCRepairGameManager.Instance?.NotifyRepairProgress("Конденсатор установлен в слот");
            }
            return ok;
        }

        private void SeatSpareCapacitorTransformOnly(bool reversed)
        {
            if (newCapGrabbable == null || capacitor == null) return;
            Quaternion targetRot = reversed ? capacitor.transform.rotation * Quaternion.Euler(0f, 180f, 0f) : capacitor.transform.rotation;
            Vector3 localOff = new Vector3(1.02f, 0.0f, 0.0f);
            Vector3 targetPos = GetSocketWorldCenter() - (targetRot * Vector3.Scale(localOff, newCapGrabbable.transform.localScale));

            newCapGrabbable.transform.SetPositionAndRotation(targetPos, targetRot);
            var rb = newCapGrabbable.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.useGravity = false;
                rb.constraints = RigidbodyConstraints.FreezeAll;
            }
        }

        private void UnlockRigidbodyForFreeHandling(Grabbable g)
        {
            if (g == null) return;
            var rb = g.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.constraints = RigidbodyConstraints.None;
                rb.useGravity = true;
            }
        }

        private void HandleInHandRotation(Grabbable g)
        {
            float rotateDeg = 0f;
            if (Time.unscaledTime - _lastRotateTime > 0.16f)
            {
                if (WasQPressed()) rotateDeg = 90f;
                else
                {
                    float scroll = ReadMouseScrollSign();
                    if (Mathf.Abs(scroll) > 0.01f) rotateDeg = scroll > 0f ? 45f : -45f;
                    else if (InputBridge.Instance != null)
                    {
                        var hand = VRHaptics.GetHoldingHand(g);
                        if ((hand == ControllerHand.Right && InputBridge.Instance.AButtonDown) ||
                            (hand == ControllerHand.Left && InputBridge.Instance.XButtonDown))
                        {
                            rotateDeg = 180f;
                        }
                    }
                }
            }

            if (Mathf.Abs(rotateDeg) > 0.01f)
            {
                _lastRotateTime = Time.unscaledTime;
                Vector3 pivot = GetCapCylinderWorldCenter(g.transform);
                g.RotateHeldAroundWorldAxis(pivot, g.transform.up, rotateDeg);
                ProceduralAudio.Instance.PlayClick();
                VRHaptics.Pulse(VRHaptics.GetHoldingHand(g), 0.25f, 0.2f, 0.03f);
            }
        }

        private bool IsLookingCloseAtSocket()
        {
            if (Camera.main == null) return false;
            Vector3 toSocket = GetSocketWorldCenter() - Camera.main.transform.position;
            float dist = toSocket.magnitude;
            if (dist > 2.6f || dist < 0.05f) return false;
            return Vector3.Dot(Camera.main.transform.forward, toSocket / dist) > 0.85f;
        }

        private void UpdateHologramFeedback(bool valid, Vector3 capCenter)
        {
            float xzDist = Vector2.Distance(new Vector2(capCenter.x, capCenter.z), new Vector2(GetSocketWorldCenter().x, GetSocketWorldCenter().z));
            if (valid)
            {
                SetHologramColor(new Color(0.18f, 0.96f, 0.42f, 0.48f));
            }
            else if (xzDist < 0.75f)
            {
                SetHologramColor(new Color(0.98f, 0.30f, 0.14f, 0.40f));
            }
            else
            {
                SetHologramColor(new Color(0.20f, 0.85f, 0.45f, 0.24f));
            }
        }

        private void SetHologramColor(Color col)
        {
            if (_hologramRenderer == null) return;
            if (_hologramMat == null)
            {
                _hologramMat = _hologramRenderer.material;
                _hasHologramBaseColor = _hologramMat != null && _hologramMat.HasProperty(BaseColorId);
            }
            if (_hologramMat == null) return;
            if (_hologramColorInitialized && _lastHologramColor == col) return;

            _hologramColorInitialized = true;
            _lastHologramColor = col;
            _hologramMat.color = col;
            if (_hasHologramBaseColor)
            {
                _hologramMat.SetColor(BaseColorId, col);
            }
        }

        private void CreateBlownCapTemplate()
        {
            if (_blownCapTemplate != null || brokenCapGrabbable == null || capacitor == null) return;
            _blownCapTemplate = Instantiate(brokenCapGrabbable.gameObject, capacitor.transform);
            _blownCapTemplate.name = "Broken_Capacitor_Template";
            _blownCapTemplate.transform.localPosition = _brokenStartLocalPos;
            _blownCapTemplate.transform.localRotation = Quaternion.identity;
            _blownCapTemplate.SetActive(false);
        }

        private void SpawnFreshBlownCapInSocket()
        {
            if (_blownCapTemplate == null || capacitor == null) return;

            GameObject fresh = Instantiate(_blownCapTemplate, capacitor.transform);
            fresh.name = "Broken_Capacitor_Blown";
            fresh.transform.localPosition = _brokenStartLocalPos;
            fresh.transform.localRotation = Quaternion.Euler(8f, 0f, 14f);
            fresh.SetActive(true);

            var r = fresh.GetComponent<Renderer>();
            if (r != null && r.material != null)
            {
                r.material.color = new Color(0.14f, 0.12f, 0.11f);
            }

            var g = fresh.GetComponent<Grabbable>();
            if (g != null)
            {
                g.enabled = false;
                g.CanBeSnappedToSnapZone = false;
                g.ForceDisableKinematicOnDrop = true;
            }
            var rb = fresh.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.constraints = RigidbodyConstraints.FreezeAll;
            }

            brokenCapGrabbable = g;
            _brokenStartWorldPos = fresh.transform.position;

            Transform dome = fresh.transform.Find("CapTop_Bulge_Dome");
            Transform[] petals = new Transform[4];
            for (int i = 0; i < 4; i++) petals[i] = fresh.transform.Find("CapTop_Vent_Petal_" + i);
            Transform gasT = fresh.transform.Find("Vent_Gas_PS");
            ParticleSystem gasPs = gasT != null ? gasT.GetComponent<ParticleSystem>() : null;

            capacitor.BindReplacementBrokenCapacitor(fresh, dome, petals, gasPs);
            var cleanup = _mgr != null ? _mgr.CleanupManager : null;
            cleanup?.RegisterDisposable(fresh, DisposableCategory.OldCapacitor, "старый конденсатор");
            if (g != null)
            {
                FindFirstObjectByType<VRItemSafetyRespawn>()?.RegisterItem(g);
            }
        }

        private void HandleGameStateChanged()
        {
            if (capacitor != null)
            {
                HandleCapacitorStateChanged(capacitor.State);
            }
        }

        private void HandleCapacitorStateChanged(CapacitorState state)
        {
            bool powerSafe = IsPowerSafe;

            if (state != CapacitorState.BrokenSoldered)
            {
                _blowoutRespawnHandled = false;
            }

            // Respawn fresh blown cap in socket & spare cap on pallet after reversed-polarity blowout (ONCE per blowout!)
            if (state == CapacitorState.BrokenSoldered && capacitor != null && capacitor.WasBlownByPolarity && !_blowoutRespawnHandled)
            {
                _blowoutRespawnHandled = true;

                if (capacitor.IsBrokenExtracted)
                {
                    SpawnFreshBlownCapInSocket();
                }

                if (newCapGrabbable != null)
                {
                    if (newCapGrabbable.BeingHeld)
                    {
                        newCapGrabbable.DropItem(false, true);
                    }

                    SnapZone[] zones = FindObjectsByType<SnapZone>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    for (int i = 0; i < zones.Length; i++)
                    {
                        if (zones[i] != null && zones[i].HeldItem == newCapGrabbable)
                        {
                            zones[i].ReleaseAll();
                        }
                    }

                    var supplyMgr = PCRepairGameManager.Instance != null ? PCRepairGameManager.Instance.SupplyDropManager : null;
                    bool capsuleOpen = supplyMgr != null && supplyMgr.IsDelivered && supplyMgr.IsOpened;
                    if (capsuleOpen && _spareOriginCaptured)
                    {
                        newCapGrabbable.transform.SetParent(_spareOriginParent, true);
                        newCapGrabbable.UpdateOriginalParent(_spareOriginParent);
                        newCapGrabbable.transform.SetPositionAndRotation(_spareOriginPos, _spareOriginRot);
                    }
                    else
                    {
                        Vector3 safeDrop = GetSocketWorldCenter() + transform.right * 0.55f + Vector3.up * 0.25f;
                        newCapGrabbable.transform.SetParent(null, true);
                        newCapGrabbable.UpdateOriginalParent(null);
                        newCapGrabbable.transform.SetPositionAndRotation(safeDrop, Quaternion.identity);
                    }
                    newCapGrabbable.gameObject.SetActive(true);
                    newCapGrabbable.CanBeSnappedToSnapZone = false;
                    newCapGrabbable.ForceDisableKinematicOnDrop = true;
                    newCapGrabbable.enabled = true;
                    var sRb = newCapGrabbable.GetComponent<Rigidbody>();
                    if (sRb != null)
                    {
                        if (!sRb.isKinematic)
                        {
                            sRb.linearVelocity = Vector3.zero;
                            sRb.angularVelocity = Vector3.zero;
                        }
                        sRb.constraints = RigidbodyConstraints.None;
                        sRb.isKinematic = capsuleOpen && _spareOriginCaptured;
                        sRb.useGravity = true;
                    }
                }
            }

            if (brokenCapGrabbable != null && capacitor != null && !capacitor.IsBrokenExtracted)
            {
                bool canGrabOld = state == CapacitorState.BrokenLoose;
                brokenCapGrabbable.enabled = canGrabOld;
                var rb = brokenCapGrabbable.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.constraints = canGrabOld ? RigidbodyConstraints.None : RigidbodyConstraints.FreezeAll;
                    rb.useGravity = canGrabOld;
                }
            }

            if (newCapGrabbable != null && state == CapacitorState.Repaired)
            {
                newCapGrabbable.enabled = false;
                var nRb = newCapGrabbable.GetComponent<Rigidbody>();
                if (nRb != null)
                {
                    nRb.constraints = RigidbodyConstraints.FreezeAll;
                    nRb.useGravity = false;
                }
            }
            else if (newCapGrabbable != null && (state == CapacitorState.NewPlaced || state == CapacitorState.EmptySocket))
            {
                newCapGrabbable.enabled = true;
            }

            if (newCapSnapZone != null)
            {
                newCapSnapZone.enabled = false;
                newCapSnapZone.gameObject.SetActive(false);
            }

            if (emptySocketHologram != null)
            {
                emptySocketHologram.SetActive(state == CapacitorState.EmptySocket && powerSafe);
            }

            if (solderZoneIndicator != null)
            {
                solderZoneIndicator.SetActive((state == CapacitorState.BrokenSoldered || state == CapacitorState.NewPlaced) && powerSafe);
            }

            RefreshContactIndicators();
        }

        private void RefreshContactIndicators()
        {
            if (solderZoneIndicators == null || capacitor == null) return;
            CapacitorState state = capacitor.State;
            bool powerSafe = IsPowerSafe;
            bool heatingPhase = (state == CapacitorState.BrokenSoldered || state == CapacitorState.NewPlaced) && powerSafe;

            for (int i = 0; i < solderZoneIndicators.Length; i++)
            {
                if (solderZoneIndicators[i] == null) continue;
                bool active = heatingPhase && !capacitor.IsContactDone(i);
                solderZoneIndicators[i].SetActive(active);
            }
        }

        private static void ExcludeCapacitorsFromPlayerPockets()
        {
            // Only large motherboard capacitors are excluded; compact PSU stabilizer capacitors (PSU_Part_C*) stay pocketable.
            string[] excludedTokens = { "Capacitor", "Broken_Capacitor", "VR_Spare_Capacitor" };
            string[] allowedPsuCaps = { "PSU_Part_C0", "PSU_Part_C1", "PSU_Part_C2" };
            var zones = FindObjectsByType<SnapZone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length; i++)
            {
                SnapZone z = zones[i];
                if (z == null) continue;
                string zn = z.name;
                bool isHolster = zn.IndexOf("Holster", System.StringComparison.OrdinalIgnoreCase) >= 0;
                bool isPocket = isHolster ||
                                zn.IndexOf("Shoulder", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                zn.IndexOf("Inventory", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                (z.transform.root != null && z.transform.root.name.IndexOf("XR_Rig", System.StringComparison.OrdinalIgnoreCase) >= 0);
                if (!isPocket) continue;

                if (z.OnlyAllowNames != null)
                {
                    for (int k = z.OnlyAllowNames.Count - 1; k >= 0; k--)
                    {
                        string entry = z.OnlyAllowNames[k];
                        if (string.IsNullOrEmpty(entry)) continue;
                        if (entry.IndexOf("Capacitor", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            z.OnlyAllowNames.RemoveAt(k);
                        }
                    }

                    if (isHolster && z.OnlyAllowNames.Count > 0)
                    {
                        for (int p = 0; p < allowedPsuCaps.Length; p++)
                        {
                            if (!z.OnlyAllowNames.Contains(allowedPsuCaps[p]))
                            {
                                z.OnlyAllowNames.Add(allowedPsuCaps[p]);
                            }
                        }
                    }
                }

                if (z.ExcludeTransformNames == null) z.ExcludeTransformNames = new System.Collections.Generic.List<string>();
                z.ExcludeTransformNames.Remove("PSU_Part_C");
                for (int t = 0; t < excludedTokens.Length; t++)
                {
                    if (!z.ExcludeTransformNames.Contains(excludedTokens[t]))
                    {
                        z.ExcludeTransformNames.Add(excludedTokens[t]);
                    }
                }
            }
        }

        private static bool WasQPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.qKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Q)) return true;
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
