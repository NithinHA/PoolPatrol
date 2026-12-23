using DG.Tweening;
using UnityEngine;
using Weapon;

namespace Enemy.Attack
{
    /// <summary>
    /// Tints the water inside a ranged enemy's alert radius, with a crisp edge exactly on it: coming
    /// closer than this gets the player attacked. Turns red, with a thicker edge, while the enemy has a
    /// target. The solid edge sets it apart from the player's own dashed range ring.
    /// </summary>
    public class AlertZone : MonoBehaviour
    {
        [Tooltip("Unlit, vertex-coloured material (AimIndicator).")]
        [SerializeField] private Material m_Material;
        [Tooltip("Between the water (Water/10) and the pool deck (Water/30), so only water is tinted.")]
        [SerializeField] private string m_SortingLayerName = "Water";
        [SerializeField] private int m_SortingOrder = 20;

        [Header("Calm")]
        [SerializeField] private Color m_CalmColor = new(1f, 0.38f, 0.22f, 1f);
        [Tooltip("Tint opacity in the middle and at the edge.")]
        [SerializeField] private Vector2 m_CalmFill = new(0.42f, 0.64f);
        [Min(0.01f)] [SerializeField] private float m_CalmEdgeWidth = 0.1f;

        [Header("Alert (player spotted)")]
        [SerializeField] private Color m_AlertColor = new(0.97f, 0.04f, 0.05f, 1f);
        [SerializeField] private Vector2 m_AlertFill = new(0.58f, 0.82f);
        [Min(0.01f)] [SerializeField] private float m_AlertEdgeWidth = 0.17f;
        [Tooltip("Extra edge width at the peak of the pulse when the player is spotted.")]
        [Min(0f)] [SerializeField] private float m_AlertPulseWidth = 0.25f;

        [Header("Animation")]
        [Min(0.01f)] [SerializeField] private float m_AppearDuration = 0.4f;
        [Min(0.01f)] [SerializeField] private float m_AlertDuration = 0.35f;
        [Tooltip("Fraction of the radius where the tint starts to deepen toward the edge.")]
        [Range(0f, 0.95f)] [SerializeField] private float m_GlowStart = 0.55f;

        private IndicatorMesh _mesh;
        private float _radius;
        private float _alert;   // 0 = calm, 1 = alert
        private Tween _scaleTween;
        private Tween _alertTween;

        private void OnDestroy()
        {
            _scaleTween?.Kill();
            _alertTween?.Kill();
            _mesh?.Destroy();
        }

        /// <summary>Pops the zone up. <paramref name="radius"/> is in world units.</summary>
        public void Show(float radius)
        {
            _radius = radius;
            _mesh ??= new IndicatorMesh("AlertZone_Mesh", transform, m_Material, m_SortingLayerName, m_SortingOrder);
            Redraw(0f);

            // Undo any scale inherited from the enemy, so the edge stays on the true radius.
            Vector3 parent = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            var fullSize = new Vector3(Inverse(parent.x), Inverse(parent.y), 1f);

            transform.localScale = Vector3.zero;
            _scaleTween?.Kill();
            _scaleTween = transform.DOScale(fullSize, m_AppearDuration).SetEase(Ease.OutBack);
        }

        public void Hide()
        {
            _scaleTween?.Kill();
            _alertTween?.Kill();
            gameObject.SetActive(false);
        }

        public void SetAlert(bool isAlert)
        {
            float from = _alert;
            float to = isAlert ? 1f : 0f;
            _alertTween?.Kill();
            _alertTween = DOVirtual.Float(0f, 1f, m_AlertDuration, t =>
            {
                _alert = Mathf.Lerp(from, to, t);
                Redraw(isAlert ? Mathf.Sin(t * Mathf.PI) : 0f);
            }).SetEase(Ease.OutQuad);
        }

        /// <summary>The mesh only changes while animating; a settled zone costs nothing to keep.</summary>
        private void Redraw(float pulse)
        {
            if (_mesh == null)
                return;

            Color color = Color.Lerp(m_CalmColor, m_AlertColor, _alert);
            Vector2 fill = Vector2.Lerp(m_CalmFill, m_AlertFill, _alert);
            float edge = Mathf.Lerp(m_CalmEdgeWidth, m_AlertEdgeWidth, _alert) + m_AlertPulseWidth * pulse;
            Color inner = WithAlpha(color, fill.x);
            Color outer = WithAlpha(color, fill.y);
            float glow = _radius * m_GlowStart;
            const float fullCircle = Mathf.PI * 2f;

            _mesh.Clear();
            _mesh.Sector(Vector2.zero, 0f, glow, 0f, fullCircle, inner, inner);
            _mesh.Sector(Vector2.zero, glow, _radius - edge, 0f, fullCircle, inner, outer);
            // The stroke's outer side sits on the radius, so it never overstates the reach.
            _mesh.Ring(Vector2.zero, _radius - edge * 0.5f, edge, color);
            _mesh.Apply();
        }

        private static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b, color.a * alpha);

        private static float Inverse(float scale) => Mathf.Abs(scale) > 0.0001f ? 1f / Mathf.Abs(scale) : 1f;
    }
}
