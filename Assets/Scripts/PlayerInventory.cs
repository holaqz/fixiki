using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MicroRepair
{
    public class PlayerInventory : MonoBehaviour
    {
        [Header("Tools In Hand")]
        [SerializeField] private ToolType currentTool = ToolType.Vacuum;
        [SerializeField] private GameObject vacuumVisual;
        [SerializeField] private GameObject solderingIronVisual;
        [SerializeField] private GameObject capacitorVisual;

        [Header("Inventory Status")]
        public bool hasNewCapacitor = true;

        public ToolType CurrentTool => currentTool;
        public System.Action<ToolType> OnToolChanged;

        private void Start()
        {
            SelectTool(currentTool);
        }

        private void Update()
        {
            HandleInput();
        }

        private void HandleInput()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
                {
                    SelectTool(ToolType.Vacuum);
                }
                else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)
                {
                    SelectTool(ToolType.SolderingIron);
                }
                else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame)
                {
                    if (hasNewCapacitor) SelectTool(ToolType.NewCapacitor);
                }
                else if (kb.qKey.wasPressedThisFrame)
                {
                    CycleTool(1);
                }
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll > 0.1f) CycleTool(-1);
                else if (scroll < -0.1f) CycleTool(1);
            }
#endif
        }

        public void CycleTool(int direction)
        {
            int toolIndex = (int)currentTool + direction;
            if (toolIndex > 3) toolIndex = 1;
            if (toolIndex < 1) toolIndex = 3;

            // Skip capacitor if player doesn't have one
            if (toolIndex == 3 && !hasNewCapacitor)
            {
                toolIndex = (direction > 0) ? 1 : 2;
            }

            SelectTool((ToolType)toolIndex);
        }

        public void SelectTool(ToolType tool)
        {
            currentTool = tool;

            if (vacuumVisual != null) vacuumVisual.SetActive(tool == ToolType.Vacuum);
            if (solderingIronVisual != null) solderingIronVisual.SetActive(tool == ToolType.SolderingIron);
            if (capacitorVisual != null) capacitorVisual.SetActive(tool == ToolType.NewCapacitor);

            if (Application.isPlaying)
            {
                ProceduralAudio.Instance.PlayClick();
            }
            OnToolChanged?.Invoke(currentTool);
        }

        public void ConsumeNewCapacitor()
        {
            hasNewCapacitor = false;
            if (currentTool == ToolType.NewCapacitor)
            {
                SelectTool(ToolType.SolderingIron);
            }
        }

        public void ConfigureVisuals(GameObject vacuum, GameObject iron, GameObject cap)
        {
            vacuumVisual = vacuum;
            solderingIronVisual = iron;
            capacitorVisual = cap;
            SelectTool(currentTool);
        }
    }
}
