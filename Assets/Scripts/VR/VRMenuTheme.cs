using System;
using BNG;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MicroRepair.VR
{
    /// <summary>
    /// Hover + click visual/audio/haptic polish attached to every VR menu Button.
    /// </summary>
    public class VRUIButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private Image targetImage;
        [SerializeField] private Color normalColor = VRMenuTheme.CardBg;
        [SerializeField] private Color hoverColor = VRMenuTheme.CardHoverBg;
        [SerializeField] private float hoverScale = 1.03f;

        private bool _hovered;
        private Vector3 _baseScale = Vector3.one;
        private UnityEngine.UI.Button _button;

        public void Init(Image img, Color normal, Color hover, float scale = 1.03f)
        {
            targetImage = img;
            normalColor = normal;
            hoverColor = hover;
            hoverScale = scale;
            _baseScale = transform.localScale;
            if (targetImage != null) targetImage.color = normalColor;

            if (_button == null) _button = GetComponent<UnityEngine.UI.Button>();
            if (_button != null)
            {
                _button.onClick.RemoveListener(HandleClick);
                _button.onClick.AddListener(HandleClick);
            }
        }

        public void SetColors(Color normal, Color hover)
        {
            normalColor = normal;
            hoverColor = hover;
            if (targetImage != null)
            {
                targetImage.color = _hovered ? hoverColor : normalColor;
            }
        }

        private void Awake()
        {
            _baseScale = transform.localScale;
            _button = GetComponent<UnityEngine.UI.Button>();
            if (_button != null)
            {
                _button.onClick.AddListener(HandleClick);
            }
        }

        private void OnDisable()
        {
            _hovered = false;
            transform.localScale = _baseScale;
            if (targetImage != null) targetImage.color = normalColor;
        }

        private void Update()
        {
            Vector3 target = _hovered ? _baseScale * hoverScale : _baseScale;
            if ((transform.localScale - target).sqrMagnitude > 0.00001f)
            {
                transform.localScale = Vector3.Lerp(transform.localScale, target, Time.unscaledDeltaTime * 16f);
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            if (targetImage != null) targetImage.color = hoverColor;
            ControllerHand hand = VRUISystem.Instance != null ? VRUISystem.Instance.SelectedHand : ControllerHand.Right;
            VRHaptics.Pulse(hand, 0.12f, 0.12f, 0.02f);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            if (targetImage != null) targetImage.color = normalColor;
        }

        private void HandleClick()
        {
            if (ProceduralAudio.HasInstance)
            {
                ProceduralAudio.Instance.PlayClick();
            }
            ControllerHand hand = VRUISystem.Instance != null ? VRUISystem.Instance.SelectedHand : ControllerHand.Right;
            VRHaptics.Pulse(hand, 0.28f, 0.22f, 0.04f);
        }
    }

    /// <summary>
    /// Shared dark-tech VR menu palette, procedural 9-sliced rounded sprite generator,
    /// reusable uGUI widgets, and the shared live-bound Settings panel builder.
    /// </summary>
    public static class VRMenuTheme
    {
        public static readonly Color PanelBg = new Color(0.051f, 0.078f, 0.125f, 1.0f);
        public static readonly Color PanelBorder = new Color(0.145f, 0.255f, 0.365f, 1.0f);
        public static readonly Color CardBg = new Color(0.082f, 0.125f, 0.188f, 1.0f);
        public static readonly Color CardHoverBg = new Color(0.133f, 0.208f, 0.306f, 1.0f);
        public static readonly Color CardSelectedBg = new Color(0.071f, 0.231f, 0.306f, 1.0f);

        public static readonly Color AccentCyan = new Color(0.133f, 0.827f, 0.933f, 1.0f);
        public static readonly Color AccentGreen = new Color(0.133f, 0.773f, 0.369f, 1.0f);
        public static readonly Color AccentGreenHover = new Color(0.196f, 0.847f, 0.435f, 1.0f);
        public static readonly Color AccentAmber = new Color(0.961f, 0.620f, 0.043f, 1.0f);
        public static readonly Color AccentRed = new Color(0.937f, 0.267f, 0.267f, 1.0f);
        public static readonly Color AccentRedSoft = new Color(0.32f, 0.11f, 0.12f, 0.96f);
        public static readonly Color AccentRedSoftHover = new Color(0.45f, 0.14f, 0.16f, 0.98f);

        public static readonly Color TextPrimary = new Color(0.945f, 0.961f, 0.976f, 1.0f);
        public static readonly Color TextMuted = new Color(0.580f, 0.639f, 0.722f, 1.0f);

        private static Sprite _roundedSprite;
        private static Sprite _roundedBorderSprite;
        private static Font _defaultFont;
        private static Material _overlayUiMaterial;

        public static Material OverlayUIMaterial
        {
            get
            {
                if (_overlayUiMaterial == null)
                {
                    _overlayUiMaterial = Resources.Load<Material>("Mat_UI_Overlay");
                    if (_overlayUiMaterial == null)
                    {
                        Shader sh = Shader.Find("Fixiki/UI_Overlay");
                        if (sh != null)
                        {
                            _overlayUiMaterial = new Material(sh)
                            {
                                name = "Mat_UI_Overlay_Runtime",
                                hideFlags = HideFlags.DontUnloadUnusedAsset
                            };
                        }
                    }
                }
                return _overlayUiMaterial;
            }
        }

        public static void ApplyOverlayRendering(Canvas canvas)
        {
            if (canvas == null) return;
            Material mat = OverlayUIMaterial;
            if (mat == null) return;
            var graphics = canvas.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != null)
                {
                    graphics[i].material = mat;
                }
            }
        }

        public static Font DefaultFont
        {
            get
            {
                if (_defaultFont == null)
                {
                    _defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    if (_defaultFont == null) _defaultFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
                }
                return _defaultFont;
            }
        }

        public static Sprite RoundedSprite
        {
            get
            {
                if (_roundedSprite == null || _roundedSprite.texture == null)
                {
                    _roundedSprite = CreateRoundedRectSprite(64, 12f, 0f, false);
                }
                return _roundedSprite;
            }
        }

        public static Sprite RoundedOutlineSprite
        {
            get
            {
                if (_roundedBorderSprite == null || _roundedBorderSprite.texture == null)
                {
                    _roundedBorderSprite = CreateRoundedRectSprite(64, 12f, 2.5f, true);
                }
                return _roundedBorderSprite;
            }
        }

        private static Sprite CreateRoundedRectSprite(int size, float radius, float border, bool outlineOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = outlineOnly ? "VRUI_RoundedOutline" : "VRUI_RoundedFill",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontUnloadUnusedAsset
            };

            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float innerHalf = half - radius - 1f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) - half;
                    float py = (y + 0.5f) - half;
                    float dx = Mathf.Max(Mathf.Abs(px) - innerHalf, 0f);
                    float dy = Mathf.Max(Mathf.Abs(py) - innerHalf, 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - radius;

                    float alpha;
                    if (outlineOnly)
                    {
                        float outer = Mathf.Clamp01(0.5f - dist);
                        float inner = Mathf.Clamp01((dist + border) + 0.5f);
                        alpha = outer * inner;
                    }
                    else
                    {
                        alpha = Mathf.Clamp01(0.5f - dist);
                    }

                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            tex.SetPixels32(pixels);
            tex.Apply();

            float b = radius + 2f;
            var sprite = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(b, b, b, b));
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sprite;
        }

        public static Canvas CreateWorldCanvas(Transform parent, string name, Vector2 pixelSize, float worldWidth)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 10;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3f;

            var raycaster = go.AddComponent<GraphicRaycaster>();
            raycaster.ignoreReversedGraphics = false;

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = pixelSize;
            float s = worldWidth / Mathf.Max(1f, pixelSize.x);
            rt.localScale = new Vector3(s, s, s);

            VRUIInputBridge.RegisterCanvas(canvas);
            return canvas;
        }

        public static RectTransform CreatePanel(
            Transform parent,
            string name,
            Vector2 anchoredPos,
            Vector2 size,
            Color fillColor,
            Color? borderColor = null,
            Vector2? anchor = null,
            bool blockRaycasts = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            Vector2 a = anchor ?? new Vector2(0.5f, 0.5f);
            rt.anchorMin = a;
            rt.anchorMax = a;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = fillColor;
            img.raycastTarget = blockRaycasts;

            if (borderColor.HasValue)
            {
                var borderGo = new GameObject("Border");
                borderGo.transform.SetParent(go.transform, false);
                var brt = borderGo.AddComponent<RectTransform>();
                brt.anchorMin = Vector2.zero;
                brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;

                var bImg = borderGo.AddComponent<Image>();
                bImg.sprite = RoundedOutlineSprite;
                bImg.type = Image.Type.Sliced;
                bImg.color = borderColor.Value;
                bImg.raycastTarget = false;
            }

            return rt;
        }

        public static RectTransform CreateAccentBar(
            Transform parent,
            string name,
            Vector2 anchoredPos,
            Vector2 size,
            Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        public static Text CreateText(
            Transform parent,
            string name,
            string text,
            Vector2 anchoredPos,
            Vector2 size,
            int fontSize,
            Color color,
            TextAnchor align = TextAnchor.MiddleCenter,
            FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var t = go.AddComponent<Text>();
            t.font = DefaultFont;
            t.text = text;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public static UnityEngine.UI.Button CreateButton(
            Transform parent,
            string name,
            string label,
            Vector2 anchoredPos,
            Vector2 size,
            Color normalColor,
            Color hoverColor,
            Color textColor,
            int fontSize,
            Action onClick,
            Color? borderColor = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = normalColor;
            img.raycastTarget = true;

            if (borderColor.HasValue)
            {
                var borderGo = new GameObject("Border");
                borderGo.transform.SetParent(go.transform, false);
                var brt = borderGo.AddComponent<RectTransform>();
                brt.anchorMin = Vector2.zero;
                brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;

                var bImg = borderGo.AddComponent<Image>();
                bImg.sprite = RoundedOutlineSprite;
                bImg.type = Image.Type.Sliced;
                bImg.color = borderColor.Value;
                bImg.raycastTarget = false;
            }

            var btn = go.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            if (onClick != null)
            {
                btn.onClick.AddListener(() => onClick.Invoke());
            }

            var fb = go.AddComponent<VRUIButtonFeedback>();
            fb.Init(img, normalColor, hoverColor);

            var lbl = CreateText(go.transform, "Label", label, Vector2.zero, size - new Vector2(18f, 6f), fontSize, textColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            lbl.raycastTarget = false;

            return btn;
        }

        public static Action BuildSettingsSection(Transform parent, float contentWidth, float topY)
        {
            var session = VRGameSession.Instance;
            float rowH = 52f;
            float gap = 16f;
            float y = topY;

            // Volume slider + -/+ buttons
            CreateText(parent, "Vol_Label", "Громкость", new Vector2(-contentWidth * 0.25f, y), new Vector2(contentWidth * 0.45f, 32f), 21, TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            Text volVal = CreateText(parent, "Vol_Value", $"{Mathf.RoundToInt(session.MasterVolume * 100f)}%", new Vector2(contentWidth * 0.35f, y), new Vector2(120f, 32f), 21, AccentCyan, TextAnchor.MiddleRight, FontStyle.Bold);
            y -= 36f;

            float sliderWidth = contentWidth - 168f;
            var slider = CreateSlider(parent, "Vol_Slider", new Vector2(0f, y), new Vector2(sliderWidth, 34f), session.MasterVolume, v =>
            {
                session.SetMasterVolume(v, saveImmediately: false);
                volVal.text = $"{Mathf.RoundToInt(v * 100f)}%";
            });

            CreateButton(parent, "Vol_Minus", "−", new Vector2(-contentWidth * 0.5f + 30f, y), new Vector2(56f, 44f), CardBg, CardHoverBg, TextPrimary, 26, () =>
            {
                session.SetMasterVolume(session.MasterVolume - 0.1f, saveImmediately: true);
            }, PanelBorder);
            CreateButton(parent, "Vol_Plus", "+", new Vector2(contentWidth * 0.5f - 30f, y), new Vector2(56f, 44f), CardBg, CardHoverBg, TextPrimary, 26, () =>
            {
                session.SetMasterVolume(session.MasterVolume + 0.1f, saveImmediately: true);
            }, PanelBorder);

            y -= 58f;

            // Pomogator Distance slider + -/+ buttons
            CreateText(parent, "PomoDist_Label", "Дистанция Помогатора", new Vector2(-contentWidth * 0.18f, y), new Vector2(contentWidth * 0.62f, 32f), 21, TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            Text pomoDistVal = CreateText(parent, "PomoDist_Value", $"{Mathf.RoundToInt(session.PomogatorDistance * 100f)} см", new Vector2(contentWidth * 0.35f, y), new Vector2(130f, 32f), 21, AccentCyan, TextAnchor.MiddleRight, FontStyle.Bold);
            y -= 36f;

            var pomoDistSlider = CreateSlider(parent, "PomoDist_Slider", new Vector2(0f, y), new Vector2(sliderWidth, 34f), session.PomogatorDistance, v =>
            {
                session.SetPomogatorDistance(v, saveImmediately: false);
                pomoDistVal.text = $"{Mathf.RoundToInt(v * 100f)} см";
            }, VRGameSession.MinPomogatorDistance, VRGameSession.MaxPomogatorDistance);

            CreateButton(parent, "PomoDist_Minus", "−", new Vector2(-contentWidth * 0.5f + 30f, y), new Vector2(56f, 44f), CardBg, CardHoverBg, TextPrimary, 26, () =>
            {
                session.SetPomogatorDistance(session.PomogatorDistance - 0.05f, saveImmediately: true);
            }, PanelBorder);
            CreateButton(parent, "PomoDist_Plus", "+", new Vector2(contentWidth * 0.5f - 30f, y), new Vector2(56f, 44f), CardBg, CardHoverBg, TextPrimary, 26, () =>
            {
                session.SetPomogatorDistance(session.PomogatorDistance + 0.05f, saveImmediately: true);
            }, PanelBorder);

            y -= 64f;

            // Turn Mode
            var turnRefresh = CreateSegmentedRow(parent, "Turn_Row", "Поворот", y, contentWidth,
                new[] { "Стандартный", "Плавный" },
                () => session.TurnMode == RotationMechanic.Snap ? 0 : 1,
                idx => session.SetTurnMode(idx == 0 ? RotationMechanic.Snap : RotationMechanic.Smooth),
                out _);
            y -= (rowH + gap);

            // Snap Angle (active when TurnMode == Snap, dimmed when Smooth)
            var snapRefresh = CreateSegmentedRow(parent, "Snap_Row", "Шаг поворота", y, contentWidth,
                new[] { "30°", "45°", "60°" },
                () => session.SnapAngle < 38f ? 0 : (session.SnapAngle > 52f ? 2 : 1),
                idx => session.SetSnapAngle(idx == 0 ? 30f : (idx == 2 ? 60f : 45f)),
                out Action<bool> setSnapInteractable);
            y -= (rowH + gap);

            // Smooth Turn Speed (active when TurnMode == Smooth, dimmed when Snap)
            var smoothSpeedRefresh = CreateSegmentedRow(parent, "SmoothSpeed_Row", "Скорость поворота", y, contentWidth,
                new[] { "45°/с", "80°/с", "120°/с" },
                () => session.SmoothTurnSpeed < 62f ? 0 : (session.SmoothTurnSpeed > 100f ? 2 : 1),
                idx => session.SetSmoothTurnSpeed(idx == 0 ? 45f : (idx == 2 ? 120f : 80f)),
                out Action<bool> setSmoothSpeedInteractable);
            y -= (rowH + gap);

            // Start Location
            var startRefresh = CreateSegmentedRow(parent, "Start_Row", "Старт заказа", y, contentWidth,
                new[] { "Мастерская", "Внутри ПК" },
                () => session.StartInsidePc ? 1 : 0,
                idx => session.SetStartInsidePc(idx == 1),
                out _);

            Action refreshAll = () =>
            {
                if (volVal == null || slider == null) return;
                volVal.text = $"{Mathf.RoundToInt(session.MasterVolume * 100f)}%";
                slider.SetValueWithoutNotify(session.MasterVolume);
                if (pomoDistVal != null && pomoDistSlider != null)
                {
                    pomoDistVal.text = $"{Mathf.RoundToInt(session.PomogatorDistance * 100f)} см";
                    pomoDistSlider.SetValueWithoutNotify(session.PomogatorDistance);
                }
                turnRefresh();
                snapRefresh();
                setSnapInteractable?.Invoke(session.TurnMode == RotationMechanic.Snap);
                smoothSpeedRefresh();
                setSmoothSpeedInteractable?.Invoke(session.TurnMode == RotationMechanic.Smooth);
                startRefresh();
            };

            refreshAll();
            return refreshAll;
        }

        private static UnityEngine.UI.Slider CreateSlider(
            Transform parent,
            string name,
            Vector2 anchoredPos,
            Vector2 size,
            float initialValue,
            Action<float> onChanged,
            float minValue = 0f,
            float maxValue = 1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            // Background track
            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(go.transform, false);
            var bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.28f);
            bgRt.anchorMax = new Vector2(1f, 0.72f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.sprite = RoundedSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = CardBg;

            // Fill area
            var fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(go.transform, false);
            var faRt = fillArea.AddComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.28f);
            faRt.anchorMax = new Vector2(1f, 0.72f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = Vector2.zero;

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(fillArea.transform, false);
            var fillRt = fillGo.AddComponent<RectTransform>();
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            var fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = RoundedSprite;
            fillImg.type = Image.Type.Sliced;
            fillImg.color = AccentCyan;

            // Handle slide area
            var handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(go.transform, false);
            var haRt = handleArea.AddComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(10f, 0f);
            haRt.offsetMax = new Vector2(-10f, 0f);

            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(handleArea.transform, false);
            var hRt = handleGo.AddComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(26f, 34f);
            var hImg = handleGo.AddComponent<Image>();
            hImg.sprite = RoundedSprite;
            hImg.type = Image.Type.Sliced;
            hImg.color = TextPrimary;

            var slider = go.AddComponent<UnityEngine.UI.Slider>();
            slider.fillRect = fillRt;
            slider.handleRect = hRt;
            slider.targetGraphic = hImg;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = minValue;
            slider.maxValue = maxValue;
            slider.SetValueWithoutNotify(Mathf.Clamp(initialValue, minValue, maxValue));
            slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));

            return slider;
        }

        private static Action CreateSegmentedRow(
            Transform parent,
            string name,
            string label,
            float y,
            float contentWidth,
            string[] options,
            Func<int> getSelectedIndex,
            Action<int> onSelect,
            out Action<bool> setInteractable)
        {
            var rowGo = new GameObject(name);
            rowGo.transform.SetParent(parent, false);
            var rowRt = rowGo.AddComponent<RectTransform>();
            rowRt.anchoredPosition = new Vector2(0f, y);
            rowRt.sizeDelta = new Vector2(contentWidth, 48f);
            var rowGroup = rowGo.AddComponent<CanvasGroup>();

            float labelW = contentWidth * 0.42f;
            CreateText(rowGo.transform, name + "_Label", label, new Vector2(-contentWidth * 0.5f + labelW * 0.5f, 0f), new Vector2(labelW, 40f), 20, TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);

            float areaW = contentWidth * 0.56f;
            float areaCenterX = contentWidth * 0.5f - areaW * 0.5f;
            float gap = 8f;
            float btnW = (areaW - gap * (options.Length - 1)) / options.Length;

            var buttons = new UnityEngine.UI.Button[options.Length];
            var feedbacks = new VRUIButtonFeedback[options.Length];

            Action refresh = null;
            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                float bx = areaCenterX - areaW * 0.5f + btnW * 0.5f + i * (btnW + gap);
                var btn = CreateButton(rowGo.transform, name + "_Opt_" + i, options[i], new Vector2(bx, 0f), new Vector2(btnW, 44f),
                    CardBg, CardHoverBg, TextPrimary, 18, () =>
                    {
                        onSelect?.Invoke(idx);
                        refresh?.Invoke();
                    }, PanelBorder);
                var optTxt = btn.GetComponentInChildren<Text>();
                if (optTxt != null)
                {
                    optTxt.resizeTextForBestFit = true;
                    optTxt.resizeTextMinSize = 13;
                    optTxt.resizeTextMaxSize = 18;
                    optTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
                    optTxt.verticalOverflow = VerticalWrapMode.Truncate;
                }
                buttons[i] = btn;
                feedbacks[i] = btn.GetComponent<VRUIButtonFeedback>();
            }

            refresh = () =>
            {
                int sel = getSelectedIndex();
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] == null) continue;
                    bool active = i == sel;
                    if (feedbacks[i] != null)
                    {
                        feedbacks[i].SetColors(
                            active ? CardSelectedBg : CardBg,
                            active ? new Color(0.09f, 0.30f, 0.40f, 0.99f) : CardHoverBg);
                    }
                    var txt = buttons[i].GetComponentInChildren<Text>();
                    if (txt != null)
                    {
                        txt.color = active ? AccentCyan : TextMuted;
                    }
                }
            };

            setInteractable = interactable =>
            {
                if (rowGroup != null)
                {
                    rowGroup.alpha = interactable ? 1f : 0.4f;
                    rowGroup.interactable = interactable;
                    rowGroup.blocksRaycasts = interactable;
                }
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] != null) buttons[i].interactable = interactable;
                }
            };

            return refresh;
        }
    }
}
