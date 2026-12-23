using System.Collections.Generic;
using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// Hold-to-aim preview for the grenade launcher:
    /// <list type="bullet">
    /// <item>outlined dots marching along the grenade's own <see cref="GrenadeArc"/>. They grow toward the
    ///   apex, and a dotted shadow marks the ground path, so the arc shows height even when it's aimed
    ///   straight up or down the screen,</item>
    /// <item>a filled disc showing the blast radius at the drop point. It grows as the hold charges, inside
    ///   a faint ring that marks the fully charged size,</item>
    /// <item>a cross where the grenade will land (clamped to the weapon's range). It pops and switches to
    ///   the ready colour once the charge is full.</item>
    /// </list>
    /// When the finger is out of range, the crosshair turns red (set by the controller) and this preview
    /// stays at the edge of the range.
    /// </summary>
    public class GrenadeTrajectoryIndicator : ProjectileIndicatorBase
    {
        [Tooltip("Launcher whose arc, range clamp and blast radius this previews. Auto-found in parents if empty.")]
        [SerializeField] private WeaponGrenadeLauncher m_Launcher;

        [Header("Trajectory dots")]
        [Min(0.01f)] [SerializeField] private float m_DotSize = 0.23f;
        [Tooltip("Ground distance between dots.")]
        [Min(0.05f)] [SerializeField] private float m_DotSpacing = 0.55f;
        [Tooltip("Ground units per second the dots march toward the target.")]
        [SerializeField] private float m_MarchSpeed = 1.5f;
        [Tooltip("Dots shrink away over this fraction of the arc at each end.")]
        [Range(0f, 0.5f)] [SerializeField] private float m_EndFade = 0.1f;
        [SerializeField] private Color m_ShadowColor = new(0.03f, 0.2f, 0.4f, 0.32f);

        [Header("Blast radius")]
        [Min(0.01f)] [SerializeField] private float m_RingWidth = 0.14f;
        [Tooltip("Distance from the start of one ring dash to the next.")]
        [Min(0.05f)] [SerializeField] private float m_RingDashSpacing = 0.66f;
        [Tooltip("Units per second the ring's dashes travel around it.")]
        [SerializeField] private float m_RingSpinSpeed = 0.4f;
        [Range(0f, 1f)] [SerializeField] private float m_FillAlpha = 0.32f;
        [Tooltip("Opacity of the ring that marks the fully charged blast.")]
        [Range(0f, 1f)] [SerializeField] private float m_FullChargeRingAlpha = 0.65f;

        [Header("Drop marker")]
        [Min(0.01f)] [SerializeField] private float m_MarkerSize = 0.2f;
        [Tooltip("Marker pulse: scale amplitude and speed.")]
        [SerializeField] private Vector2 m_MarkerPulse = new(0.12f, 6f);
        [Tooltip("Marker colour once the blast is fully charged.")]
        [SerializeField] private Color m_ReadyColor = new(1f, 0.55f, 0.15f, 1f);
        [Tooltip("Extra scale of the marker's pop when the charge completes.")]
        [Min(0f)] [SerializeField] private float m_ReadyPopScale = 0.8f;
        [Min(0.01f)] [SerializeField] private float m_ReadyPopDuration = 0.28f;
        [Tooltip("Marker size multiplier while fully charged, after the pop.")]
        [Min(0.1f)] [SerializeField] private float m_ReadySizeMultiplier = 1.35f;

        private readonly List<Collider2D> _hits = new();
        private bool _charged;
        private float _popStartTime = -1f;

        private void Awake()
        {
            if (m_Launcher == null)
                m_Launcher = GetComponentInParent<WeaponGrenadeLauncher>(true);
        }

        public override void Show(bool canShoot)
        {
            // Every hold charges from scratch.
            _charged = false;
            _popStartTime = -1f;
            base.Show(canShoot);
        }

        protected override void Draw(IndicatorMesh mesh, in AimContext aim, float range)
        {
            if (m_Launcher == null)
                return;

            Vector2 target = m_Launcher.ResolveAimPoint(aim);
            float radius = m_Launcher.ChargedRadius(aim.HoldDuration);

            bool charged = m_Launcher.ChargeFraction(aim.HoldDuration) >= 1f;
            if (charged && !_charged)
                _popStartTime = Time.time;
            _charged = charged;

            FindTargets(target, radius);
            Color color = ResolveColor();

            DrawShadow(mesh, aim.FirePoint, target);
            DrawBlast(mesh, target, radius, color);
            DrawArc(mesh, aim.FirePoint, target, m_Launcher.MainArc, color);
            DrawMarker(mesh, target, _charged && CanShoot ? m_ReadyColor : color);
        }

#region Drawing

        private void DrawShadow(IndicatorMesh mesh, Vector2 from, Vector2 to)
        {
            const float spacing = 0.35f;
            float distance = Vector2.Distance(from, to);
            for (float s = spacing; s < distance; s += spacing)
                mesh.Disc(Vector2.Lerp(from, to, s / distance), 0.08f, m_ShadowColor);
        }

        private void DrawBlast(IndicatorMesh mesh, Vector2 center, float radius, Color color)
        {
            if (!_charged)
            {
                mesh.DashedCircle(center, m_Launcher.ExplosionRadius, 0.06f, 0.36f, 0.35f, 0f,
                                  WithAlpha(m_EnableColor, m_FullChargeRingAlpha), 0.03f, WithAlpha(m_OutlineColor, 0.35f));
            }

            mesh.Sector(center, 0f, radius, 0f, Mathf.PI * 2f, WithAlpha(color, m_FillAlpha), WithAlpha(color, m_FillAlpha));
            float spin = CanShoot ? Time.time * m_RingSpinSpeed / Mathf.Max(0.1f, radius) : 0f;
            mesh.DashedCircle(center, radius, m_RingWidth, m_RingDashSpacing, 0.45f, spin,
                              color, m_OutlineWidth, m_OutlineColor);
        }

        private void DrawArc(IndicatorMesh mesh, Vector2 from, Vector2 to, GrenadeArc arc, Color color)
        {
            float distance = Vector2.Distance(from, to);
            if (distance < 0.001f)
                return;

            float apex = arc.ApexFor(distance);
            float offset = CanShoot ? Mathf.Repeat(Time.time * m_MarchSpeed, m_DotSpacing) : 0f;
            for (float s = offset; s < distance; s += m_DotSpacing)
            {
                float t = s / distance;
                float height = GrenadeArc.HeightAt(t, apex);
                Vector2 position = arc.Project(Vector2.Lerp(from, to, t), height);

                // Shrink rather than fade at the ends: a see-through dot would show its outline inside.
                float ends = m_EndFade > 0f ? Mathf.Clamp01(Mathf.Min(t, 1f - t) / m_EndFade) : 1f;
                float dotRadius = m_DotSize * 0.5f * arc.ScaleAt(height) * ends;
                if (dotRadius < 0.02f)
                    continue;
                mesh.Disc(position, dotRadius + m_OutlineWidth * ends, m_OutlineColor);
                mesh.Disc(position, dotRadius, color);
            }
        }

        private void DrawMarker(IndicatorMesh mesh, Vector2 position, Color color)
        {
            float size = m_MarkerSize * (1f + m_MarkerPulse.x * Mathf.Sin(Time.time * m_MarkerPulse.y));
            if (_charged)
                size *= m_ReadySizeMultiplier;

            // "Ready" pop: a quick overshoot that settles, played once when the charge completes.
            if (_popStartTime >= 0f)
            {
                float k = (Time.time - _popStartTime) / m_ReadyPopDuration;
                if (k >= 1f)
                    _popStartTime = -1f;
                else
                    size *= 1f + m_ReadyPopScale * Mathf.Sin(k * Mathf.PI) * (1f - k);
            }

            var up = new Vector2(size, size);
            var down = new Vector2(size, -size);
            const float width = 0.16f;
            float inkWidth = width + m_OutlineWidth * 2f;
            mesh.Capsule(position - up, position + up, inkWidth, m_OutlineColor);
            mesh.Capsule(position - down, position + down, inkWidth, m_OutlineColor);
            mesh.Capsule(position - up, position + up, width, color);
            mesh.Capsule(position - down, position + down, width, color);
        }

#endregion

        private void FindTargets(Vector2 center, float radius)
        {
            Utils.OverlapQuery.Circle(center, radius, m_EnemyLayerMask, _hits);
            foreach (Collider2D col in _hits)
            {
                if (col.CompareTag(Constants.GameConstants.TAG_Enemy))
                    _targets.Add(col);
            }
        }
    }
}
