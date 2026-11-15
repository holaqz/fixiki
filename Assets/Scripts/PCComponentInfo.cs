using UnityEngine;

namespace MicroRepair
{
    public enum ComponentCategory
    {
        Motherboard,
        ComputerCase,
        Storage,
        Power,
        Cooling,
        Expansion
    }

    [SelectionBase]
    [DisallowMultipleComponent]
    public class PCComponentInfo : MonoBehaviour
    {
        [Header("Компонент ПК")]
        [Tooltip("Наименование компонента")]
        public string componentName = "Деталь ПК";

        [Tooltip("Категория компонента")]
        public ComponentCategory category = ComponentCategory.Motherboard;

        [Tooltip("Описание или спецификация узла")]
        [TextArea(2, 4)]
        public string specification = "Стандартный компонент ПК";

        [Tooltip("Текущее состояние детали")]
        public string status = "Исправен";

        [Header("Отображение в редакторе (Gizmos)")]
        [Tooltip("Показывать габаритную рамку при выделении")]
        public bool showWireframeGizmo = true;

        [Tooltip("Цвет габаритной рамки")]
        public Color gizmoColor = new Color(0.2f, 0.85f, 1.0f, 0.75f);

        private void OnDrawGizmosSelected()
        {
            if (!showWireframeGizmo) return;

            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            Gizmos.color = gizmoColor;
            Gizmos.DrawWireCube(bounds.center, bounds.size);

            Color fillColor = gizmoColor;
            fillColor.a = 0.08f;
            Gizmos.color = fillColor;
            Gizmos.DrawCube(bounds.center, bounds.size);
        }
    }
}
