using System;
using System.Collections;
using System.Collections.Generic;
using BNG;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Handles in-game floating VR Pause / Settings menu (B/Y in VR, Esc/M on PC),
    /// the post-boot Order Complete overlay (with stats saving & replay/hub buttons),
    /// and the wall-mounted Workshop terminal inside SampleScene.unity.
    /// </summary>
    public class VRInGameMenuController : MonoBehaviour
    {
        [Header("Wall Terminal Mount (Optional)")]
        [SerializeField] private Transform wallTerminalMount;

        private Canvas _pauseCanvas;
        private Vector3 _pauseFloatingScale = Vector3.one;
        private Vector3 _pauseWallScale = Vector3.one;
        private GameObject _pauseMainView;
        private GameObject _pauseSettingsView;
        private Text _pauseOrderSubtitle;
        private Action _refreshSettingsUi;

        private Canvas _completeCanvas;
        private Text _completeRankText;
        private Text _completeScoreText;
        private Text _completeBotsText;
        private Text _completeCoinsText;
        private Text _completeSkippedText;

        private Canvas _wallCanvas;
        private Text _wallOrderText;

        private PCRepairGameManager _mgr;
        private bool _isPauseOpen;
        private bool _completionHandled;
        private bool _hasCompletionSnapshot;
        private int _snapScore;
        private string _snapRank;
        private int _snapCoins;
        private int _snapTotalCoins;
        private int _snapBotsDisposed;
        private int _snapBotsSpawned;
        private float _lastToggleTime = -10f;
        private Coroutine _completeDelayRoutine;

        public bool IsPauseOpen => _isPauseOpen;
        public bool IsCompleteOverlayOpen => _completeCanvas != null && _completeCanvas.gameObject.activeSelf;

        private void OnEnable()
        {
            var session = VRGameSession.Instance;
            session.OnSettingsChanged += HandleSettingsChanged;
            BindManagerEvents();
        }

        private void OnDisable()
        {
            if (VRGameSession.HasInstance)
            {
                VRGameSession.Instance.OnSettingsChanged -= HandleSettingsChanged;
            }
            if (_mgr != null)
            {
                _mgr.OnStateChanged -= HandleGameStateChanged;
            }
            if (_completeDelayRoutine != null)
            {
                StopCoroutine(_completeDelayRoutine);
                _completeDelayRoutine = null;
            }
            VRUIInputBridge.SetTemporaryAlwaysShowPointer(false);
        }

        private void Start()
        {
            BindManagerEvents();

            VRGameSession.Instance.ApplySettingsToActiveScene();
            BuildPauseCanvas();
            BuildCompleteCanvas();
            if (wallTerminalMount != null)
            {
                BuildWallTerminal(wallTerminalMount);
            }
            RefreshWallOrderLabel();
        }

        private void BindManagerEvents()
        {
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            if (_mgr != null)
            {
                _mgr.OnStateChanged -= HandleGameStateChanged;
                _mgr.OnStateChanged += HandleGameStateChanged;
            }
        }

        private void Update()
        {
            if (WasPauseTogglePressed() && Time.unscaledTime - _lastToggleTime > 0.25f)
            {
                _lastToggleTime = Time.unscaledTime;
                if (_isPauseOpen)
                {
                    ClosePauseMenu();
                }
                else
                {
                    OpenPauseMenu(openSettingsDirectly: false);
                }
            }
        }

        private void OnDestroy()
        {
            if (_pauseCanvas != null) VRUIInputBridge.UnregisterCanvas(_pauseCanvas);
            if (_completeCanvas != null) VRUIInputBridge.UnregisterCanvas(_completeCanvas);
            if (_wallCanvas != null) VRUIInputBridge.UnregisterCanvas(_wallCanvas);
            VRUIInputBridge.SetTemporaryAlwaysShowPointer(false);
        }

        public void ConfigureWallTerminalMount(Transform mount)
        {
            wallTerminalMount = mount;
        }

        public void OpenPauseMenu(bool openSettingsDirectly = false, bool anchorToWallTerminal = false)
        {
            if (_pauseCanvas == null) BuildPauseCanvas();
            if (_completeCanvas != null && _completeCanvas.gameObject.activeSelf)
            {
                _completeCanvas.gameObject.SetActive(false);
            }

            if (anchorToWallTerminal && wallTerminalMount != null && wallTerminalMount.gameObject.activeInHierarchy)
            {
                _pauseCanvas.transform.position = wallTerminalMount.position
                    - wallTerminalMount.forward * 0.025f
                    + wallTerminalMount.up * 0.06f;
                _pauseCanvas.transform.rotation = wallTerminalMount.rotation;
                _pauseCanvas.transform.localScale = _pauseWallScale;
            }
            else
            {
                _pauseCanvas.transform.localScale = _pauseFloatingScale;
                PlaceCanvasInFrontOfCamera(_pauseCanvas.transform, 1.35f, -0.04f);
            }
            _pauseCanvas.gameObject.SetActive(true);
            if (_wallCanvas != null) _wallCanvas.gameObject.SetActive(false);
            _isPauseOpen = true;

            if (_pauseOrderSubtitle != null)
            {
                _pauseOrderSubtitle.text = VRGameSession.Instance.GetCurrentOrderDisplayName();
            }
            ShowPauseView(settings: openSettingsDirectly);
            VRUIInputBridge.RegisterCanvas(_pauseCanvas);
            VRUIInputBridge.SetTemporaryAlwaysShowPointer(true);
            ProceduralAudio.Instance.PlayClick();
        }

        public void ClosePauseMenu()
        {
            if (_pauseCanvas != null) _pauseCanvas.gameObject.SetActive(false);
            _isPauseOpen = false;
            if (_wallCanvas != null && !IsCompleteOverlayOpen) _wallCanvas.gameObject.SetActive(true);
            VRUIInputBridge.SetTemporaryAlwaysShowPointer(IsPauseOpen || IsCompleteOverlayOpen);
        }

        public void ShowPauseView(bool settings)
        {
            if (_pauseMainView != null) _pauseMainView.SetActive(!settings);
            if (_pauseSettingsView != null) _pauseSettingsView.SetActive(settings);
            if (settings) _refreshSettingsUi?.Invoke();
        }

        public void DismissCompleteOverlay()
        {
            if (_completeCanvas != null) _completeCanvas.gameObject.SetActive(false);
            if (_wallCanvas != null && !_isPauseOpen) _wallCanvas.gameObject.SetActive(true);
            VRUIInputBridge.SetTemporaryAlwaysShowPointer(IsPauseOpen || IsCompleteOverlayOpen);
        }

        public void ShowOrderCompleteOverlayNow()
        {
            if (_mgr == null) _mgr = PCRepairGameManager.Instance;
            if (_mgr == null) return;
            if (_completeCanvas == null) BuildCompleteCanvas();

            int score, coins, totalCoins, botsDisposed, botsSpawned;
            string rank;
            if (_hasCompletionSnapshot)
            {
                score = _snapScore;
                rank = _snapRank;
                coins = _snapCoins;
                totalCoins = _snapTotalCoins;
                botsDisposed = _snapBotsDisposed;
                botsSpawned = _snapBotsSpawned;
            }
            else
            {
                _mgr.CalculateOrderScore(out score, out rank, out coins, out totalCoins, out botsDisposed, out botsSpawned);
            }

            var skipped = new List<string>();
            if (!_mgr.IsCobwebCleared) skipped.Add("паутина под GPU");
            if (!_mgr.IsRamLatchCleaned) skipped.Add("пыль у защёлки ОЗУ");
            if (!_mgr.IsUpperHeatsinkCleaned) skipped.Add("пыль на 2-м этаже");
            if (!_mgr.IsRamSeated) skipped.Add("ОЗУ");

            var penalties = new List<string>();
            if (_mgr.CapacitorExplosionCount > 0)
            {
                int dmg = _mgr.CapacitorExplosionCount * PCRepairGameManager.CapacitorExplosionPenalty;
                penalties.Add($"взрыв конд. ×{_mgr.CapacitorExplosionCount} (−{dmg})");
            }
            if (_mgr.ElectricShockCount > 0)
            {
                int dmg = _mgr.ElectricShockCount * PCRepairGameManager.ElectricShockPenalty;
                penalties.Add($"удар током ×{_mgr.ElectricShockCount} (−{dmg})");
            }

            if (_completeRankText != null)
            {
                _completeRankText.text = rank;
                _completeRankText.color = (rank == "S+" || rank == "S") ? VRMenuTheme.AccentAmber
                    : rank == "A" ? VRMenuTheme.AccentGreen
                    : rank == "B" ? VRMenuTheme.AccentCyan
                    : VRMenuTheme.TextPrimary;
            }
            if (_completeScoreText != null) _completeScoreText.text = score > 100 ? $"100 / 100 (+{score - 100})" : $"{score} / 100";
            if (_completeBotsText != null)
            {
                int botBonus = botsDisposed * PCRepairGameManager.SaboteurDisposeBonus;
                _completeBotsText.text = botBonus > 0
                    ? $"{botsDisposed} / {botsSpawned} (+{botBonus})"
                    : $"{botsDisposed} / {botsSpawned}";
                _completeBotsText.color = botsDisposed > 0 ? VRMenuTheme.AccentGreen : VRMenuTheme.TextMuted;
            }
            if (_completeCoinsText != null) _completeCoinsText.text = $"{coins} / {totalCoins}";
            if (_completeSkippedText != null)
            {
                if (skipped.Count == 0 && penalties.Count == 0)
                {
                    _completeSkippedText.text = "Все задачи выполнены без штрафов!";
                    _completeSkippedText.color = VRMenuTheme.AccentGreen;
                }
                else
                {
                    var parts = new List<string>(2);
                    if (penalties.Count > 0) parts.Add($"Штрафы: {string.Join(", ", penalties)}");
                    if (skipped.Count > 0) parts.Add($"Пропущено: {string.Join(", ", skipped)}");
                    _completeSkippedText.text = string.Join("\n", parts);
                    _completeSkippedText.color = penalties.Count > 0 ? new Color(1.0f, 0.56f, 0.36f, 1f) : VRMenuTheme.AccentAmber;
                }
            }

            ClosePauseMenu();
            if (_wallCanvas != null) _wallCanvas.gameObject.SetActive(false);
            PlaceCanvasInFrontOfCamera(_completeCanvas.transform, 1.35f, -0.02f);
            _completeCanvas.gameObject.SetActive(true);
            VRUIInputBridge.RegisterCanvas(_completeCanvas);
            VRUIInputBridge.SetTemporaryAlwaysShowPointer(true);
        }

        private void HandleGameStateChanged()
        {
            RefreshWallOrderLabel();
            if (_mgr == null || _completionHandled || !_mgr.IsSystemRunning) return;

            _completionHandled = true;
            _mgr.CalculateOrderScore(out _snapScore, out _snapRank, out _snapCoins, out _snapTotalCoins, out _snapBotsDisposed, out _snapBotsSpawned);
            _hasCompletionSnapshot = true;
            VRGameSession.Instance.RecordOrderCompletion(_snapScore, _snapRank, _snapCoins);

            if (_completeDelayRoutine != null) StopCoroutine(_completeDelayRoutine);
            _completeDelayRoutine = StartCoroutine(ShowCompleteAfterDelay(2.8f));
        }

        private IEnumerator ShowCompleteAfterDelay(float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            ShowOrderCompleteOverlayNow();
            _completeDelayRoutine = null;
        }

        private void HandleSettingsChanged()
        {
            _refreshSettingsUi?.Invoke();
        }

        private void RefreshWallOrderLabel()
        {
            if (_wallOrderText == null) return;
            string orderName = _mgr != null && _mgr.IsSealedOrder
                ? "ГАРАНТИЙНЫЙ ПК  •  С ПЛОМБАМИ"
                : "СТАНДАРТНЫЙ ПК  •  БЕЗ ПЛОМБ";
            _wallOrderText.text = orderName;
        }

        private void BuildPauseCanvas()
        {
            _pauseCanvas = VRMenuTheme.CreateWorldCanvas(transform, "VR_Pause_Canvas", new Vector2(780f, 700f), 1.18f);
            _pauseCanvas.sortingOrder = 50;
            _pauseFloatingScale = _pauseCanvas.transform.localScale;
            _pauseWallScale = _pauseFloatingScale * (0.98f / 1.18f);

            var bg = VRMenuTheme.CreatePanel(_pauseCanvas.transform, "BG", Vector2.zero, new Vector2(780f, 700f), VRMenuTheme.PanelBg, VRMenuTheme.PanelBorder, blockRaycasts: true);
            VRMenuTheme.CreateAccentBar(bg, "TopAccent", new Vector2(0f, 346f), new Vector2(720f, 6f), VRMenuTheme.AccentCyan);

            // Main View
            var mainGo = new GameObject("MainView");
            mainGo.transform.SetParent(bg, false);
            var mrt = mainGo.AddComponent<RectTransform>();
            mrt.anchorMin = Vector2.zero; mrt.anchorMax = Vector2.one; mrt.offsetMin = Vector2.zero; mrt.offsetMax = Vector2.zero;
            _pauseMainView = mainGo;

            VRMenuTheme.CreateText(mainGo.transform, "Title", "ПАУЗА", new Vector2(0f, 278f), new Vector2(680f, 60f), 42, VRMenuTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            _pauseOrderSubtitle = VRMenuTheme.CreateText(mainGo.transform, "Sub", VRGameSession.Instance.GetCurrentOrderDisplayName(), new Vector2(0f, 226f), new Vector2(680f, 34f), 20, VRMenuTheme.AccentCyan, TextAnchor.MiddleCenter, FontStyle.Bold);

            VRMenuTheme.CreateButton(mainGo.transform, "Btn_Resume", "▶   ПРОДОЛЖИТЬ", new Vector2(0f, 134f), new Vector2(580f, 74f),
                VRMenuTheme.AccentGreen, VRMenuTheme.AccentGreenHover, new Color(0.03f, 0.10f, 0.05f, 1f), 26, ClosePauseMenu);

            VRMenuTheme.CreateButton(mainGo.transform, "Btn_Restart", "↻   НАЧАТЬ ЗАНОВО", new Vector2(0f, 44f), new Vector2(580f, 70f),
                VRMenuTheme.CardBg, VRMenuTheme.CardHoverBg, VRMenuTheme.TextPrimary, 24, () => VRGameSession.Instance.RestartCurrentOrder(), VRMenuTheme.AccentAmber);

            VRMenuTheme.CreateButton(mainGo.transform, "Btn_Settings", "⚙   НАСТРОЙКИ", new Vector2(0f, -44f), new Vector2(580f, 70f),
                VRMenuTheme.CardBg, VRMenuTheme.CardHoverBg, VRMenuTheme.TextPrimary, 24, () => ShowPauseView(settings: true), VRMenuTheme.PanelBorder);

            VRMenuTheme.CreateButton(mainGo.transform, "Btn_Hub", "⌂   ВЕРНУТЬСЯ В ХАБ", new Vector2(0f, -132f), new Vector2(580f, 70f),
                VRMenuTheme.CardSelectedBg, new Color(0.09f, 0.30f, 0.40f, 0.99f), VRMenuTheme.AccentCyan, 24, () => VRGameSession.Instance.ReturnToHub(), VRMenuTheme.AccentCyan);

            VRMenuTheme.CreateButton(mainGo.transform, "Btn_Quit", "✕   ВЫЙТИ ИЗ ИГРЫ", new Vector2(0f, -234f), new Vector2(580f, 64f),
                VRMenuTheme.AccentRedSoft, VRMenuTheme.AccentRedSoftHover, VRMenuTheme.TextPrimary, 22, () => VRGameSession.Instance.QuitGame(), VRMenuTheme.AccentRed);

            // Settings View
            var setGo = new GameObject("SettingsView");
            setGo.transform.SetParent(bg, false);
            var srt = setGo.AddComponent<RectTransform>();
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one; srt.offsetMin = Vector2.zero; srt.offsetMax = Vector2.zero;
            _pauseSettingsView = setGo;

            VRMenuTheme.CreateText(setGo.transform, "Title", "НАСТРОЙКИ", new Vector2(0f, 286f), new Vector2(680f, 52f), 36, VRMenuTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            _refreshSettingsUi = VRMenuTheme.BuildSettingsSection(setGo.transform, 640f, 212f);

            VRMenuTheme.CreateButton(setGo.transform, "Btn_Back", "←   НАЗАД", new Vector2(0f, -280f), new Vector2(400f, 64f),
                VRMenuTheme.CardBg, VRMenuTheme.CardHoverBg, VRMenuTheme.TextPrimary, 22, () => ShowPauseView(settings: false), VRMenuTheme.PanelBorder);

            setGo.SetActive(false);
            _pauseCanvas.gameObject.SetActive(false);
        }

        private void BuildCompleteCanvas()
        {
            _completeCanvas = VRMenuTheme.CreateWorldCanvas(transform, "VR_OrderComplete_Canvas", new Vector2(820f, 620f), 1.22f);
            _completeCanvas.sortingOrder = 55;

            var bg = VRMenuTheme.CreatePanel(_completeCanvas.transform, "BG", Vector2.zero, new Vector2(820f, 620f), VRMenuTheme.PanelBg, VRMenuTheme.AccentGreen, blockRaycasts: true);
            VRMenuTheme.CreateAccentBar(bg, "TopAccent", new Vector2(0f, 306f), new Vector2(760f, 6f), VRMenuTheme.AccentGreen);

            VRMenuTheme.CreateText(bg, "Title", "ЗАКАЗ ВЫПОЛНЕН!", new Vector2(0f, 240f), new Vector2(740f, 62f), 42, VRMenuTheme.AccentGreen, TextAnchor.MiddleCenter, FontStyle.Bold);

            // Rank & Stats row
            var rankCard = VRMenuTheme.CreatePanel(bg, "RankCard", new Vector2(-220f, 84f), new Vector2(240f, 180f), VRMenuTheme.CardBg, VRMenuTheme.PanelBorder);
            VRMenuTheme.CreateText(rankCard, "Lbl", "РАНГ", new Vector2(0f, 54f), new Vector2(200f, 28f), 18, VRMenuTheme.TextMuted, TextAnchor.MiddleCenter, FontStyle.Bold);
            _completeRankText = VRMenuTheme.CreateText(rankCard, "Val", "S", new Vector2(0f, -12f), new Vector2(200f, 108f), 84, VRMenuTheme.AccentAmber, TextAnchor.MiddleCenter, FontStyle.Bold);

            var scoreCard = VRMenuTheme.CreatePanel(bg, "ScoreCard", new Vector2(128f, 147f), new Vector2(400f, 54f), VRMenuTheme.CardBg, VRMenuTheme.PanelBorder);
            VRMenuTheme.CreateText(scoreCard, "Lbl", "Счёт", new Vector2(-92f, 0f), new Vector2(176f, 34f), 20, VRMenuTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            _completeScoreText = VRMenuTheme.CreateText(scoreCard, "Val", "100 / 100", new Vector2(88f, 0f), new Vector2(192f, 34f), 23, VRMenuTheme.AccentCyan, TextAnchor.MiddleRight, FontStyle.Bold);

            var botsCard = VRMenuTheme.CreatePanel(bg, "BotsCard", new Vector2(128f, 84f), new Vector2(400f, 54f), VRMenuTheme.CardBg, VRMenuTheme.PanelBorder);
            VRMenuTheme.CreateText(botsCard, "Lbl", "Вредители", new Vector2(-92f, 0f), new Vector2(176f, 34f), 20, VRMenuTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            _completeBotsText = VRMenuTheme.CreateText(botsCard, "Val", "0 / 0", new Vector2(88f, 0f), new Vector2(192f, 34f), 23, VRMenuTheme.AccentGreen, TextAnchor.MiddleRight, FontStyle.Bold);

            var coinsCard = VRMenuTheme.CreatePanel(bg, "CoinsCard", new Vector2(128f, 21f), new Vector2(400f, 54f), VRMenuTheme.CardBg, VRMenuTheme.PanelBorder);
            VRMenuTheme.CreateText(coinsCard, "Lbl", "Транзисторы", new Vector2(-92f, 0f), new Vector2(176f, 34f), 20, VRMenuTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            _completeCoinsText = VRMenuTheme.CreateText(coinsCard, "Val", "0 / 3", new Vector2(88f, 0f), new Vector2(192f, 34f), 23, VRMenuTheme.AccentAmber, TextAnchor.MiddleRight, FontStyle.Bold);

            _completeSkippedText = VRMenuTheme.CreateText(bg, "Skipped", "Все задачи выполнены без штрафов!", new Vector2(0f, -58f), new Vector2(740f, 68f), 18, VRMenuTheme.AccentGreen, TextAnchor.MiddleCenter, FontStyle.Bold);

            VRMenuTheme.CreateButton(bg, "Btn_Replay", "↻   ПРОЙТИ ЕЩЁ РАЗ", new Vector2(-176f, -156f), new Vector2(336f, 78f),
                VRMenuTheme.AccentGreen, VRMenuTheme.AccentGreenHover, new Color(0.03f, 0.10f, 0.05f, 1f), 23, () => VRGameSession.Instance.RestartCurrentOrder());

            VRMenuTheme.CreateButton(bg, "Btn_Hub", "⌂   В ХАБ", new Vector2(176f, -156f), new Vector2(336f, 78f),
                VRMenuTheme.CardSelectedBg, new Color(0.09f, 0.30f, 0.40f, 0.99f), VRMenuTheme.AccentCyan, 24, () => VRGameSession.Instance.ReturnToHub(), VRMenuTheme.AccentCyan);

            VRMenuTheme.CreateButton(bg, "Btn_Dismiss", "ЗАКРЫТЬ И ОСМОТРЕТЬ ПК", new Vector2(0f, -242f), new Vector2(440f, 52f),
                VRMenuTheme.CardBg, VRMenuTheme.CardHoverBg, VRMenuTheme.TextMuted, 18, DismissCompleteOverlay, VRMenuTheme.PanelBorder);

            _completeCanvas.gameObject.SetActive(false);
        }

        private void BuildWallTerminal(Transform mount)
        {
            for (int i = mount.childCount - 1; i >= 0; i--)
            {
                Destroy(mount.GetChild(i).gameObject);
            }

            _wallCanvas = VRMenuTheme.CreateWorldCanvas(mount, "Workshop_Wall_Canvas", new Vector2(620f, 380f), 0.86f);
            _wallCanvas.transform.localPosition = Vector3.zero;
            _wallCanvas.transform.localRotation = Quaternion.identity;

            var bg = VRMenuTheme.CreatePanel(_wallCanvas.transform, "BG", Vector2.zero, new Vector2(620f, 380f), VRMenuTheme.PanelBg, VRMenuTheme.PanelBorder, blockRaycasts: true);
            VRMenuTheme.CreateAccentBar(bg, "TopAccent", new Vector2(0f, 186f), new Vector2(580f, 5f), VRMenuTheme.AccentCyan);

            VRMenuTheme.CreateText(bg, "Title", "ТЕРМИНАЛ ЗАКАЗА", new Vector2(0f, 134f), new Vector2(560f, 44f), 26, VRMenuTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            _wallOrderText = VRMenuTheme.CreateText(bg, "Order", "ЗАКАЗ", new Vector2(0f, 84f), new Vector2(560f, 34f), 19, VRMenuTheme.AccentAmber, TextAnchor.MiddleCenter, FontStyle.Bold);

            VRMenuTheme.CreateButton(bg, "Btn_WallRestart", "↻   РЕСТАРТ", new Vector2(-148f, -14f), new Vector2(268f, 76f),
                VRMenuTheme.CardBg, VRMenuTheme.CardHoverBg, VRMenuTheme.TextPrimary, 22, () => VRGameSession.Instance.RestartCurrentOrder(), VRMenuTheme.AccentAmber);

            VRMenuTheme.CreateButton(bg, "Btn_WallSettings", "⚙   НАСТРОЙКИ", new Vector2(148f, -14f), new Vector2(268f, 76f),
                VRMenuTheme.CardBg, VRMenuTheme.CardHoverBg, VRMenuTheme.TextPrimary, 22, () => OpenPauseMenu(openSettingsDirectly: true, anchorToWallTerminal: true), VRMenuTheme.PanelBorder);

            VRMenuTheme.CreateButton(bg, "Btn_WallHub", "⌂   В ХАБ  (ВЫБОР ЗАКАЗА)", new Vector2(0f, -112f), new Vector2(564f, 76f),
                VRMenuTheme.CardSelectedBg, new Color(0.09f, 0.30f, 0.40f, 0.99f), VRMenuTheme.AccentCyan, 23, () => VRGameSession.Instance.ReturnToHub(), VRMenuTheme.AccentCyan);
        }

        private void PlaceCanvasInFrontOfCamera(Transform canvasTr, float distance, float yOffset)
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 flatFwd = cam.transform.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            float safeDistance = distance;
            int wallMask = Physics.DefaultRaycastLayers & ~(1 << 10); // Ignore Layer 10 (Grabbable items)
            if (Physics.SphereCast(cam.transform.position, 0.12f, flatFwd, out RaycastHit hit, distance, wallMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != null && !hit.transform.IsChildOf(cam.transform.root))
                {
                    safeDistance = Mathf.Clamp(hit.distance - 0.14f, 0.38f, distance);
                }
            }

            // Terminal_Bezel has no collider; keep floating menus strictly in front of it when facing the stand
            if (wallTerminalMount != null && wallTerminalMount.gameObject.activeInHierarchy)
            {
                Vector3 toTerm = wallTerminalMount.position - cam.transform.position;
                Vector3 toTermFlat = new Vector3(toTerm.x, 0f, toTerm.z);
                float proj = Vector3.Dot(toTermFlat, flatFwd);
                float lateral = (toTermFlat - flatFwd * proj).magnitude;
                if (proj > 0.25f && proj < safeDistance + 0.15f && lateral < 0.72f && Mathf.Abs(toTerm.y) < 0.75f)
                {
                    safeDistance = Mathf.Clamp(proj - 0.14f, 0.38f, safeDistance);
                }
            }

            Vector3 pos = cam.transform.position + flatFwd * safeDistance;
            pos.y = cam.transform.position.y + yOffset;
            canvasTr.position = pos;
            // WorldSpace Canvas front face is -Z, so LookRotation(awayFromCamera) shows readable unmirrored UI
            canvasTr.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);
        }

        private static bool WasPauseTogglePressed()
        {
            if (InputBridge.Instance != null)
            {
                if (InputBridge.Instance.BButtonDown || InputBridge.Instance.YButtonDown)
                {
                    return true;
                }
            }
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null)
            {
                if (UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame ||
                    UnityEngine.InputSystem.Keyboard.current.mKey.wasPressedThisFrame)
                {
                    return true;
                }
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.M))
            {
                return true;
            }
#endif
            return false;
        }
    }
}
