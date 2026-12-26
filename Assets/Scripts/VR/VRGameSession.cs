using System;
using System.Collections;
using BNG;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MicroRepair.VR
{
    public enum OrderPreset
    {
        StandardOpen = 0,
        SealedWarranty = 1,
        RandomOrder = 2
    }

    /// <summary>
    /// Persistent DontDestroyOnLoad session manager holding player settings,
    /// chosen order preset, career stats, and smooth faded scene transitions
    /// between HubScene and SampleScene.
    /// </summary>
    public class VRGameSession : MonoBehaviour
    {
        public const string HubSceneName = "HubScene";
        public const string RepairSceneName = "SampleScene";

        private const string PrefMasterVolume = "Fixiki_MasterVolume";
        private const string PrefPomogatorDistance = "Fixiki_PomogatorDistance";
        private const string PrefTurnMode = "Fixiki_TurnMode";
        private const string PrefSnapAngle = "Fixiki_SnapAngle";
        private const string PrefSmoothTurnSpeed = "Fixiki_SmoothTurnSpeed";
        private const string PrefLocomotionMode = "Fixiki_LocomotionMode";
        private const string PrefStartInsidePc = "Fixiki_StartInsidePc";
        private const string PrefCompletedOrders = "Fixiki_CompletedOrders";
        private const string PrefBestScore = "Fixiki_BestScore";
        private const string PrefBestRank = "Fixiki_BestRank";
        private const string PrefTotalTransistors = "Fixiki_TotalTransistors";

        public const float MinPomogatorDistance = 0.35f;
        public const float MaxPomogatorDistance = 1.10f;
        public const float DefaultPomogatorDistance = 0.55f;
        public const float MinSmoothTurnSpeed = 30f;
        public const float MaxSmoothTurnSpeed = 160f;
        public const float DefaultSmoothTurnSpeed = 80f;

        private static VRGameSession _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            _instance = null;
        }

        public static bool HasInstance => _instance != null;
        public static VRGameSession Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindFirstObjectByType<VRGameSession>();
                    if (_instance == null)
                    {
                        var go = new GameObject("VR_Game_Session");
                        _instance = go.AddComponent<VRGameSession>();
                        if (Application.isPlaying)
                        {
                            DontDestroyOnLoad(go);
                        }
                    }
                }
                return _instance;
            }
        }

        [Header("Runtime Order Selection")]
        [SerializeField] private OrderPreset selectedPreset = OrderPreset.SealedWarranty;
        [SerializeField] private int forcedPsuSeed = -1;
        [SerializeField] private bool hasExplicitOrderSelection;

        private float _masterVolume = 0.85f;
        private float _pomogatorDistance = DefaultPomogatorDistance;
        private RotationMechanic _turnMode = RotationMechanic.Snap;
        private float _snapAngle = 45f;
        private float _smoothTurnSpeed = DefaultSmoothTurnSpeed;
        private LocomotionType _locomotionMode = LocomotionType.SmoothLocomotion;
        private bool _startInsidePc;

        private int _completedOrders;
        private int _bestScore;
        private string _bestRank = "—";
        private int _totalTransistors;

        private bool _isLoadingScene;
        private bool _prefsDirty;
        private float _prefsSaveAt;

        public OrderPreset SelectedPreset => selectedPreset;
        public int ForcedPsuSeed => forcedPsuSeed;
        public bool HasExplicitOrderSelection => hasExplicitOrderSelection;
        public bool IsLoadingScene => _isLoadingScene;

        public float MasterVolume => _masterVolume;
        public float PomogatorDistance => _pomogatorDistance;
        public RotationMechanic TurnMode => _turnMode;
        public float SnapAngle => _snapAngle;
        public float SmoothTurnSpeed => _smoothTurnSpeed;
        public LocomotionType LocomotionMode => _locomotionMode;
        public bool StartInsidePc => _startInsidePc;

        public int CompletedOrders => _completedOrders;
        public int BestScore => _bestScore;
        public string BestRank => string.IsNullOrEmpty(_bestRank) ? "—" : _bestRank;
        public int TotalTransistors => _totalTransistors;

        public event Action OnSettingsChanged;
        public event Action OnStatsChanged;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                enabled = false;
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }
            _instance = this;
            if (Application.isPlaying)
            {
                DontDestroyOnLoad(gameObject);
            }
            LoadPrefs();
            ApplyMasterVolume();
        }

        private void OnEnable()
        {
            if (_instance != this) return;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void Update()
        {
            if (_prefsDirty && Time.unscaledTime >= _prefsSaveAt)
            {
                FlushDirtyPrefs();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus) FlushDirtyPrefs();
        }

        private void OnApplicationQuit()
        {
            FlushDirtyPrefs();
        }

        private void FlushDirtyPrefs()
        {
            if (!_prefsDirty) return;
            _prefsDirty = false;
            PlayerPrefs.Save();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                FlushDirtyPrefs();
                _instance = null;
            }
        }

        private void Start()
        {
            ApplySettingsToActiveScene();
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (_instance != this) return;
            _isLoadingScene = false;
            ApplySettingsToActiveScene();
            StartCoroutine(ApplySettingsNextFrame());
        }

        private IEnumerator ApplySettingsNextFrame()
        {
            yield return null;
            ApplySettingsToActiveScene();
        }

        public string GetCurrentOrderDisplayName()
        {
            return GetOrderDisplayName(selectedPreset);
        }

        public static string GetOrderDisplayName(OrderPreset preset)
        {
            switch (preset)
            {
                case OrderPreset.StandardOpen: return "Стандартный ремонт (Без пломб)";
                case OrderPreset.SealedWarranty: return "Гарантийный ПК (С пломбами)";
                case OrderPreset.RandomOrder: return "Случайный заказ";
                default: return "Заказ";
            }
        }

        public void SetOrderSelection(OrderPreset preset, int psuSeed = -1)
        {
            selectedPreset = preset;
            forcedPsuSeed = psuSeed;
            hasExplicitOrderSelection = true;
        }

        public void SetMasterVolume(float volume, bool saveImmediately = true)
        {
            _masterVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(PrefMasterVolume, _masterVolume);
            if (saveImmediately)
            {
                _prefsDirty = false;
                PlayerPrefs.Save();
            }
            else
            {
                _prefsDirty = true;
                _prefsSaveAt = Time.unscaledTime + 0.5f;
            }
            ApplyMasterVolume();
            OnSettingsChanged?.Invoke();
        }

        public void SetPomogatorDistance(float distanceMeters, bool saveImmediately = true)
        {
            _pomogatorDistance = Mathf.Clamp(distanceMeters, MinPomogatorDistance, MaxPomogatorDistance);
            PlayerPrefs.SetFloat(PrefPomogatorDistance, _pomogatorDistance);
            if (saveImmediately)
            {
                _prefsDirty = false;
                PlayerPrefs.Save();
            }
            else
            {
                _prefsDirty = true;
                _prefsSaveAt = Time.unscaledTime + 0.5f;
            }
            ApplyPomogatorDistance();
            OnSettingsChanged?.Invoke();
        }

        public void SetTurnMode(RotationMechanic mode)
        {
            _turnMode = mode;
            PlayerPrefs.SetInt(PrefTurnMode, (int)_turnMode);
            PlayerPrefs.Save();
            ApplySettingsToActiveScene();
            OnSettingsChanged?.Invoke();
        }

        public void SetSnapAngle(float angle)
        {
            _snapAngle = Mathf.Clamp(angle, 15f, 90f);
            PlayerPrefs.SetFloat(PrefSnapAngle, _snapAngle);
            PlayerPrefs.Save();
            ApplySettingsToActiveScene();
            OnSettingsChanged?.Invoke();
        }

        public void SetSmoothTurnSpeed(float degreesPerSecond)
        {
            _smoothTurnSpeed = Mathf.Clamp(degreesPerSecond, MinSmoothTurnSpeed, MaxSmoothTurnSpeed);
            PlayerPrefs.SetFloat(PrefSmoothTurnSpeed, _smoothTurnSpeed);
            PlayerPrefs.Save();
            ApplySettingsToActiveScene();
            OnSettingsChanged?.Invoke();
        }

        public void SetLocomotionMode(LocomotionType mode)
        {
            _locomotionMode = mode;
            PlayerPrefs.SetInt(PrefLocomotionMode, (int)_locomotionMode);
            PlayerPrefs.Save();
            ApplySettingsToActiveScene();
            OnSettingsChanged?.Invoke();
        }

        public void SetStartInsidePc(bool insidePc)
        {
            _startInsidePc = insidePc;
            PlayerPrefs.SetInt(PrefStartInsidePc, insidePc ? 1 : 0);
            PlayerPrefs.Save();
            OnSettingsChanged?.Invoke();
        }

        public void ApplySettingsToActiveScene()
        {
            ApplyMasterVolume();
            ApplyPomogatorDistance();

            var rotation = FindFirstObjectByType<PlayerRotation>(FindObjectsInactive.Include);
            if (rotation != null)
            {
                rotation.RotationType = _turnMode;
                rotation.SnapRotationAmount = _snapAngle;
                rotation.SmoothTurnSpeed = _smoothTurnSpeed;
            }

            var loco = FindFirstObjectByType<LocomotionManager>(FindObjectsInactive.Include);
            if (loco != null)
            {
                loco.DefaultLocomotion = LocomotionType.SmoothLocomotion;
                loco.LoadLocomotionFromPrefs = false;
                if (loco.locomotionToggleInput != null)
                {
                    loco.locomotionToggleInput.Clear();
                }
                if (loco.LocomotionToggleAction != null && loco.LocomotionToggleAction.action != null)
                {
                    loco.LocomotionToggleAction.action.performed -= loco.OnLocomotionToggle;
                    loco.LocomotionToggleAction = null;
                }
                if (Application.isPlaying)
                {
                    loco.ChangeLocomotion(LocomotionType.SmoothLocomotion, false);
                }
            }
        }

        public void RecordOrderCompletion(int score, string rank, int transistorsCollected)
        {
            _completedOrders++;
            if (score > _bestScore)
            {
                _bestScore = score;
            }
            if (RankValue(rank) > RankValue(_bestRank))
            {
                _bestRank = rank;
            }
            _totalTransistors += Mathf.Max(0, transistorsCollected);

            PlayerPrefs.SetInt(PrefCompletedOrders, _completedOrders);
            PlayerPrefs.SetInt(PrefBestScore, _bestScore);
            PlayerPrefs.SetString(PrefBestRank, _bestRank);
            PlayerPrefs.SetInt(PrefTotalTransistors, _totalTransistors);
            PlayerPrefs.Save();
            OnStatsChanged?.Invoke();
        }

        public void ResetStats()
        {
            _completedOrders = 0;
            _bestScore = 0;
            _bestRank = "—";
            _totalTransistors = 0;

            PlayerPrefs.SetInt(PrefCompletedOrders, 0);
            PlayerPrefs.SetInt(PrefBestScore, 0);
            PlayerPrefs.SetString(PrefBestRank, "—");
            PlayerPrefs.SetInt(PrefTotalTransistors, 0);
            PlayerPrefs.Save();
            OnStatsChanged?.Invoke();
        }

        public void StartOrder(OrderPreset preset, int psuSeed = -1)
        {
            SetOrderSelection(preset, psuSeed);
            LoadSceneWithFade(RepairSceneName);
        }

        public void RestartCurrentOrder()
        {
            LoadSceneWithFade(RepairSceneName);
        }

        public void ReturnToHub()
        {
            LoadSceneWithFade(HubSceneName);
        }

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void LoadSceneWithFade(string sceneName)
        {
            if (_isLoadingScene) return;
            FlushDirtyPrefs();
            _isLoadingScene = true;
            Time.timeScale = 1f;

            if (ProceduralAudio.HasInstance)
            {
                ProceduralAudio.Instance.StopAllLoops();
            }

            StartCoroutine(FadeAndLoadRoutine(sceneName));
        }

        private IEnumerator FadeAndLoadRoutine(string sceneName)
        {
            var fader = FindFirstObjectByType<ScreenFader>();
            if (fader != null)
            {
                fader.DoFadeIn();
                yield return new WaitForSecondsRealtime(0.28f);
            }

            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (op == null)
            {
                _isLoadingScene = false;
                if (fader != null) fader.DoFadeOut();
                yield break;
            }
            while (!op.isDone)
            {
                yield return null;
            }
            _isLoadingScene = false;
        }

        private void ApplyMasterVolume()
        {
            AudioListener.volume = _masterVolume;
        }

        private void ApplyPomogatorDistance()
        {
            var pomogator = FindFirstObjectByType<VRPomogator>(FindObjectsInactive.Include);
            if (pomogator != null)
            {
                pomogator.SetFaceDistance(_pomogatorDistance);
            }
        }

        private void LoadPrefs()
        {
            _masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMasterVolume, 0.85f));
            _pomogatorDistance = Mathf.Clamp(PlayerPrefs.GetFloat(PrefPomogatorDistance, DefaultPomogatorDistance), MinPomogatorDistance, MaxPomogatorDistance);
            _turnMode = (RotationMechanic)PlayerPrefs.GetInt(PrefTurnMode, (int)RotationMechanic.Snap);
            _snapAngle = Mathf.Clamp(PlayerPrefs.GetFloat(PrefSnapAngle, 45f), 15f, 90f);
            _smoothTurnSpeed = Mathf.Clamp(PlayerPrefs.GetFloat(PrefSmoothTurnSpeed, DefaultSmoothTurnSpeed), MinSmoothTurnSpeed, MaxSmoothTurnSpeed);
            _locomotionMode = LocomotionType.SmoothLocomotion;
            _startInsidePc = PlayerPrefs.GetInt(PrefStartInsidePc, 0) == 1;

            _completedOrders = PlayerPrefs.GetInt(PrefCompletedOrders, 0);
            _bestScore = PlayerPrefs.GetInt(PrefBestScore, 0);
            _bestRank = PlayerPrefs.GetString(PrefBestRank, "—");
            _totalTransistors = PlayerPrefs.GetInt(PrefTotalTransistors, 0);
        }

        private static int RankValue(string rank)
        {
            switch (rank)
            {
                case "S+": return 5;
                case "S": return 4;
                case "A": return 3;
                case "B": return 2;
                case "C": return 1;
                default: return 0;
            }
        }
    }
}
