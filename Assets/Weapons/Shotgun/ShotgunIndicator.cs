using System.Collections.Generic;
using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// Filled fan with dashed sides and a thick front rim. It is drawn from the shooter, not the muzzle,
    /// because that is where <see cref="WeaponShotgun"/> measures its hit area from.
    /// </summary>
    public class ShotgunIndicator : ProjectileIndicatorBase
    {
        [Header("Fan")]
        [Min(0.01f)] [SerializeField] private float m_SideWidth = 0.14f;
        [Min(0.01f)] [SerializeField] private float m_RimWidth = 0.24f;
        [Min(0.01f)] [SerializeField] private float m_RimHitWidth = 0.31f;
        [Min(0.05f)] [SerializeField] private float m_Dash = 0.34f;
        [Min(0.05f)] [SerializeField] private float m_Gap = 0.4f;
        [SerializeField] private float m_MarchSpeed = 1.4f;
        [Tooltip("Fill opacity at the muzzle and at the rim.")]
        [SerializeField] private Vector2 m_FillAlpha = new(0.1f, 0.42f);
        [Tooltip("Gap between the muzzle and the start of the fan.")]
        [Min(0f)] [SerializeField] private float m_MuzzleGap = 0.1f;

        private readonly List<Collider2D> _hits = new();

        /// <summary>Total angle range (e.g. 24 degrees = -12 to +12 from center).</summary>
        public float AngleRange { get; set; } = 24f;

        protected override void Draw(IndicatorMesh mesh, in AimContext aim, float range)
        {
            Vector2 origin = aim.Origin;
            Vector2 direction = aim.Direction;
            FindTargets(origin, direction, range);
            Color color = ResolveColor();

            float middle = Mathf.Atan2(direction.y, direction.x);
            float half = AngleRange * 0.5f * Mathf.Deg2Rad;
            float start = Mathf.Min(Vector2.Distance(origin, aim.FirePoint) + m_MuzzleGap, range * 0.5f);

            mesh.Sector(origin, start, range, middle - half, middle + half,
                        WithAlpha(color, m_FillAlpha.x), WithAlpha(color, m_FillAlpha.y));

            float march = CanShoot ? Time.time * m_MarchSpeed : 0f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 edge = IndicatorMesh.Polar(middle + side * half);
                mesh.DashedLine(origin + edge * start, origin + edge * (range - m_RimWidth), m_SideWidth,
                                m_Dash, m_Gap, march, color, m_OutlineWidth, m_OutlineColor);
            }

            // The rim's outer edge sits on the range, so the thick stroke doesn't overstate the reach.
            float rim = _targets.Count > 0 ? m_RimHitWidth : m_RimWidth;
            float rimRadius = range - rim * 0.5f;
            mesh.Arc(origin, rimRadius, middle - half, middle + half, rim + m_OutlineWidth * 2f, m_OutlineColor);
            mesh.Arc(origin, rimRadius, middle - half, middle + half, rim, color);
        }

        /// <summary>Same test as the shot itself: enemy centres inside the cone.</summary>
        private void FindTargets(Vector2 origin, Vector2 direction, float range)
        {
            Utils.OverlapQuery.Circle(origin, range, m_EnemyLayerMask, _hits);
            foreach (Collider2D col in _hits)
            {
                if (!col.CompareTag(Constants.GameConstants.TAG_Enemy))
                    continue;
                Vector2 toEnemy = (Vector2)col.transform.position - origin;
                if (Vector2.Angle(direction, toEnemy) <= AngleRange * 0.5f)
                    _targets.Add(col);
            }
        }
    }
}
