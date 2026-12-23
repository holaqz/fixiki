using System.Collections.Generic;
using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Reverse teleportation portal inside the Giant PC used to eject disposable waste
    /// and dismantled rigging out to the Workshop Trash Tray (even when the PC is sealed).
    /// Strictly rejects working parts, tools, unextracted capacitors, intact fuses, and locked flags.
    /// </summary>
    public class VRReverseTeleportPortal : MonoBehaviour
    {
        [Header("Portal References")]
        [SerializeField] private Transform mouthPoint;
        [SerializeField] private Transform workshopTrashTray;
        [SerializeField] private Renderer portalRingRenderer;
        [SerializeField] private ParticleSystem portalParticles;

        [Header("Detection Tuning")]
        [SerializeField] private float acceptRadius = 0.85f;
        [SerializeField] private float pcSendRadius = 2.8f;
        [SerializeField] private float rejectCooldownSeconds = 1.8f;
        [SerializeField] private bool capsuleDoorMode;

        public bool CapsuleDoorMode => capsuleDoorMode;

        private const int TrayColumns = 4;
        private const float TraySpacingX = 0.085f;
        private const float TraySpacingZ = 0.085f;
        private const float TrayOffsetY = 0.025f;

        private const float DropScanInterval = 0.10f;

        private VRPostRepairCleanupManager _cleanupManager;
        private readonly List<Grabber> _grabbers = new List<Grabber>();
        private readonly List<GameObject> _spawnedScraps = new List<GameObject>();
        private readonly Collider[] _overlapBuffer = new Collider[24];
        private float _nextGrabberSearchTime;
        private float _nextDropScanTime;
        private float _lastRejectTime = -10f;
        private int _disposedCount;

        private MaterialPropertyBlock _ringMpb;
        private Material _scrapCapMat;
        private Material _scrapFuseMat;
        private Material _scrapFuseCapMat;
        private Material _scrapFlagMat;
        private Material _scrapPoleMat;
        private Material _scrapWinchMat;
        private Material _scrapBotBodyMat;
        private Material _scrapBotVisorMat;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public int DisposedCount => _disposedCount;

        private void Awake()
        {
            _ringMpb = new MaterialPropertyBlock();
            if (mouthPoint == null) mouthPoint = transform;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _spawnedScraps.Count; i++)
            {
                if (_spawnedScraps[i] != null) Destroy(_spawnedScraps[i]);
            }
            _spawnedScraps.Clear();

            DestroyMat(ref _scrapCapMat);
            DestroyMat(ref _scrapFuseMat);
            DestroyMat(ref _scrapFuseCapMat);
            DestroyMat(ref _scrapFlagMat);
            DestroyMat(ref _scrapPoleMat);
            DestroyMat(ref _scrapWinchMat);
            DestroyMat(ref _scrapBotBodyMat);
            DestroyMat(ref _scrapBotVisorMat);
        }

        private void Update()
        {
            if (capsuleDoorMode) return;

            UpdateRingPulse();

            Vector3 portalPos = mouthPoint != null ? mouthPoint.position : transform.position;
            EnsureCleanupManager();
            RefreshGrabbersIfNeeded();

            // 1. Check held items for PC [E] quick-send (within pcSendRadius) or VR mouth insertion (within acceptRadius)
            bool sendPressed = WasPcSendPressed();
            for (int i = 0; i < _grabbers.Count; i++)
            {
                Grabber grabber = _grabbers[i];
                if (grabber == null || !grabber.HoldingItem || grabber.HeldGrabbable == null) continue;

                Grabbable held = grabber.HeldGrabbable;
                GameObject go = held.gameObject;
                if (!go.activeInHierarchy) continue;

                float dist = Vector3.Distance(go.transform.position, portalPos);
                if (dist <= acceptRadius)
                {
                    if (TryDisposeObject(go))
                    {
                        return;
                    }
                    TryRejectObject(go, portalPos);
                }
                else if (sendPressed && dist <= pcSendRadius)
                {
                    if (TryDisposeObject(go))
                    {
                        return;
                    }
                    TryRejectObject(go, portalPos);
                }
            }

            // 2. Check dropped/physical objects inside acceptRadius (throttled non-alloc)
            if (Time.unscaledTime >= _nextDropScanTime)
            {
                _nextDropScanTime = Time.unscaledTime + DropScanInterval;
                int hitCount = Physics.OverlapSphereNonAlloc(portalPos, acceptRadius, _overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = _overlapBuffer[i];
                    if (col == null) continue;
                    Transform tr = col.transform;
                    if (tr == transform || tr.IsChildOf(transform)) continue;
                    if (tr.root != null && tr.root.name == "XR_Rig_Fixiki") continue;

                    VRDisposableItemTag tag = col.GetComponentInParent<VRDisposableItemTag>();
                    if (tag != null && !tag.isDisposed && tag.gameObject.activeInHierarchy)
                    {
                        if (TryDisposeObject(tag.gameObject))
                        {
                            return;
                        }
                        // Do not buzz-spam at live roaming saboteur bots passing near the portal
                        if (tag.category != DisposableCategory.SaboteurBot)
                        {
                            TryRejectObject(tag.gameObject, portalPos);
                        }
                        continue;
                    }

                    Grabbable g = col.GetComponentInParent<Grabbable>();
                    if (g != null && g.gameObject.activeInHierarchy && !IsMountedFixture(g))
                    {
                        TryRejectObject(g.gameObject, portalPos);
                    }
                }
            }
        }

        public void Configure(Transform mouth, Transform trashTray, Renderer ringRend, ParticleSystem vfx)
        {
            mouthPoint = mouth != null ? mouth : transform;
            workshopTrashTray = trashTray;
            portalRingRenderer = ringRend;
            portalParticles = vfx;
            capsuleDoorMode = false;
        }

        public void ConfigureForCapsule(Transform capsuleCenter, Transform trashTray, ParticleSystem vfx)
        {
            mouthPoint = capsuleCenter != null ? capsuleCenter : transform;
            workshopTrashTray = trashTray;
            portalRingRenderer = null;
            portalParticles = vfx;
            capsuleDoorMode = true;
        }

        /// <summary>
        /// Disposes all eligible waste items and stunned saboteur bots currently resting inside
        /// the supply capsule interior when its door closes. Spare cargo, tools, and awake bots stay untouched.
        /// </summary>
        public int DisposeAllInsideCapsule(Transform capsuleRoot, float interiorRadius = 1.12f, float minLocalY = -0.30f, float maxLocalY = 2.05f)
        {
            if (capsuleRoot == null) return 0;

            int disposedNow = 0;
            var tags = FindObjectsByType<VRDisposableItemTag>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < tags.Length; i++)
            {
                VRDisposableItemTag tag = tags[i];
                if (tag == null || tag.isDisposed || !tag.gameObject.activeInHierarchy) continue;

                Grabbable g = tag.GetComponent<Grabbable>();
                if (g != null && g.BeingHeld) continue;

                Vector3 lp = capsuleRoot.InverseTransformPoint(tag.transform.position);
                float horizR = Mathf.Sqrt(lp.x * lp.x + lp.z * lp.z);
                if (horizR > interiorRadius || lp.y < minLocalY || lp.y > maxLocalY) continue;

                if (TryDisposeObject(tag.gameObject))
                {
                    disposedNow++;
                }
            }

            // Also check beacon flag if RAM is seated and placed inside the capsule
            var flags = FindObjectsByType<VRTeleportBeaconFlag>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < flags.Length; i++)
            {
                VRTeleportBeaconFlag flag = flags[i];
                if (flag == null || !flag.gameObject.activeInHierarchy) continue;
                Grabbable fg = flag.GetComponent<Grabbable>();
                if (fg != null && fg.BeingHeld) continue;

                Vector3 lp = capsuleRoot.InverseTransformPoint(flag.transform.position);
                float horizR = Mathf.Sqrt(lp.x * lp.x + lp.z * lp.z);
                if (horizR > interiorRadius || lp.y < minLocalY || lp.y > maxLocalY) continue;

                if (TryDisposeObject(flag.gameObject))
                {
                    disposedNow++;
                }
            }

            return disposedNow;
        }

        /// <summary>
        /// Attempts to dispose the given GameObject through the reverse portal.
        /// Returns true only if it has an undisposed VRDisposableItemTag and passes cleanup rules.
        /// </summary>
        public bool TryDisposeObject(GameObject go)
        {
            if (go == null || !go.activeInHierarchy) return false;

            VRDisposableItemTag tag = go.GetComponent<VRDisposableItemTag>();
            if (tag == null) tag = go.GetComponentInParent<VRDisposableItemTag>();
            if (tag == null)
            {
                VRTeleportBeaconFlag flag = go.GetComponentInParent<VRTeleportBeaconFlag>();
                PCRepairGameManager mgr = PCRepairGameManager.Instance;
                if (flag != null && mgr != null && mgr.IsRamSeated)
                {
                    flag.UnlockForCleanup();
                    tag = flag.GetComponent<VRDisposableItemTag>();
                }
            }
            if (tag == null || tag.isDisposed) return false;

            GameObject targetGo = tag.gameObject;
            EnsureCleanupManager();
            if (_cleanupManager != null && !_cleanupManager.IsItemCurrentlyDisposable(targetGo))
            {
                return false;
            }

            // Safely release from any hand
            Grabbable[] grabbables = targetGo.GetComponentsInChildren<Grabbable>(true);
            for (int i = 0; i < grabbables.Length; i++)
            {
                Grabbable g = grabbables[i];
                if (g != null && g.BeingHeld)
                {
                    g.DropItem(false, true);
                }
            }

            // Safely release from any parent SnapZone
            SnapZone parentZone = targetGo.transform.parent != null
                ? targetGo.transform.parent.GetComponentInParent<SnapZone>()
                : null;
            if (parentZone != null)
            {
                parentZone.ReleaseAll();
            }

            // FX & Audio (capsule-door disposal stays completely silent)
            EmitBurst(targetGo.transform.position, new Color(0.20f, 0.92f, 1.0f));
            if (!capsuleDoorMode && ProceduralAudio.HasInstance) ProceduralAudio.Instance.PlayClick();
            VRHaptics.PulseBoth(0.55f, 0.48f, 0.12f);

            // Mark disposed & notify cleanup manager
            tag.isDisposed = true;
            if (tag.category == DisposableCategory.SaboteurBot)
            {
                targetGo.GetComponent<VRSaboteurBot>()?.OnDisposedByPortal();
            }
            if (_cleanupManager != null)
            {
                _cleanupManager.MarkDisposed(targetGo);
            }

            // Deactivate giant object inside PC
            targetGo.SetActive(false);

            // Spawn miniature scrap on Workshop Trash Tray
            SpawnMiniatureScrap(tag.category, _disposedCount);
            _disposedCount++;

            PCRepairGameManager.Instance?.NotifyRepairProgress($"Отправлено в утиль: {tag.displayName} ✓");
            return true;
        }

        public bool ForceDisposeForTest(GameObject go)
        {
            return TryDisposeObject(go);
        }

        private void TryRejectObject(GameObject go, Vector3 portalPos)
        {
            if (Time.unscaledTime - _lastRejectTime < rejectCooldownSeconds) return;
            _lastRejectTime = Time.unscaledTime;

            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.GetComponentInParent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                Vector3 away = go.transform.position - portalPos;
                away.y = 0f;
                if (away.sqrMagnitude < 0.001f) away = transform.forward;
                away.Normalize();
                rb.linearVelocity = away * 1.4f + Vector3.up * 2.2f;
            }

            EmitBurst(go.transform.position, new Color(0.98f, 0.30f, 0.22f));
            ProceduralAudio.Instance.PlayErrorBuzz();
            VRHaptics.PulseBoth(0.35f, 0.30f, 0.08f);
            PCRepairGameManager.Instance?.NotifyRepairProgress(
                "Инструменты — в Помогатор, рабочие детали оставь в ПК!", true);
        }

        private static bool IsMountedFixture(Grabbable g)
        {
            if (g == null) return true;
            if (g.BeingHeld) return false;
            Rigidbody rb = g.GetComponent<Rigidbody>();
            if (rb != null && (rb.isKinematic || rb.constraints == RigidbodyConstraints.FreezeAll))
            {
                return true;
            }
            if (g.GetComponentInParent<VRRamWinch>() != null)
            {
                VRRamWinch winch = g.GetComponentInParent<VRRamWinch>();
                if (winch != null && !winch.IsDismantled) return true;
            }
            return false;
        }

        private void SpawnMiniatureScrap(DisposableCategory category, int slotIndex)
        {
            if (workshopTrashTray == null) return;
            EnsureScrapMaterials();

            int col = slotIndex % TrayColumns;
            int row = slotIndex / TrayColumns;
            Vector3 localPos = new Vector3(
                (col - (TrayColumns - 1) * 0.5f) * TraySpacingX,
                TrayOffsetY,
                (row - 0.5f) * TraySpacingZ);

            GameObject root = new GameObject($"TrayScrap_{category}_{slotIndex}");
            root.transform.SetParent(workshopTrashTray, false);
            root.transform.localPosition = localPos;
            root.transform.localRotation = Quaternion.Euler(0f, (slotIndex * 47f) % 360f, 0f);

            switch (category)
            {
                case DisposableCategory.OldCapacitor:
                    {
                        GameObject cyl = CreateDecorativePrimitive(PrimitiveType.Cylinder, root.transform, _scrapCapMat);
                        cyl.transform.localPosition = Vector3.zero;
                        cyl.transform.localRotation = Quaternion.Euler(78f, 0f, 15f);
                        cyl.transform.localScale = new Vector3(0.032f, 0.036f, 0.032f);
                        break;
                    }
                case DisposableCategory.BlownFuse:
                    {
                        GameObject glass = CreateDecorativePrimitive(PrimitiveType.Cylinder, root.transform, _scrapFuseMat);
                        glass.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        glass.transform.localScale = new Vector3(0.018f, 0.028f, 0.018f);

                        GameObject capL = CreateDecorativePrimitive(PrimitiveType.Cylinder, root.transform, _scrapFuseCapMat);
                        capL.transform.localPosition = new Vector3(-0.024f, 0f, 0f);
                        capL.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        capL.transform.localScale = new Vector3(0.020f, 0.008f, 0.020f);

                        GameObject capR = CreateDecorativePrimitive(PrimitiveType.Cylinder, root.transform, _scrapFuseCapMat);
                        capR.transform.localPosition = new Vector3(0.024f, 0f, 0f);
                        capR.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        capR.transform.localScale = new Vector3(0.020f, 0.008f, 0.020f);
                        break;
                    }
                case DisposableCategory.BeaconFlag:
                    {
                        GameObject pole = CreateDecorativePrimitive(PrimitiveType.Cylinder, root.transform, _scrapPoleMat);
                        pole.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                        pole.transform.localScale = new Vector3(0.006f, 0.035f, 0.006f);

                        GameObject pennant = CreateDecorativePrimitive(PrimitiveType.Cube, root.transform, _scrapFlagMat);
                        pennant.transform.localPosition = new Vector3(0.018f, 0.052f, 0f);
                        pennant.transform.localScale = new Vector3(0.034f, 0.020f, 0.004f);
                        break;
                    }
                case DisposableCategory.CollapsedWinch:
                    {
                        GameObject box = CreateDecorativePrimitive(PrimitiveType.Cube, root.transform, _scrapWinchMat);
                        box.transform.localPosition = new Vector3(0f, 0.015f, 0f);
                        box.transform.localScale = new Vector3(0.052f, 0.034f, 0.044f);
                        break;
                    }
                case DisposableCategory.SaboteurBot:
                    {
                        GameObject hull = CreateDecorativePrimitive(PrimitiveType.Cube, root.transform, _scrapBotBodyMat);
                        hull.transform.localPosition = new Vector3(0f, 0.016f, 0f);
                        hull.transform.localScale = new Vector3(0.046f, 0.026f, 0.052f);

                        GameObject visor = CreateDecorativePrimitive(PrimitiveType.Cube, root.transform, _scrapBotVisorMat);
                        visor.transform.localPosition = new Vector3(0f, 0.020f, 0.027f);
                        visor.transform.localScale = new Vector3(0.032f, 0.008f, 0.004f);
                        break;
                    }
                case DisposableCategory.UnusedPsuPart:
                    {
                        GameObject body = CreateDecorativePrimitive(PrimitiveType.Cylinder, root.transform, _scrapCapMat);
                        body.transform.localPosition = new Vector3(0f, 0.014f, 0f);
                        body.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        body.transform.localScale = new Vector3(0.022f, 0.026f, 0.022f);

                        GameObject lead = CreateDecorativePrimitive(PrimitiveType.Cylinder, root.transform, _scrapFuseCapMat);
                        lead.transform.localPosition = new Vector3(0f, 0.014f, 0f);
                        lead.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        lead.transform.localScale = new Vector3(0.008f, 0.038f, 0.008f);
                        break;
                    }
            }

            _spawnedScraps.Add(root);
        }

        private static GameObject CreateDecorativePrimitive(PrimitiveType type, Transform parent, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(parent, false);

            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && mat != null)
            {
                rend.sharedMaterial = mat;
            }
            return go;
        }

        private void EnsureScrapMaterials()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                ?? Shader.Find("Standard");
            if (shader == null) return;

            if (_scrapCapMat == null)
                _scrapCapMat = CreateMat(shader, new Color(0.28f, 0.16f, 0.10f), Color.black);
            if (_scrapFuseMat == null)
                _scrapFuseMat = CreateMat(shader, new Color(0.20f, 0.22f, 0.24f), Color.black);
            if (_scrapFuseCapMat == null)
                _scrapFuseCapMat = CreateMat(shader, new Color(0.72f, 0.74f, 0.78f), Color.black);
            if (_scrapFlagMat == null)
                _scrapFlagMat = CreateMat(shader, new Color(0.98f, 0.50f, 0.10f), new Color(0.45f, 0.20f, 0.02f));
            if (_scrapPoleMat == null)
                _scrapPoleMat = CreateMat(shader, new Color(0.55f, 0.58f, 0.62f), Color.black);
            if (_scrapWinchMat == null)
                _scrapWinchMat = CreateMat(shader, new Color(0.44f, 0.48f, 0.54f), Color.black);
            if (_scrapBotBodyMat == null)
                _scrapBotBodyMat = CreateMat(shader, new Color(0.16f, 0.18f, 0.22f), Color.black);
            if (_scrapBotVisorMat == null)
                _scrapBotVisorMat = CreateMat(shader, new Color(0.95f, 0.22f, 0.18f), new Color(0.55f, 0.08f, 0.06f));
        }

        private static Material CreateMat(Shader shader, Color baseColor, Color emission)
        {
            Material mat = new Material(shader);
            mat.color = baseColor;
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, baseColor);
            if (mat.HasProperty(EmissionColorId) && emission != Color.black)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, emission);
            }
            return mat;
        }

        private static void DestroyMat(ref Material mat)
        {
            if (mat != null)
            {
                Destroy(mat);
                mat = null;
            }
        }

        private void UpdateRingPulse()
        {
            if (portalRingRenderer == null || _ringMpb == null) return;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 3.4f);
            Color baseCol = new Color(0.14f, 0.85f, 1.0f);
            portalRingRenderer.GetPropertyBlock(_ringMpb);
            _ringMpb.SetColor(BaseColorId, baseCol);
            _ringMpb.SetColor(ColorId, baseCol);
            _ringMpb.SetColor(EmissionColorId, baseCol * (1.2f * pulse));
            portalRingRenderer.SetPropertyBlock(_ringMpb);
        }

        private void EmitBurst(Vector3 worldPos, Color col)
        {
            if (portalParticles == null) return;
            portalParticles.transform.position = worldPos;
            var main = portalParticles.main;
            main.startColor = col;
            portalParticles.Emit(18);
        }

        private void EnsureCleanupManager()
        {
            if (_cleanupManager == null)
            {
                _cleanupManager = FindFirstObjectByType<VRPostRepairCleanupManager>();
            }
        }

        private void RefreshGrabbersIfNeeded()
        {
            if (Time.unscaledTime < _nextGrabberSearchTime && _grabbers.Count > 0) return;
            _nextGrabberSearchTime = Time.unscaledTime + 2.0f;

            _grabbers.Clear();
            Grabber[] found = FindObjectsByType<Grabber>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null) _grabbers.Add(found[i]);
            }
        }

        private static bool WasPcSendPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E)) return true;
#endif
            return false;
        }
    }
}
