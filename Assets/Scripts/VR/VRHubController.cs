using System;
using UnityEngine;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Builds and drives the 3-wing angled VR Service Center Terminal in HubScene.unity:
    /// Left Wing: Master profile & persisted stats (+ trophy transistors).
    /// Center Wing: Order selection cards, PSU seed selector, Start Order & Quit.
    /// Right Wing: Shared live-bound VR/audio/comfort Settings.
    /// </summary>
    public class VRHubController : MonoBehaviour
    {
        [Header("Terminal Anchor")]
        [SerializeField] private Transform terminalMountRoot;
        [SerializeField] private GameObject[] trophyTransistors;

        private Canvas _leftCanvas;
        private Canvas _centerCanvas;
        private Canvas _rightCanvas;

        private Text _statOrdersText;
        private Text _statBestRankText;
        private Text _statBestScoreText;
        private Text _statCoinsText;
        private Text _resetBtnLabel;
        private bool _confirmResetPending;
        private float _confirmResetUntil;

        private OrderPreset _selectedPreset = OrderPreset.SealedWarranty;
        private int _selectedPsuSeed = -1;

        private Image[] _orderCardBgs;
        private Image[] _orderCardBorders;
        private VRUIButtonFeedback[] _orderCardFeedbacks;
        private UnityEngine.UI.Button[] _seedButtons;
        private VRUIButtonFeedback[] _seedFeedbacks;
        private Text[] _seedLabels;

        private Action _refreshSettingsUi;
        private bool _built;

        private void Awake()
        {
            if (terminalMountRoot == null) terminalMountRoot = transform;
        }

        private void OnEnable()
        {
            var session = VRGameSession.Instance;
            session.OnSettingsChanged += HandleSettingsChanged;
            session.OnStatsChanged += RefreshStatsAndTrophies;
        }

        private void OnDisable()
        {
            if (VRGameSession.HasInstance)
            {
                VRGameSession.Instance.OnSettingsChanged -= HandleSettingsChanged;
                VRGameSession.Instance.OnStatsChanged -= RefreshStatsAndTrophies;
            }
        }

        private void Start()
        {
            var session = VRGameSession.Instance;
            _selectedPreset = session.SelectedPreset;
            _selectedPsuSeed = session.ForcedPsuSeed;

            EnsureTerminalBuilt();
            RefreshOrderSelectionVisuals();
            RefreshStatsAndTrophies();
            _refreshSettingsUi?.Invoke();
            session.ApplySettingsToActiveScene();
        }

        private void Update()
        {
            if (_confirmResetPending && Time.unscaledTime > _confirmResetUntil)
            {
                _confirmResetPending = false;
                if (_resetBtnLabel != null) _resetBtnLabel.text = "СБРОСИТЬ СТАТИСТИКУ";
            }
        }

        private void OnDestroy()
        {
            if (_leftCanvas != null) VRUIInputBridge.UnregisterCanvas(_leftCanvas);
            if (_centerCanvas != null) VRUIInputBridge.UnregisterCanvas(_centerCanvas);
            if (_rightCanvas != null) VRUIInputBridge.UnregisterCanvas(_rightCanvas);
        }

        public void SetTrophyTransistors(GameObject[] trophies)
        {
            trophyTransistors = trophies;
            RefreshStatsAndTrophies();
        }

        public void SelectOrderPreset(OrderPreset preset)
        {
            if (VRGameSession.HasInstance && VRGameSession.Instance.IsLoadingScene) return;
            _selectedPreset = preset;
            VRGameSession.Instance.SetOrderSelection(_selectedPreset, _selectedPsuSeed);
            RefreshOrderSelectionVisuals();
        }

        public void SelectPsuSeed(int seed)
        {
            if (VRGameSession.HasInstance && VRGameSession.Instance.IsLoadingScene) return;
            _selectedPsuSeed = seed;
            VRGameSession.Instance.SetOrderSelection(_selectedPreset, _selectedPsuSeed);
            RefreshOrderSelectionVisuals();
        }

        public void StartSelectedOrder()
        {
            VRGameSession.Instance.StartOrder(_selectedPreset, _selectedPsuSeed);
        }

        public void QuitApplication()
        {
            VRGameSession.Instance.QuitGame();
        }

        public void EnsureTerminalBuilt()
        {
            if (_built) return;
            _built = true;

            // Clear any stale runtime placeholder children
            for (int i = terminalMountRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(terminalMountRoot.GetChild(i).gameObject);
            }

            // WorldSpace Canvases face -Z (front normal toward player at -Z looking +Z)
            _centerCanvas = VRMenuTheme.CreateWorldCanvas(terminalMountRoot, "Hub_Canvas_Center", new Vector2(1060f, 780f), 1.58f);
            _centerCanvas.transform.localPosition = new Vector3(0f, 1.48f, 0f);
            _centerCanvas.transform.localRotation = Quaternion.identity;
            BuildCenterWing(_centerCanvas.transform);

            _leftCanvas = VRMenuTheme.CreateWorldCanvas(terminalMountRoot, "Hub_Canvas_Left", new Vector2(560f, 720f), 0.86f);
            _leftCanvas.transform.localPosition = new Vector3(-1.21f, 1.46f, -0.22f);
            _leftCanvas.transform.localRotation = Quaternion.Euler(0f, -26f, 0f);
            BuildLeftWing(_leftCanvas.transform);

            _rightCanvas = VRMenuTheme.CreateWorldCanvas(terminalMountRoot, "Hub_Canvas_Right", new Vector2(640f, 720f), 0.96f);
            _rightCanvas.transform.localPosition = new Vector3(1.26f, 1.46f, -0.24f);
            _rightCanvas.transform.localRotation = Quaternion.Euler(0f, 26f, 0f);
            BuildRightWing(_rightCanvas.transform);
        }

        private void BuildCenterWing(Transform root)
        {
            VRMenuTheme.CreatePanel(root, "BG", Vector2.zero, new Vector2(1060f, 780f), VRMenuTheme.PanelBg, VRMenuTheme.PanelBorder, blockRaycasts: true);
            VRMenuTheme.CreateAccentBar(root, "TopAccent", new Vector2(0f, 386f), new Vector2(1010f, 6f), VRMenuTheme.AccentCyan);

            VRMenuTheme.CreateText(root, "Subtitle", "СЕРВИСНЫЙ ЦЕНТР  •  ВЫБОР ЗАКАЗА", new Vector2(0f, 326f), new Vector2(960f, 44f), 26, VRMenuTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);

            // 3 order cards side-by-side
            OrderPreset[] presets = { OrderPreset.StandardOpen, OrderPreset.SealedWarranty, OrderPreset.RandomOrder };
            string[] titles = { "СТАНДАРТНЫЙ\nРЕМОНТ", "ГАРАНТИЙНЫЙ\nРЕМОНТ", "СЛУЧАЙНЫЙ\nЗАКАЗ" };
            Color[] accentCols = { VRMenuTheme.AccentGreen, VRMenuTheme.AccentAmber, VRMenuTheme.AccentCyan };
            string[] descs =
            {
                "Открытый корпус.\nСветло внутри.\nОЗУ ставится вручную\nпрямо на верстаке.",
                "Закрытая крышка.\nВнутри темно — нужен\nфонарик. ОЗУ через\nфлаг, урну и лебёдку.",
                "Случайный тип корпуса\nи случайная схема\nстабилизатора питания\nвнутри БП."
            };

            _orderCardBgs = new Image[3];
            _orderCardBorders = new Image[3];
            _orderCardFeedbacks = new VRUIButtonFeedback[3];

            float cardW = 308f;
            float cardH = 350f;
            float cardGap = 24f;
            float cardY = 90f;

            for (int i = 0; i < 3; i++)
            {
                OrderPreset preset = presets[i];
                float cx = (i - 1) * (cardW + cardGap);

                var cardGo = new GameObject("OrderCard_" + preset);
                cardGo.transform.SetParent(root, false);
                var crt = cardGo.AddComponent<RectTransform>();
                crt.anchoredPosition = new Vector2(cx, cardY);
                crt.sizeDelta = new Vector2(cardW, cardH);

                var bg = cardGo.AddComponent<Image>();
                bg.sprite = VRMenuTheme.RoundedSprite;
                bg.type = Image.Type.Sliced;
                bg.color = VRMenuTheme.CardBg;
                bg.raycastTarget = true;

                var borderGo = new GameObject("Border");
                borderGo.transform.SetParent(cardGo.transform, false);
                var brt = borderGo.AddComponent<RectTransform>();
                brt.anchorMin = Vector2.zero;
                brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;
                var borderImg = borderGo.AddComponent<Image>();
                borderImg.sprite = VRMenuTheme.RoundedOutlineSprite;
                borderImg.type = Image.Type.Sliced;
                borderImg.color = VRMenuTheme.PanelBorder;
                borderImg.raycastTarget = false;

                VRMenuTheme.CreateAccentBar(cardGo.transform, "Stripe", new Vector2(0f, cardH * 0.5f - 10f), new Vector2(cardW - 36f, 6f), accentCols[i]);

                // Title moved inside the colored pill frame
                var headerPill = VRMenuTheme.CreatePanel(cardGo.transform, "HeaderPill", new Vector2(0f, 96f), new Vector2(cardW - 32f, 84f), new Color(accentCols[i].r * 0.22f, accentCols[i].g * 0.22f, accentCols[i].b * 0.22f, 0.96f), accentCols[i]);
                Color titleColor = Color.Lerp(accentCols[i], Color.white, 0.35f);
                VRMenuTheme.CreateText(headerPill, "TitleTxt", titles[i], Vector2.zero, new Vector2(cardW - 44f, 76f), 22, titleColor, TextAnchor.MiddleCenter, FontStyle.Bold);

                VRMenuTheme.CreateText(cardGo.transform, "Desc", descs[i], new Vector2(0f, -54f), new Vector2(cardW - 32f, 168f), 21, VRMenuTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Normal);

                var btn = cardGo.AddComponent<UnityEngine.UI.Button>();
                btn.targetGraphic = bg;
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() => SelectOrderPreset(preset));

                var fb = cardGo.AddComponent<VRUIButtonFeedback>();
                fb.Init(bg, VRMenuTheme.CardBg, VRMenuTheme.CardHoverBg, 1.025f);

                _orderCardBgs[i] = bg;
                _orderCardBorders[i] = borderImg;
                _orderCardFeedbacks[i] = fb;
            }

            // PSU Seed selector bar
            VRMenuTheme.CreatePanel(root, "SeedBar", new Vector2(0f, -168f), new Vector2(972f, 80f), VRMenuTheme.CardBg, VRMenuTheme.PanelBorder);
            VRMenuTheme.CreateText(root, "SeedLabel", "Схема стабилизатора БП:", new Vector2(-280f, -168f), new Vector2(360f, 40f), 20, VRMenuTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);

            int[] seedVals = { -1, 0, 1, 2, 3, 4 };
            string[] seedNames = { "Авто", "1", "2", "3", "4", "5" };
            _seedButtons = new UnityEngine.UI.Button[seedVals.Length];
            _seedFeedbacks = new VRUIButtonFeedback[seedVals.Length];
            _seedLabels = new Text[seedVals.Length];

            float sxStart = 12f;
            for (int i = 0; i < seedVals.Length; i++)
            {
                int val = seedVals[i];
                float bw = i == 0 ? 110f : 68f;
                float bx = i == 0 ? sxStart : sxStart + 96f + (i - 1) * 78f;
                var b = VRMenuTheme.CreateButton(root, "Seed_" + seedNames[i], seedNames[i], new Vector2(bx, -168f), new Vector2(bw, 48f),
                    VRMenuTheme.PanelBg, VRMenuTheme.CardHoverBg, VRMenuTheme.TextPrimary, 19, () => SelectPsuSeed(val), VRMenuTheme.PanelBorder);
                _seedButtons[i] = b;
                _seedFeedbacks[i] = b.GetComponent<VRUIButtonFeedback>();
                _seedLabels[i] = b.GetComponentInChildren<Text>();
            }

            // Action row
            VRMenuTheme.CreateButton(
                root,
                "Btn_StartOrder",
                "▶   НАЧАТЬ ЗАКАЗ",
                new Vector2(-115f, -296f),
                new Vector2(680f, 92f),
                VRMenuTheme.AccentGreen,
                VRMenuTheme.AccentGreenHover,
                new Color(0.03f, 0.10f, 0.05f, 1f),
                32,
                StartSelectedOrder);

            VRMenuTheme.CreateButton(
                root,
                "Btn_Quit",
                "ВЫХОД",
                new Vector2(368f, -296f),
                new Vector2(236f, 92f),
                VRMenuTheme.AccentRedSoft,
                VRMenuTheme.AccentRedSoftHover,
                VRMenuTheme.TextPrimary,
                24,
                QuitApplication,
                VRMenuTheme.AccentRed);
        }

        private void BuildLeftWing(Transform root)
        {
            VRMenuTheme.CreatePanel(root, "BG", Vector2.zero, new Vector2(560f, 720f), VRMenuTheme.PanelBg, VRMenuTheme.PanelBorder, blockRaycasts: true);
            VRMenuTheme.CreateAccentBar(root, "TopAccent", new Vector2(0f, 356f), new Vector2(510f, 6f), VRMenuTheme.AccentAmber);

            VRMenuTheme.CreateText(root, "Header", "ПРОФИЛЬ МАСТЕРА", new Vector2(0f, 294f), new Vector2(500f, 48f), 28, VRMenuTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);

            // Best Rank hero badge
            var rankCard = VRMenuTheme.CreatePanel(root, "RankCard", new Vector2(0f, 152f), new Vector2(484f, 166f), VRMenuTheme.CardBg, VRMenuTheme.PanelBorder);
            VRMenuTheme.CreateText(rankCard, "RankTitle", "ЛУЧШИЙ РАНГ", new Vector2(0f, 46f), new Vector2(420f, 30f), 18, VRMenuTheme.TextMuted, TextAnchor.MiddleCenter, FontStyle.Bold);
            _statBestRankText = VRMenuTheme.CreateText(rankCard, "RankValue", "—", new Vector2(0f, -14f), new Vector2(420f, 96f), 74, VRMenuTheme.AccentAmber, TextAnchor.MiddleCenter, FontStyle.Bold);

            _statOrdersText = CreateStatRow(root, "Orders", "Выполнено заказов", 12f, VRMenuTheme.AccentCyan);
            _statBestScoreText = CreateStatRow(root, "Score", "Лучший счёт", -78f, VRMenuTheme.AccentGreen);
            _statCoinsText = CreateStatRow(root, "Coins", "Золотые транзисторы", -168f, VRMenuTheme.AccentAmber);

            var resetBtn = VRMenuTheme.CreateButton(root, "Btn_ResetStats", "СБРОСИТЬ СТАТИСТИКУ", new Vector2(0f, -278f), new Vector2(484f, 60f),
                VRMenuTheme.CardBg, VRMenuTheme.AccentRedSoft, VRMenuTheme.TextMuted, 18, HandleResetStatsClicked, VRMenuTheme.PanelBorder);
            _resetBtnLabel = resetBtn.GetComponentInChildren<Text>();
        }

        private void BuildRightWing(Transform root)
        {
            VRMenuTheme.CreatePanel(root, "BG", Vector2.zero, new Vector2(640f, 720f), VRMenuTheme.PanelBg, VRMenuTheme.PanelBorder, blockRaycasts: true);
            VRMenuTheme.CreateAccentBar(root, "TopAccent", new Vector2(0f, 356f), new Vector2(590f, 6f), VRMenuTheme.AccentCyan);

            VRMenuTheme.CreateText(root, "Header", "НАСТРОЙКИ", new Vector2(0f, 294f), new Vector2(560f, 48f), 28, VRMenuTheme.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);

            _refreshSettingsUi = VRMenuTheme.BuildSettingsSection(root, 556f, 222f);
        }

        private Text CreateStatRow(Transform root, string id, string label, float y, Color valColor)
        {
            var card = VRMenuTheme.CreatePanel(root, "Stat_" + id, new Vector2(0f, y), new Vector2(484f, 74f), VRMenuTheme.CardBg, VRMenuTheme.PanelBorder);
            VRMenuTheme.CreateText(card, "Label", label, new Vector2(-58f, 0f), new Vector2(320f, 40f), 20, VRMenuTheme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            return VRMenuTheme.CreateText(card, "Val", "0", new Vector2(158f, 0f), new Vector2(120f, 44f), 28, valColor, TextAnchor.MiddleRight, FontStyle.Bold);
        }

        private void HandleResetStatsClicked()
        {
            if (!_confirmResetPending)
            {
                _confirmResetPending = true;
                _confirmResetUntil = Time.unscaledTime + 3.0f;
                if (_resetBtnLabel != null) _resetBtnLabel.text = "НАЖМИ ЕЩЁ РАЗ ДЛЯ СБРОСА";
                return;
            }

            _confirmResetPending = false;
            if (_resetBtnLabel != null) _resetBtnLabel.text = "СБРОСИТЬ СТАТИСТИКУ";
            VRGameSession.Instance.ResetStats();
        }

        private void HandleSettingsChanged()
        {
            _refreshSettingsUi?.Invoke();
        }

        private void RefreshStatsAndTrophies()
        {
            var session = VRGameSession.Instance;
            if (_statOrdersText != null) _statOrdersText.text = session.CompletedOrders.ToString();
            if (_statBestScoreText != null) _statBestScoreText.text = session.BestScore > 0 ? session.BestScore.ToString() : "—";
            if (_statCoinsText != null) _statCoinsText.text = session.TotalTransistors.ToString();
            if (_statBestRankText != null)
            {
                _statBestRankText.text = session.BestRank;
                _statBestRankText.color = (session.BestRank == "S+" || session.BestRank == "S") ? VRMenuTheme.AccentAmber
                    : session.BestRank == "A" ? VRMenuTheme.AccentGreen
                    : session.BestRank == "B" ? VRMenuTheme.AccentCyan
                    : VRMenuTheme.TextPrimary;
            }

            if (trophyTransistors != null)
            {
                for (int i = 0; i < trophyTransistors.Length; i++)
                {
                    if (trophyTransistors[i] != null)
                    {
                        trophyTransistors[i].SetActive(i < session.TotalTransistors);
                    }
                }
            }
        }

        private void RefreshOrderSelectionVisuals()
        {
            if (_orderCardBgs != null)
            {
                OrderPreset[] presets = { OrderPreset.StandardOpen, OrderPreset.SealedWarranty, OrderPreset.RandomOrder };
                Color[] accents = { VRMenuTheme.AccentGreen, VRMenuTheme.AccentAmber, VRMenuTheme.AccentCyan };

                for (int i = 0; i < presets.Length && i < _orderCardBgs.Length; i++)
                {
                    bool selected = presets[i] == _selectedPreset;
                    if (_orderCardFeedbacks[i] != null)
                    {
                        _orderCardFeedbacks[i].SetColors(
                            selected ? VRMenuTheme.CardSelectedBg : VRMenuTheme.CardBg,
                            selected ? new Color(0.09f, 0.30f, 0.40f, 0.99f) : VRMenuTheme.CardHoverBg);
                    }
                    if (_orderCardBorders[i] != null)
                    {
                        _orderCardBorders[i].color = selected ? accents[i] : VRMenuTheme.PanelBorder;
                    }
                }
            }

            if (_seedButtons != null)
            {
                int[] seedVals = { -1, 0, 1, 2, 3, 4 };
                for (int i = 0; i < seedVals.Length && i < _seedButtons.Length; i++)
                {
                    bool active = seedVals[i] == _selectedPsuSeed;
                    if (_seedFeedbacks[i] != null)
                    {
                        _seedFeedbacks[i].SetColors(
                            active ? VRMenuTheme.CardSelectedBg : VRMenuTheme.PanelBg,
                            active ? new Color(0.09f, 0.30f, 0.40f, 0.99f) : VRMenuTheme.CardHoverBg);
                    }
                    if (_seedLabels[i] != null)
                    {
                        _seedLabels[i].color = active ? VRMenuTheme.AccentCyan : VRMenuTheme.TextMuted;
                    }
                }
            }
        }
    }
}
