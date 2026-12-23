using UnityEngine;

namespace Weapon
{
    /// <summary>Ring of outlined dashes around the player that shows the active weapon's range.</summary>
    public class WeaponRangeIndicator : MonoBehaviour
    {
        [Tooltip("Unlit, vertex-coloured material (AimIndicator).")]
        [SerializeField] private Material m_Material;
        [SerializeField] private string m_SortingLayerName = "Default";
        [SerializeField] private int m_SortingOrder = 0;
        [SerializeField] private Color m_Color = Color.white;
        [SerializeField] private Color m_OutlineColor = new(0.04f, 0.21f, 0.38f, 0.75f);
        [Min(0.01f)] [SerializeField] private float m_Width = 0.17f;
        [Min(0f)] [SerializeField] private float m_OutlineWidth = 0.07f;
        [Tooltip("Distance from the start of one dash to the next.")]
        [Min(0.1f)] [SerializeField] private float m_DashSpacing = 1.1f;
        [Range(0.05f, 0.95f)] [SerializeField] private float m_DashFraction = 0.46f;
        [Tooltip("Units per second the dashes travel around the ring.")]
        [SerializeField] private float m_SpinSpeed = 0.25f;

        private IndicatorMesh _mesh;
        private float _range;
        private float _angle;

        private void LateUpdate()
        {
            if (_mesh == null || _range <= 0f)
                return;
            // World rotation, so the ring turns at its own pace whatever its parents do.
            _angle = Mathf.Repeat(_angle + m_SpinSpeed / _range * Mathf.Rad2Deg * Time.deltaTime, 360f);
            _mesh.Transform.rotation = Quaternion.Euler(0f, 0f, _angle);
        }

        private void OnDestroy() => _mesh?.Destroy();

        public void SetRange(float range)
        {
            _range = range;
            _mesh ??= new IndicatorMesh("RangeRing_Mesh", transform, m_Material, m_SortingLayerName, m_SortingOrder);
            _mesh.Clear();
            _mesh.DashedCircle(Vector2.zero, range, m_Width, m_DashSpacing, m_DashFraction, 0f,
                               m_Color, m_OutlineWidth, m_OutlineColor);
            _mesh.Apply();
        }

        public void Show() => gameObject.SetActive(true);
        public void Hide() => gameObject.SetActive(false);
    }
}
