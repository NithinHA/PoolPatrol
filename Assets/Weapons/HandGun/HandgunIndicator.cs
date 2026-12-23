using System.Collections.Generic;
using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// Marching dashes from the muzzle to the edge of the range, ending in an arrowhead. When an enemy is
    /// in the way the line stops there, or at the last enemy a piercing bullet can reach.
    /// </summary>
    public class HandgunIndicator : ProjectileIndicatorBase
    {
        [Header("Line")]
        [Min(0.01f)] [SerializeField] private float m_Width = 0.2f;
        [Min(0.01f)] [SerializeField] private float m_HitWidth = 0.27f;
        [Min(0.05f)] [SerializeField] private float m_Dash = 0.45f;
        [Min(0.05f)] [SerializeField] private float m_Gap = 0.52f;
        [Tooltip("Units per second the dashes march toward the target, normally and when an enemy is in line.")]
        [SerializeField] private float m_MarchSpeed = 1.4f;
        [SerializeField] private float m_HitMarchSpeed = 3f;
        [Tooltip("Gap between the muzzle and the first dash.")]
        [Min(0f)] [SerializeField] private float m_MuzzleGap = 0.15f;
        [Tooltip("Length and half-width of the arrowhead.")]
        [SerializeField] private Vector2 m_ArrowSize = new(0.55f, 0.33f);
        [Tooltip("Thickness of the shot when checking what it hits; about the bullet's collider radius.")]
        [Min(0.01f)] [SerializeField] private float m_CastRadius = 0.1f;

        private readonly List<RaycastHit2D> _hits = new();
        private readonly Vector2[] _arrow = new Vector2[3];
        private WeaponBase _weapon;
        private float _march;

        private void Awake() => _weapon = GetComponentInParent<WeaponBase>(true);

        protected override void Draw(IndicatorMesh mesh, in AimContext aim, float range)
        {
            Vector2 direction = aim.Direction;
            float reach = DistanceToRangeEdge(aim, range);
            float length = FindTargets(aim.FirePoint, direction, reach);

            Color color = ResolveColor();
            bool hits = _targets.Count > 0;
            if (!hits)
                length = reach;
            if (CanShoot)
                _march += Time.deltaTime * (hits ? m_HitMarchSpeed : m_MarchSpeed);

            // The line ends where the arrowhead starts, so its tip marks the exact reach.
            float lineEnd = hits ? length : length - m_ArrowSize.x;
            if (lineEnd > m_MuzzleGap)
            {
                mesh.DashedLine(aim.FirePoint + direction * m_MuzzleGap, aim.FirePoint + direction * lineEnd,
                                hits ? m_HitWidth : m_Width, m_Dash, m_Gap, _march, color, m_OutlineWidth, m_OutlineColor);
            }

            if (hits)
                return;

            const float rounding = 0.05f;
            Vector2 tip = aim.FirePoint + direction * (length - rounding);
            Vector2 back = tip - direction * m_ArrowSize.x;
            Vector2 side = new Vector2(-direction.y, direction.x) * m_ArrowSize.y;
            _arrow[0] = tip;
            _arrow[1] = back + side;
            _arrow[2] = back - side;
            mesh.Rounded(_arrow, rounding + m_OutlineWidth, m_OutlineColor);
            mesh.Rounded(_arrow, rounding, color);
        }

        /// <summary>Collects the enemies the bullet would hit, and returns how far it travels.</summary>
        private float FindTargets(Vector2 origin, Vector2 direction, float reach)
        {
            var filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = m_EnemyLayerMask,
                useTriggers = Physics2D.queriesHitTriggers,
            };
            int maxTargets = 1 + (_weapon != null ? _weapon.PlayerPierceCount : 0);

            // Results come back sorted by distance.
            Physics2D.CircleCast(origin, m_CastRadius, direction, filter, _hits, reach);
            foreach (RaycastHit2D hit in _hits)
            {
                if (!hit.collider.CompareTag(Constants.GameConstants.TAG_Enemy))
                    continue;
                _targets.Add(hit.collider);
                if (_targets.Count >= maxTargets)
                    return hit.distance;
            }
            return reach;
        }
    }
}
