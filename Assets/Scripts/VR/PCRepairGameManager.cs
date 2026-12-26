using System;
using System.Collections;
using System.Collections.Generic;
using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Coordinates the VR MVP repair flow inside the PC case:
    /// power breaker safety -> dust/capacitor/GPU power/RAM repairs -> start test & fan spin-up.
    /// </summary>
    public class PCRepairGameManager : MonoBehaviour
    {
        private static PCRepairGameManager _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            _instance = null;
        }

        public static bool HasInstance => _instance != null;
        public static PCRepairGameManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindFirstObjectByType<PCRepairGameManager>();
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Scene Tasks")]
        [SerializeField] private FixableCapacitor targetCapacitor;
        [SerializeField] private VRSnapRepairTask gpuPowerTask;
        [SerializeField] private VRSnapRepairTask ramSeatTask;

        [Header("Expansion Tasks & Scale")]
        [SerializeField] private VRCobwebBarrier cobwebBarrier;
        [SerializeField] private VRDustGroupTask ramLatchDustTask;
        [SerializeField] private VRDustGroupTask upperHeatsinkDustTask;
        [SerializeField] private VRSnapRepairTask upperAuxPowerTask;
        [SerializeField] private VRScaleModeController scaleController;
        [SerializeField] private VRSealedOrderManager sealedOrderManager;
        [SerializeField] private VRPSUQuestManager psuQuestManager;
        [SerializeField] private VRFrayedCableTask frayedCableTask;
        [SerializeField] private VRPostRepairCleanupManager cleanupManager;
        [SerializeField] private VRSupplyDropManager supplyDropManager;

        [Header("Power & Fans")]
        [SerializeField] private FanRotator[] controlledFans;
        [SerializeField] private Renderer gpuLedRenderer;
        [SerializeField] private Renderer macroGpuLedRenderer;
        [SerializeField] private Light systemStatusLight;

        [Header("Runtime State")]
        [SerializeField] private bool isPowerCut = false;
        [SerializeField] private bool isSystemRunning = false;

        public const int ElectricShockPenalty = 5;
        public const int CapacitorExplosionPenalty = 25;
        public const int SaboteurDisposeBonus = 5;

        private float _lastShockTime = -10f;
        private int _electricShockCount;
        private int _capacitorExplosionCount;
        private ParticleSystem _shockSparks;
        private Material _shockSparkMat;
        private Light _shockLight;
        private CanvasGroup _shockFlashGroup;
        private Coroutine _shockVisualRoutine;
        private VRTransistorCoinManager _coinManager;
        private VRSaboteurDirector _saboteurDirector;

        public bool IsPowerCut => isPowerCut;
        public bool IsSystemRunning => isSystemRunning;
        public int ElectricShockCount => _electricShockCount;
        public int CapacitorExplosionCount => _capacitorExplosionCount;
        public int BotsDisposedCount => ResolveSaboteurDirector() != null ? _saboteurDirector.DisposedCount : 0;
        public int BotsSpawnedCount => ResolveSaboteurDirector() != null ? _saboteurDirector.SpawnedCount : 0;
        public string LastFeedbackMessage { get; private set; } = "БП: ВКЛ";

        public bool IsCapacitorRepaired => targetCapacitor == null || targetCapacitor.State == CapacitorState.Repaired;
        public bool IsGpuPowerPlugged => gpuPowerTask == null || gpuPowerTask.IsCompleted;
        public bool IsRamSeated => ramSeatTask == null || ramSeatTask.IsCompleted;
        public bool IsCobwebCleared => cobwebBarrier == null || cobwebBarrier.IsCleared;
        public bool IsRamLatchCleaned => ramLatchDustTask == null || ramLatchDustTask.IsCompleted;
        public bool IsUpperHeatsinkCleaned => upperHeatsinkDustTask == null || !upperHeatsinkDustTask.gameObject.activeInHierarchy || upperHeatsinkDustTask.IsCompleted;
        public bool IsUpperAuxPlugged => upperAuxPowerTask == null || !upperAuxPowerTask.gameObject.activeInHierarchy || upperAuxPowerTask.IsCompleted;
        public bool HasUpperFloorTasks =>
            (upperHeatsinkDustTask != null && upperHeatsinkDustTask.gameObject.activeInHierarchy) ||
            (upperAuxPowerTask != null && upperAuxPowerTask.gameObject.activeInHierarchy);
        public bool IsPsuFuseRepaired => psuQuestManager == null || psuQuestManager.IsFuseRepaired;
        public bool IsPsuCircuitStabilized => psuQuestManager == null || psuQuestManager.IsCircuitSolved;
        public bool IsSupplyDelivered => supplyDropManager == null || supplyDropManager.HasBeenDelivered;
        public bool IsCableTaped => frayedCableTask == null || frayedCableTask.IsRepaired;
        public bool IsCaseCleanedOut => cleanupManager == null || cleanupManager.IsAllClean;
        public bool CriticalRepairsComplete =>
            IsCapacitorRepaired &&
            (targetCapacitor == null || !targetCapacitor.IsPolarityReversed) &&
            IsGpuPowerPlugged &&
            IsUpperAuxPlugged &&
            IsPsuCircuitStabilized &&
            IsPsuFuseRepaired &&
            IsCableTaped;
        public bool AllRepairsComplete =>
            IsCapacitorRepaired &&
            (targetCapacitor == null || !targetCapacitor.IsPolarityReversed) &&
            IsGpuPowerPlugged &&
            IsRamSeated &&
            IsCobwebCleared &&
            IsRamLatchCleaned &&
            IsUpperHeatsinkCleaned &&
            IsUpperAuxPlugged &&
            IsPsuCircuitStabilized &&
            IsPsuFuseRepaired &&
            IsCableTaped;

        public FixableCapacitor TargetCapacitor => targetCapacitor;
        public VRSnapRepairTask GpuPowerTask => gpuPowerTask;
        public VRSnapRepairTask RamSeatTask => ramSeatTask;
        public VRCobwebBarrier CobwebBarrier => cobwebBarrier;
        public VRDustGroupTask RamLatchDustTask => ramLatchDustTask;
        public VRDustGroupTask UpperHeatsinkDustTask => upperHeatsinkDustTask;
        public VRSnapRepairTask UpperAuxPowerTask => upperAuxPowerTask;
        public VRScaleModeController ScaleController => scaleController;
        public VRSealedOrderManager SealedOrderManager => sealedOrderManager;
        public VRPSUQuestManager PsuQuestManager => psuQuestManager;
        public VRFrayedCableTask FrayedCableTask => frayedCableTask;
        public VRPostRepairCleanupManager CleanupManager => cleanupManager;
        public VRSupplyDropManager SupplyDropManager => supplyDropManager;
        public bool IsSealedOrder => sealedOrderManager != null && sealedOrderManager.IsSealedOrder;
        public PlayerScaleMode CurrentScaleMode => scaleController != null ? scaleController.CurrentMode : PlayerScaleMode.SmallFixik;

        public event Action OnStateChanged;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        private void Start()
        {
            if (targetCapacitor == null)
            {
                targetCapacitor = FindFirstObjectByType<FixableCapacitor>();
            }

            if (controlledFans == null || controlledFans.Length == 0)
            {
                controlledFans = FindObjectsByType<FanRotator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            }

            if (targetCapacitor != null)
            {
                targetCapacitor.OnStateChanged += OnCapacitorStateChanged;
            }

            SetFansSpinning(false);
            UpdatePowerVisuals();
            OnStateChanged?.Invoke();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                if (ProceduralAudio.HasInstance)
                {
                    ProceduralAudio.Instance.SetFanHum(false);
                }
                _instance = null;
            }
            if (targetCapacitor != null)
            {
                targetCapacitor.OnStateChanged -= OnCapacitorStateChanged;
            }
            if (_shockSparkMat != null)
            {
                Destroy(_shockSparkMat);
                _shockSparkMat = null;
            }
        }

        public void Configure(
            FixableCapacitor cap,
            VRSnapRepairTask gpuTask,
            VRSnapRepairTask ramTask,
            FanRotator[] fans,
            Renderer gpuLed,
            Light statusLight)
        {
            targetCapacitor = cap;
            gpuPowerTask = gpuTask;
            ramSeatTask = ramTask;
            controlledFans = fans;
            gpuLedRenderer = gpuLed;
            systemStatusLight = statusLight;
        }

        public void ConfigureExpansion(
            VRCobwebBarrier cobweb,
            VRDustGroupTask latchDust,
            VRDustGroupTask upperDust,
            VRSnapRepairTask upperAux,
            VRScaleModeController scaleCtrl,
            FanRotator[] allControlledFans = null,
            Renderer macroGpuLed = null)
        {
            cobwebBarrier = cobweb;
            ramLatchDustTask = latchDust;
            upperHeatsinkDustTask = upperDust;
            upperAuxPowerTask = upperAux;
            scaleController = scaleCtrl;
            if (allControlledFans != null && allControlledFans.Length > 0)
            {
                controlledFans = allControlledFans;
            }
            macroGpuLedRenderer = macroGpuLed;
        }

        public void SetSealedOrderManager(VRSealedOrderManager mgr)
        {
            sealedOrderManager = mgr;
        }

        public void SetPsuQuestManager(VRPSUQuestManager mgr)
        {
            psuQuestManager = mgr;
        }

        public void SetFrayedCableTask(VRFrayedCableTask task)
        {
            frayedCableTask = task;
        }

        public void SetCleanupManager(VRPostRepairCleanupManager manager)
        {
            cleanupManager = manager;
        }

        public void SetSupplyDropManager(VRSupplyDropManager manager)
        {
            supplyDropManager = manager;
        }

        public void NotifyScaleChanged(PlayerScaleMode mode)
        {
            sealedOrderManager?.ApplyLightingForScale(mode);
            OnStateChanged?.Invoke();
        }

        public void NotifyCobwebCleared(VRCobwebBarrier barrier)
        {
            LastFeedbackMessage = "Проход под GPU расчищен";
            OnStateChanged?.Invoke();
        }

        public void NotifyDustGroupCompleted(VRDustGroupTask task)
        {
            if (task != null)
            {
                LastFeedbackMessage = $"{task.TaskTitle}: очищено";
            }
            OnStateChanged?.Invoke();
        }

        public void SetPowerCut(bool cut)
        {
            if (isPowerCut == cut)
            {
                return;
            }

            isPowerCut = cut;

            if (isPowerCut)
            {
                if (isSystemRunning)
                {
                    isSystemRunning = false;
                    SetFansSpinning(false);
                    ProceduralAudio.Instance.SetFanHum(false);
                }
                LastFeedbackMessage = "БП: ВЫКЛ";
            }
            else
            {
                LastFeedbackMessage = "БП: ВКЛ";
            }

            UpdatePowerVisuals();
            OnStateChanged?.Invoke();
        }

        public void NotifyRepairProgress(string feedback = null, bool isWarning = false)
        {
            if (!string.IsNullOrEmpty(feedback))
            {
                LastFeedbackMessage = feedback;
            }
            else if (AllRepairsComplete)
            {
                LastFeedbackMessage = "Узлы восстановлены";
            }

            OnStateChanged?.Invoke();
        }

        public void TriggerElectricShock(ControllerHand hand)
        {
            TriggerElectricShock(hand, null);
        }

        public bool BlockIfLivePower(Grabbable heldOrTouched, Vector3 sparkWorldPos)
        {
            if (isPowerCut) return false;

            ControllerHand hand = VRHaptics.GetHoldingHand(heldOrTouched);
            TriggerElectricShock(hand, sparkWorldPos);
            if (heldOrTouched != null && heldOrTouched.BeingHeld)
            {
                heldOrTouched.DropItem(false, true);
            }
            return true;
        }

        public static bool IsGrabbableInSnapZone(SnapZone zone, Grabbable part)
        {
            if (zone == null || part == null) return false;

            var triggerZone = zone.GetComponent<GrabbablesInTrigger>();
            if (triggerZone != null && triggerZone.NearbyGrabbables != null && triggerZone.NearbyGrabbables.ContainsValue(part))
            {
                return true;
            }

            return zone.ClosestGrabbable == part;
        }

        public void TriggerElectricShock(ControllerHand hand, Vector3? worldPos)
        {
            if (Time.time - _lastShockTime < 0.75f)
            {
                return;
            }
            _lastShockTime = Time.time;

            if (!isSystemRunning)
            {
                _electricShockCount++;
                OnStateChanged?.Invoke();
            }

            if (hand == ControllerHand.None)
            {
                VRHaptics.PulseBoth(0.95f, 0.9f, 0.35f);
            }
            else
            {
                VRHaptics.Pulse(hand, 0.95f, 0.9f, 0.35f);
            }

            ProceduralAudio.Instance.PlayElectricShock();
            PlayShockVisuals(worldPos);
        }

        private void PlayShockVisuals(Vector3? worldPos)
        {
            EnsureShockVisuals();

            Vector3 sparkPos;
            if (worldPos.HasValue)
            {
                sparkPos = worldPos.Value;
            }
            else if (Camera.main != null)
            {
                sparkPos = Camera.main.transform.position + Camera.main.transform.forward * 0.75f;
            }
            else
            {
                sparkPos = transform.position;
            }

            if (_shockSparks != null)
            {
                _shockSparks.transform.position = sparkPos;
                _shockSparks.Emit(28);
            }

            if (_shockLight != null)
            {
                _shockLight.transform.position = sparkPos;
            }

            if (_shockVisualRoutine != null)
            {
                StopCoroutine(_shockVisualRoutine);
            }
            _shockVisualRoutine = StartCoroutine(ShockFeedbackRoutine());
        }

        private IEnumerator ShockFeedbackRoutine()
        {
            if (_shockLight != null) _shockLight.enabled = true;
            if (_shockFlashGroup != null)
            {
                _shockFlashGroup.gameObject.SetActive(true);
                _shockFlashGroup.alpha = 0.34f;
            }

            const float duration = 0.24f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = 1f - Mathf.Clamp01(elapsed / duration);
                if (_shockFlashGroup != null) _shockFlashGroup.alpha = 0.34f * t * t;
                if (_shockLight != null) _shockLight.intensity = 10f * t;
                yield return null;
            }

            if (_shockFlashGroup != null)
            {
                _shockFlashGroup.alpha = 0f;
                _shockFlashGroup.gameObject.SetActive(false);
            }
            if (_shockLight != null)
            {
                _shockLight.intensity = 0f;
                _shockLight.enabled = false;
            }
            _shockVisualRoutine = null;
        }

        private void EnsureShockVisuals()
        {
            if (_shockSparks == null)
            {
                GameObject sparkGo = new GameObject("VR_Electric_Shock_VFX");
                sparkGo.transform.SetParent(transform, false);

                _shockSparks = sparkGo.AddComponent<ParticleSystem>();
                _shockSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _shockSparks.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.4f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.32f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.35f, 0.85f, 1.0f), new Color(1.0f, 0.92f, 0.35f));
                main.gravityModifier = 0.5f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var emission = _shockSparks.emission;
                emission.enabled = false;

                var shape = _shockSparks.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.08f;

                var psRenderer = sparkGo.GetComponent<ParticleSystemRenderer>();
                if (psRenderer != null)
                {
                    Shader sparkShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");
                    if (sparkShader != null)
                    {
                        _shockSparkMat = new Material(sparkShader);
                        _shockSparkMat.color = new Color(0.55f, 0.92f, 1.0f);
                        psRenderer.sharedMaterial = _shockSparkMat;
                    }
                }

                _shockLight = sparkGo.AddComponent<Light>();
                _shockLight.type = LightType.Point;
                _shockLight.range = 4.5f;
                _shockLight.color = new Color(0.45f, 0.85f, 1.0f);
                _shockLight.shadows = LightShadows.None;
                _shockLight.enabled = false;
            }

            if (_shockFlashGroup == null && Camera.main != null)
            {
                GameObject flashGo = new GameObject("VR_Shock_Flash_Overlay");
                flashGo.transform.SetParent(Camera.main.transform, false);
                flashGo.transform.localPosition = new Vector3(0f, 0f, 0.04f);
                flashGo.transform.localEulerAngles = Vector3.zero;

                var canvas = flashGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = 95;

                _shockFlashGroup = flashGo.AddComponent<CanvasGroup>();
                _shockFlashGroup.interactable = false;
                _shockFlashGroup.blocksRaycasts = false;
                _shockFlashGroup.alpha = 0f;

                var img = flashGo.AddComponent<Image>();
                img.color = new Color(0.45f, 0.85f, 1.0f, 1f);
                img.raycastTarget = false;

                var rt = flashGo.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(0.25f, 0.25f);
                rt.localScale = new Vector3(2f, 2f, 1f);
                flashGo.SetActive(false);
            }
        }

        private VRSaboteurDirector ResolveSaboteurDirector()
        {
            if (_saboteurDirector == null)
            {
                _saboteurDirector = GetComponent<VRSaboteurDirector>();
                if (_saboteurDirector == null)
                {
                    _saboteurDirector = FindFirstObjectByType<VRSaboteurDirector>();
                }
            }
            return _saboteurDirector;
        }

        public void CalculateOrderScore(out int score, out string rank, out int coinsCollected, out int coinsTotal)
        {
            CalculateOrderScore(out score, out rank, out coinsCollected, out coinsTotal, out _, out _);
        }

        public void CalculateOrderScore(
            out int score,
            out string rank,
            out int coinsCollected,
            out int coinsTotal,
            out int botsDisposed,
            out int botsSpawned)
        {
            score = 100;
            if (!IsCobwebCleared) score -= 10;
            if (!IsRamLatchCleaned) score -= 10;
            if (!IsUpperHeatsinkCleaned) score -= 10;
            if (!IsRamSeated) score -= 15;

            score -= _electricShockCount * ElectricShockPenalty;
            score -= _capacitorExplosionCount * CapacitorExplosionPenalty;

            if (_coinManager == null)
            {
                _coinManager = FindFirstObjectByType<VRTransistorCoinManager>();
            }
            coinsCollected = _coinManager != null ? _coinManager.CollectedCount : 0;
            coinsTotal = _coinManager != null ? _coinManager.TotalCount : 0;

            var director = ResolveSaboteurDirector();
            botsDisposed = director != null ? director.DisposedCount : 0;
            botsSpawned = director != null ? director.SpawnedCount : 0;

            // Golden transistors are tracked separately; catching & disposing saboteur bots awards +5 each (max +15 -> 115)
            score += botsDisposed * SaboteurDisposeBonus;
            score = Mathf.Clamp(score, 0, 115);

            if (score >= 105) rank = "S+";
            else if (score >= 100) rank = "S";
            else if (score >= 85) rank = "A";
            else if (score >= 70) rank = "B";
            else rank = "C";
        }

        public bool TryTriggerStartTest(out string message)
        {
            if (isSystemRunning)
            {
                message = "Система уже запущена ✓";
                LastFeedbackMessage = message;
                return true;
            }

            if (isPowerCut)
            {
                message = "Питание БП отключено";
                LastFeedbackMessage = message;
                ProceduralAudio.Instance.PlayErrorBuzz();
                OnStateChanged?.Invoke();
                return false;
            }

            if (psuQuestManager != null && psuQuestManager.HasUnderRatedFuseInstalled())
            {
                psuQuestManager.BlowUnderRatedFuse();
                TriggerElectricShock(ControllerHand.None, psuQuestManager.BlownSlot != null ? psuQuestManager.BlownSlot.ProbeContactPosition : (Vector3?)null);
                message = "Предохранитель перегорел при пуске (слишком малый номинал)!";
                LastFeedbackMessage = message;
                OnStateChanged?.Invoke();
                return false;
            }

            if (psuQuestManager != null && psuQuestManager.HasOverRatedFuseInstalled())
            {
                message = "Опасный номинал предохранителя! Поставь точный номинал.";
                LastFeedbackMessage = message;
                ProceduralAudio.Instance.PlayErrorBuzz();
                VRHaptics.PulseBoth(0.45f, 0.55f, 0.14f);
                OnStateChanged?.Invoke();
                return false;
            }

            if (targetCapacitor != null && targetCapacitor.State == CapacitorState.Repaired && targetCapacitor.IsPolarityReversed)
            {
                _capacitorExplosionCount++;
                targetCapacitor.ExplodeReversedPolarity();
                VRHaptics.PulseBoth(1.0f, 0.95f, 0.35f);
                message = $"ХЛОПОК! Конденсатор впаян обратной полярностью (+ / −)! (−{CapacitorExplosionPenalty} очков)";
                LastFeedbackMessage = message;
                OnStateChanged?.Invoke();
                return false;
            }

            if (!CriticalRepairsComplete)
            {
                var remaining = new List<string>();
                if (!IsCapacitorRepaired) remaining.Add("конденсатор");
                if (!IsGpuPowerPlugged) remaining.Add("питание GPU");
                if (!IsUpperAuxPlugged) remaining.Add("питание 2-го этажа");
                if (!IsPsuCircuitStabilized) remaining.Add("цепь питания БП");
                if (!IsPsuFuseRepaired) remaining.Add("предохранитель БП");
                if (!IsCableTaped)
                {
                    remaining.Add("оголённый провод");
                    frayedCableTask?.EmitShortCircuitBurst();
                }

                message = "Не исправлено: " + string.Join(", ", remaining);
                LastFeedbackMessage = message;
                ProceduralAudio.Instance.PlayErrorBuzz();
                VRHaptics.PulseBoth(0.3f, 0.5f, 0.15f);
                OnStateChanged?.Invoke();
                return false;
            }

            if (!IsCaseCleanedOut)
            {
                var leftovers = cleanupManager.GetRemainingItemNames();
                cleanupManager.HighlightRemainingItems(12f);
                message = "Убери лишнее из ПК: " + string.Join(", ", leftovers);
                LastFeedbackMessage = message;
                ProceduralAudio.Instance.PlayErrorBuzz();
                VRHaptics.PulseBoth(0.4f, 0.5f, 0.16f);
                OnStateChanged?.Invoke();
                return false;
            }

            isSystemRunning = true;
            SetFansSpinning(true);
            UpdatePowerVisuals();
            ProceduralAudio.Instance.PlayBootPostBeep();
            ProceduralAudio.Instance.SetFanHum(true);
            ProceduralAudio.Instance.PlaySuccess();
            VRHaptics.PulseBoth(0.8f, 0.75f, 0.25f);

            var skipped = new List<string>();
            if (!IsCobwebCleared) skipped.Add("паутина под GPU");
            if (!IsRamLatchCleaned) skipped.Add("пыль у защёлки ОЗУ");
            if (!IsUpperHeatsinkCleaned) skipped.Add("пыль на 2-м этаже");
            if (!IsRamSeated) skipped.Add("ОЗУ");

            CalculateOrderScore(out int score, out string rank, out _, out _);
            message = skipped.Count > 0
                ? $"Система запущена | Оценка: {rank} ({score}) (пропущено: {string.Join(", ", skipped)})"
                : $"Система запущена | Оценка: {rank} ({score})";
            LastFeedbackMessage = message;
            OnStateChanged?.Invoke();
            return true;
        }

        private void OnCapacitorStateChanged(CapacitorState state)
        {
            if (state == CapacitorState.Repaired)
            {
                NotifyRepairProgress("Конденсатор заменён");
            }
            else
            {
                OnStateChanged?.Invoke();
            }
        }

        private void SetFansSpinning(bool spin)
        {
            if (controlledFans == null) return;

            foreach (var fan in controlledFans)
            {
                if (fan == null) continue;
                if (spin)
                {
                    fan.StartSpinning();
                }
                else
                {
                    fan.StopSpinning();
                }
            }
        }

        private void UpdatePowerVisuals()
        {
            if (gpuLedRenderer != null && gpuLedRenderer.material != null)
            {
                if (isSystemRunning)
                {
                    gpuLedRenderer.material.EnableKeyword("_EMISSION");
                    gpuLedRenderer.material.SetColor("_EmissionColor", new Color(0.1f, 0.85f, 1.0f) * 2.5f);
                }
                else
                {
                    gpuLedRenderer.material.SetColor("_EmissionColor", Color.black);
                }
            }

            if (macroGpuLedRenderer != null && macroGpuLedRenderer.material != null)
            {
                if (isSystemRunning)
                {
                    macroGpuLedRenderer.material.EnableKeyword("_EMISSION");
                    macroGpuLedRenderer.material.SetColor("_EmissionColor", new Color(0.1f, 0.85f, 1.0f) * 2.5f);
                }
                else
                {
                    macroGpuLedRenderer.material.SetColor("_EmissionColor", Color.black);
                }
            }

            if (systemStatusLight != null)
            {
                systemStatusLight.enabled = true;
                systemStatusLight.color = isSystemRunning
                    ? Color.green
                    : (isPowerCut ? new Color(0.4f, 0.7f, 1f) : Color.red);
            }
        }
    }
}
