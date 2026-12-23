using System.Collections.Generic;
using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// Base of the hold-to-aim previews. Subclasses describe their shapes in <see cref="Draw"/>, which
    /// runs on every aim update; this class owns the mesh, the state colours and the target brackets.
    /// </summary>
    public abstract class ProjectileIndicatorBase : MonoBehaviour
    {
        [SerializeField] protected Color m_EnableColor = Color.white;
        [SerializeField] protected Color m_DisableColor = new(1f, 0.42f, 0.37f, 1f);
        [SerializeField] protected Color m_HighlightColor = new(1f, 0.88f, 0.29f, 1f);

        [Header("Look")]
        [Tooltip("Unlit, vertex-coloured material (AimIndicator).")]
        [SerializeField] private Material m_Material;
        [SerializeField] protected Color m_OutlineColor = new(0.04f, 0.21f, 0.38f, 0.85f);
        [Min(0f)] [SerializeField] protected float m_OutlineWidth = 0.07f;
        [SerializeField] private string m_SortingLayerName = "Default";
        [SerializeField] private int m_SortingOrder = 20;

        [Header("Enemy highlight")]
        [SerializeField] protected LayerMask m_EnemyLayerMask = 1 << 8;
        [Tooltip("Smallest half-size of the brackets around an enemy that will be hit.")]
        [Min(0.1f)] [SerializeField] private float m_BracketMinSize = 0.85f;

        /// <summary>Enemies the shot would hit. Subclasses fill this in <see cref="Draw"/>.</summary>
        protected readonly List<Collider2D> _targets = new();

        protected bool CanShoot { get; private set; } = true;

        private IndicatorMesh _mesh;

        protected virtual void OnDisable() => _mesh?.SetVisible(false);
        protected virtual void OnDestroy() => _mesh?.Destroy();

        public virtual void Show(bool canShoot)
        {
            gameObject.SetActive(true);
            _mesh ??= new IndicatorMesh($"{name}_Mesh", null, m_Material, m_SortingLayerName, m_SortingOrder);
            _mesh.Clear();
            _mesh.Apply();
            _mesh.SetVisible(true);
            UpdateColor(canShoot);
        }

        public virtual void Hide() => gameObject.SetActive(false);

        /// <summary>Redraws the preview. Called every frame while the player holds to aim.</summary>
        public void UpdateAim(in AimContext aim, float range)
        {
            if (_mesh == null)
                return;

            _targets.Clear();
            _mesh.Clear();
            Draw(_mesh, aim, range);
            foreach (Collider2D target in _targets)
                DrawBrackets(_mesh, target);
            _mesh.Apply();
        }

        /// <summary>
        /// Called by the weapon controller when the can-shoot state changes (reload, cooldown).
        /// The next <see cref="UpdateAim"/> draws with the new colour.
        /// </summary>
        public void UpdateColor(bool canShoot) => CanShoot = canShoot;

        /// <summary>Adds the preview's shapes, in world space.</summary>
        protected abstract void Draw(IndicatorMesh mesh, in AimContext aim, float range);

        /// <summary>
        /// Colour for the current state. While the weapon can't fire nothing will be hit, so this also
        /// drops the targets.
        /// </summary>
        protected Color ResolveColor()
        {
            if (!CanShoot)
            {
                _targets.Clear();
                return m_DisableColor;
            }
            return _targets.Count > 0 ? m_HighlightColor : m_EnableColor;
        }

        /// <summary>
        /// How far a shot travels from the fire point before it leaves the weapon's range. Range is
        /// measured from the shooter, so this is shorter than the range by about the arm's length.
        /// </summary>
        protected static float DistanceToRangeEdge(in AimContext aim, float range)
        {
            Vector2 offset = aim.FirePoint - aim.Origin;
            float along = Vector2.Dot(offset, aim.Direction);
            float discriminant = along * along - offset.sqrMagnitude + range * range;
            return discriminant <= 0f ? 0f : Mathf.Max(0f, Mathf.Sqrt(discriminant) - along);
        }

        protected static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b, color.a * alpha);

        private void DrawBrackets(IndicatorMesh mesh, Collider2D target)
        {
            const float width = 0.13f;
            const float arm = 0.33f;
            Bounds bounds = target.bounds;
            float size = Mathf.Max(m_BracketMinSize, Mathf.Max(bounds.extents.x, bounds.extents.y) + 0.2f)
                         + 0.06f * Mathf.Sin(Time.time * 9f);

            // All outlines first, so one arm's outline never cuts across the other arm.
            for (int pass = 0; pass < 2; pass++)
            {
                float w = pass == 0 ? width + m_OutlineWidth * 2f : width;
                Color color = pass == 0 ? m_OutlineColor : m_HighlightColor;
                for (int i = 0; i < 4; i++)
                {
                    var sign = new Vector2(i < 2 ? 1f : -1f, i % 2 == 0 ? 1f : -1f);
                    Vector2 corner = (Vector2)bounds.center + sign * size;
                    mesh.Capsule(corner, corner - new Vector2(sign.x * arm, 0f), w, color);
                    mesh.Capsule(corner, corner - new Vector2(0f, sign.y * arm), w, color);
                }
            }
        }
    }
}
