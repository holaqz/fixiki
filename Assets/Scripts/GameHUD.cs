using UnityEngine;

namespace MicroRepair
{
    public class GameHUD : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerInteraction interaction;
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private FixableCapacitor targetCapacitor;

        private Texture2D _whiteTexture;
        private Texture2D _panelTexture;
        private GUIStyle _hintStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _stepStyle;
        private GUIStyle _toolStyle;
        private GUIStyle _toolActiveStyle;
        private GUIStyle _victoryStyle;

        private void Awake()
        {
            if (interaction == null) interaction = GetComponent<PlayerInteraction>();
            if (inventory == null) inventory = GetComponent<PlayerInventory>();
            if (targetCapacitor == null) targetCapacitor = Object.FindFirstObjectByType<FixableCapacitor>();

            _whiteTexture = new Texture2D(1, 1);
            _whiteTexture.SetPixel(0, 0, Color.white);
            _whiteTexture.Apply();

            _panelTexture = new Texture2D(1, 1);
            _panelTexture.SetPixel(0, 0, new Color(0.08f, 0.1f, 0.14f, 0.85f));
            _panelTexture.Apply();
        }

        private void InitStyles()
        {
            if (_hintStyle != null) return;

            _hintStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 18,
                fontStyle = FontStyle.Bold
            };
            _hintStyle.normal.textColor = new Color(1f, 0.95f, 0.4f);

            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 17,
                fontStyle = FontStyle.Bold
            };
            _headerStyle.normal.textColor = new Color(0.3f, 0.9f, 1f);

            _stepStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 14
            };
            _stepStyle.normal.textColor = Color.white;

            _toolStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14,
                fontStyle = FontStyle.Bold
            };
            _toolStyle.normal.textColor = Color.white;
            _toolStyle.normal.background = _panelTexture;

            _toolActiveStyle = new GUIStyle(_toolStyle);
            _toolActiveStyle.normal.textColor = new Color(0.2f, 1f, 0.4f);

            _victoryStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 32,
                fontStyle = FontStyle.Bold
            };
            _victoryStyle.normal.textColor = new Color(0.3f, 1f, 0.4f);
        }

        private void OnGUI()
        {
            InitStyles();

            DrawCrosshair();
            DrawMissionPanel();
            DrawToolbar();
            DrawInteractionHint();
            DrawVictory();
        }

        private void DrawCrosshair()
        {
            float size = 8f;
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;

            Color c = (interaction != null && !string.IsNullOrEmpty(interaction.CurrentHint)) 
                ? new Color(0.2f, 1f, 0.4f, 0.9f) 
                : new Color(1f, 1f, 1f, 0.6f);

            DrawRect(new Rect(cx - size * 0.5f, cy - 1f, size, 2f), c);
            DrawRect(new Rect(cx - 1f, cy - size * 0.5f, 2f, size), c);
        }

        private void DrawMissionPanel()
        {
            Rect panelRect = new Rect(20, 20, 360, 195);
            DrawRect(panelRect, new Color(0.05f, 0.08f, 0.12f, 0.85f));

            GUILayout.BeginArea(panelRect);
            GUILayout.Space(10);
            GUILayout.Label("  [МИССИЯ] РЕМОНТ КОМПЬЮТЕРА", _headerStyle);
            GUILayout.Space(6);

            CapacitorState state = (targetCapacitor != null) ? targetCapacitor.State : CapacitorState.Dusty;

            int remainingDust = (targetCapacitor != null) ? targetCapacitor.RemainingDustCount : 0;
            int totalDust = (targetCapacitor != null) ? targetCapacitor.TotalDustCount : 0;
            string dustLabel = (state == CapacitorState.Dusty && totalDust > 0)
                ? $"1. Очистить пыль пылесосом ({totalDust - remainingDust}/{totalDust})"
                : "1. Очистить пыль пылесосом";

            DrawStep(dustLabel, state > CapacitorState.Dusty, state == CapacitorState.Dusty);
            DrawStep("2. Прогреть контакты паяльником", state > CapacitorState.BrokenSoldered, state == CapacitorState.BrokenSoldered);
            DrawStep("3. Извлечь вздутый конденсатор [E]", state > CapacitorState.BrokenLoose, state == CapacitorState.BrokenLoose);
            DrawStep("4. Установить новый конденсатор [E]", state > CapacitorState.EmptySocket, state == CapacitorState.EmptySocket);
            DrawStep("5. Запаять контакты паяльником", state == CapacitorState.Repaired, state == CapacitorState.NewPlaced);

            GUILayout.EndArea();
        }

        private void DrawStep(string text, bool completed, bool isCurrent)
        {
            string prefix = completed ? "<color=#4cd137>[✓]</color> " : (isCurrent ? "<color=#fbc531>[►]</color> " : "<color=#718093>[  ]</color> ");
            string colText = isCurrent ? $"<b>{text}</b>" : text;
            if (completed) colText = $"<color=#8c7ae6>{text}</color>";

            GUIStyle st = new GUIStyle(_stepStyle) { richText = true };
            GUILayout.Label("  " + prefix + colText, st);
        }

        private void DrawToolbar()
        {
            if (inventory == null) return;

            float boxW = 160f;
            float boxH = 46f;
            float gap = 12f;
            int totalTools = 3;
            float totalW = totalTools * boxW + (totalTools - 1) * gap;
            float startX = (Screen.width - totalW) * 0.5f;
            float startY = Screen.height - boxH - 24f;

            // Tool 1: Vacuum
            DrawToolBox(new Rect(startX, startY, boxW, boxH), "[1] ПЫЛЕСОС", inventory.CurrentTool == ToolType.Vacuum, true);

            // Tool 2: Soldering Iron
            DrawToolBox(new Rect(startX + (boxW + gap), startY, boxW, boxH), "[2] ПАЯЛЬНИК", inventory.CurrentTool == ToolType.SolderingIron, true);

            // Tool 3: New Capacitor
            string capLabel = inventory.hasNewCapacitor ? "[3] НОВЫЙ КОНДЕНСАТОР" : "[3] [НЕТ В РЮКЗАКЕ]";
            DrawToolBox(new Rect(startX + (boxW + gap) * 2, startY, boxW, boxH), capLabel, inventory.CurrentTool == ToolType.NewCapacitor, inventory.hasNewCapacitor);

            // Subtitle
            GUIStyle subStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 12
            };
            subStyle.normal.textColor = new Color(0.8f, 0.8f, 0.8f, 0.7f);
            GUI.Label(new Rect(startX, startY - 22f, totalW, 20f), "Переключение: клавиши 1, 2, 3 или Колёсико мыши / Q", subStyle);
        }

        private void DrawToolBox(Rect rect, string text, bool isActive, bool isAvailable)
        {
            Color bgColor = isActive ? new Color(0.1f, 0.45f, 0.2f, 0.9f) : (isAvailable ? new Color(0.08f, 0.1f, 0.14f, 0.8f) : new Color(0.12f, 0.12f, 0.12f, 0.5f));
            DrawRect(rect, bgColor);

            if (isActive)
            {
                // Border highlight
                DrawRect(new Rect(rect.x, rect.y, rect.width, 3), new Color(0.2f, 1f, 0.4f));
                DrawRect(new Rect(rect.x, rect.yMax - 3, rect.width, 3), new Color(0.2f, 1f, 0.4f));
                DrawRect(new Rect(rect.x, rect.y, 3, rect.height), new Color(0.2f, 1f, 0.4f));
                DrawRect(new Rect(rect.xMax - 3, rect.y, 3, rect.height), new Color(0.2f, 1f, 0.4f));
            }

            GUI.Label(rect, text, isActive ? _toolActiveStyle : _toolStyle);
        }

        private void DrawInteractionHint()
        {
            if (interaction == null || string.IsNullOrEmpty(interaction.CurrentHint)) return;

            float w = 450f;
            float h = 42f;
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height * 0.5f + 40f;

            Rect hintRect = new Rect(x, y, w, h);
            DrawRect(hintRect, new Color(0f, 0f, 0f, 0.75f));

            GUI.Label(hintRect, interaction.CurrentHint, _hintStyle);

            if (interaction.CurrentProgress > 0f)
            {
                float barW = 300f;
                float barH = 10f;
                float barX = (Screen.width - barW) * 0.5f;
                float barY = y + h + 8f;

                DrawRect(new Rect(barX, barY, barW, barH), new Color(0.2f, 0.2f, 0.2f, 0.8f));
                DrawRect(new Rect(barX, barY, barW * interaction.CurrentProgress, barH), new Color(1f, 0.6f, 0.1f));
            }
        }

        private void DrawVictory()
        {
            if (targetCapacitor != null && targetCapacitor.State == CapacitorState.Repaired)
            {
                float w = 550f;
                float h = 90f;
                float x = (Screen.width - w) * 0.5f;
                float y = 90f;

                DrawRect(new Rect(x, y, w, h), new Color(0.05f, 0.25f, 0.1f, 0.9f));
                GUI.Label(new Rect(x, y + 10, w, 40), "★ КОМПЬЮТЕР ЗАПУЩЕН! ★", _victoryStyle);

                GUIStyle subStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 16
                };
                subStyle.normal.textColor = Color.white;
                GUI.Label(new Rect(x, y + 50, w, 30), "Кулеры закрутились, питание восстановлено. Отличная работа!", subStyle);
            }
        }

        private void DrawRect(Rect position, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(position, _whiteTexture);
            GUI.color = old;
        }

        public void Configure(PlayerInteraction inter, PlayerInventory inv, FixableCapacitor cap)
        {
            interaction = inter;
            inventory = inv;
            targetCapacitor = cap;
        }
    }
}
