using System.Collections.Generic;
using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// Hold-to-aim preview for the grenade launcher:
    /// <list type="bullet">
    /// <item>a dotted arc that marches toward the target, traced with the grenade's own
    ///   <see cref="GrenadeArc"/>. Dots grow toward the apex, so the arc shows height even when
    ///   it's aimed straight up or down the screen,</item>
    /// <item>a dotted circle showing the blast radius at the drop point. It grows as the hold charges,
    ///   from the launcher's min radius to its full radius,</item>
    /// <item>a drop marker where the grenade will land (clamped to the weapon's range). It pops and
    ///   switches to the ready colour once the charge is full.</item>
    /// </list>
    /// Highlights when an enemy is inside the blast radius, and turns the disable colour while the
    /// weapon can't fire. When the finger is out of range, the crosshair turns red (set by the
    /// controller) and this preview stays at the edge of the range.
    ///
    /// Sprites are optional; procedural placeholders are used when none are assigned.
    /// </summary>
    public class GrenadeTrajectoryIndicator : ProjectileIndicatorBase
    {
        [Tooltip("Launcher whose arc, range clamp and blast radius this previews. Auto-found in parents if empty.")]
        [SerializeField] private WeaponGrenadeLauncher m_Launcher;

        [Header("Rendering")]
        [SerializeField] private string m_SortingLayerName = "Default";
        [SerializeField] private int m_SortingOrder = 20;

        [Header("Trajectory dots")]
        [SerializeField] private Sprite m_DotSprite;
        [Min(0.01f)] [SerializeField] private float m_DotSize = 0.18f;
        [Tooltip("Ground distance between dots.")]
        [Min(0.05f)] [SerializeField] private float m_DotSpacing = 0.5f;
        [Tooltip("Dots grow with the grenade's height-scale cue (bigger near the apex).")]
        [SerializeField] private bool m_DotsScaleWithHeight = true;
        [Tooltip("Ground units per second the dots march toward the target.")]
        [SerializeField] private float m_MarchSpeed = 1.5f;
        [Tooltip("Fade the last bit of the arc into the drop marker.")]
        [Range(0f, 0.5f)] [SerializeField] private float m_EndFade = 0.12f;
        [Min(2)] [SerializeField] private int m_MaxDots = 64;

        [Header("Blast radius ring")]
        [SerializeField] private Sprite m_RingDotSprite;
        [Tooltip("Most dots the ring can use (reached on large rings).")]
        [Min(3)] [SerializeField] private int m_RingDotCount = 30;
        [Tooltip("Fewest dots on a small ring.")]
        [Min(3)] [SerializeField] private int m_MinRingDots = 8;
        [Tooltip("Arc length between ring dots, so a small charging ring isn't crowded.")]
        [Min(0.05f)] [SerializeField] private float m_RingDotSpacing = 0.42f;
        [Min(0.01f)] [SerializeField] private float m_RingDotSize = 0.13f;
        [Tooltip("Degrees per second the dotted ring spins.")]
        [SerializeField] private float m_RingSpinSpeed = 25f;

        [Header("Drop marker")]
        [SerializeField] private Sprite m_MarkerSprite;
        [Min(0.01f)] [SerializeField] private float m_MarkerSize = 0.55f;
        [Tooltip("Marker pulse: scale amplitude and speed.")]
        [SerializeField] private Vector2 m_MarkerPulse = new(0.12f, 6f);
        [Tooltip("Marker colour once the blast is fully charged.")]
        [SerializeField] private Color m_ReadyColor = new(1f, 0.55f, 0.15f, 1f);
        [Tooltip("Extra scale of the marker's pop when the charge completes.")]
        [Min(0f)] [SerializeField] private float m_ReadyPopScale = 0.8f;
        [Min(0.01f)] [SerializeField] private float m_ReadyPopDuration = 0.28f;
        [Tooltip("Marker size multiplier while fully charged, after the pop.")]
        [Min(0.1f)] [SerializeField] private float m_ReadySizeMultiplier = 1.2f;

        [Header("Enemy highlight")]
        [SerializeField] private LayerMask m_EnemyLayerMask = ~0;

        private readonly List<SpriteRenderer> _arcDots = new();
        private readonly List<SpriteRenderer> _ringDots = new();
        private readonly List<Collider2D> _hits = new();
        private SpriteRenderer _marker;
        private Color _currentColor;
        private bool _built;
        private bool _charged;
        private float _popStartTime = -1f;

        private void Awake()
        {
            if (m_Launcher == null)
                m_Launcher = GetComponentInParent<WeaponGrenadeLauncher>(true);
            Build();
            _currentColor = m_EnableColor;
        }

        private void Build()
        {
            if (_built)
                return;
            _built = true;

            Sprite dot = m_DotSprite != null ? m_DotSprite : ProceduralSprites.Disc;
            Sprite ringDot = m_RingDotSprite != null ? m_RingDotSprite : ProceduralSprites.Disc;
            Sprite marker = m_MarkerSprite != null ? m_MarkerSprite : ProceduralSprites.Ring;

            for (int i = 0; i < m_MaxDots; i++)
                _arcDots.Add(CreateRenderer($"ArcDot_{i}", dot, 0));
            for (int i = 0; i < m_RingDotCount; i++)
                _ringDots.Add(CreateRenderer($"RingDot_{i}", ringDot, 0));
            _marker = CreateRenderer("DropMarker", marker, 1);
        }

        private SpriteRenderer CreateRenderer(string objectName, Sprite sprite, int orderOffset)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingLayerName = m_SortingLayerName;
            sr.sortingOrder = m_SortingOrder + orderOffset;
            sr.enabled = false;
            return sr;
        }

#region ProjectileIndicatorBase

        /// <summary>Direction-only fallback: previews a full-range lob along the direction.</summary>
        public override void UpdateAim(Vector2 origin, Vector2 direction, float range)
        {
            UpdateAim(new AimContext(origin, origin, origin + direction.normalized * range, true), range);
        }

        public override void UpdateAim(in AimContext aim, float range)
        {
            if (m_Launcher == null)
                return;
            Build();

            Vector2 target = m_Launcher.ResolveAimPoint(aim);
            float radius = m_Launcher.ChargedRadius(aim.HoldDuration);

            bool charged = m_Launcher.ChargeFraction(aim.HoldDuration) >= 1f;
            if (charged && !_charged)
                _popStartTime = Time.time;
            _charged = charged;

            DrawArc(aim.FirePoint, target, m_Launcher.MainArc);
            DrawRing(target, radius);
            DrawMarker(target);

            if (!CanShoot)
                return;

            ApplyColor(AnyEnemyIn(target, radius) ? m_HighlightColor : m_EnableColor);
        }

        protected override void ApplyColor(Color color)
        {
            _currentColor = color;
            Build();
            foreach (SpriteRenderer sr in _ringDots)
                sr.color = color;
            if (_marker != null)
                _marker.color = _charged && CanShoot ? m_ReadyColor : color;
            // Arc dots carry a per-dot end fade in their alpha, so keep it and swap only the hue.
            // DrawArc re-applies the full colour on the next frame anyway.
            foreach (SpriteRenderer sr in _arcDots)
                sr.color = new Color(color.r, color.g, color.b, sr.color.a);
        }

        public override void Show(bool canShoot)
        {
            // Every hold charges from scratch.
            _charged = false;
            _popStartTime = -1f;
            base.Show(canShoot);
        }

        public override void Hide()
        {
            foreach (SpriteRenderer sr in _arcDots) sr.enabled = false;
            foreach (SpriteRenderer sr in _ringDots) sr.enabled = false;
            if (_marker != null) _marker.enabled = false;
            base.Hide();
        }

#endregion

#region Drawing

        private void DrawArc(Vector2 from, Vector2 to, GrenadeArc arc)
        {
            float distance = Vector2.Distance(from, to);
            float apex = arc.ApexFor(distance);
            float offset = Mathf.Repeat(Time.time * m_MarchSpeed, m_DotSpacing);
            float parentScale = ParentScale();

            int used = 0;
            if (distance > 0.001f)
            {
                for (float s = offset; s < distance && used < _arcDots.Count; s += m_DotSpacing)
                {
                    float t = s / distance;
                    float height = GrenadeArc.HeightAt(t, apex);
                    Vector2 pos = arc.Project(Vector2.Lerp(from, to, t), height);

                    SpriteRenderer dot = _arcDots[used++];
                    dot.enabled = true;
                    dot.transform.position = new Vector3(pos.x, pos.y, transform.position.z);
                    float size = m_DotSize * (m_DotsScaleWithHeight ? arc.ScaleAt(height) : 1f) / parentScale;
                    dot.transform.localScale = new Vector3(size, size, 1f);

                    // Fade in from the muzzle and out into the marker.
                    float fade = m_EndFade > 0f ? Mathf.Clamp01(Mathf.Min(t, 1f - t) / m_EndFade) : 1f;
                    Color c = _currentColor;
                    c.a *= fade;
                    dot.color = c;
                }
            }

            for (int i = used; i < _arcDots.Count; i++)
                _arcDots[i].enabled = false;
        }

        private void DrawRing(Vector2 center, float radius)
        {
            float parentScale = ParentScale();
            float spin = Time.time * m_RingSpinSpeed * Mathf.Deg2Rad;
            float size = m_RingDotSize / parentScale;
            int count = Mathf.Clamp(Mathf.RoundToInt(2f * Mathf.PI * radius / m_RingDotSpacing),
                                    Mathf.Min(m_MinRingDots, _ringDots.Count), _ringDots.Count);

            for (int i = count; i < _ringDots.Count; i++)
                _ringDots[i].enabled = false;

            for (int i = 0; i < count; i++)
            {
                float angle = spin + i * Mathf.PI * 2f / count;
                Vector2 pos = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                SpriteRenderer dot = _ringDots[i];
                dot.enabled = true;
                dot.transform.position = new Vector3(pos.x, pos.y, transform.position.z);
                dot.transform.localScale = new Vector3(size, size, 1f);
            }
        }

        private void DrawMarker(Vector2 position)
        {
            if (_marker == null)
                return;
            float pulse = 1f + m_MarkerPulse.x * Mathf.Sin(Time.time * m_MarkerPulse.y);
            float size = m_MarkerSize * pulse * (_charged ? m_ReadySizeMultiplier : 1f);

            // "Ready" pop: a quick overshoot that settles, played once when the charge completes.
            if (_popStartTime >= 0f)
            {
                float k = (Time.time - _popStartTime) / m_ReadyPopDuration;
                if (k >= 1f)
                    _popStartTime = -1f;
                else
                    size *= 1f + m_ReadyPopScale * Mathf.Sin(k * Mathf.PI) * (1f - k);
            }

            size /= ParentScale();
            _marker.enabled = true;
            _marker.transform.position = new Vector3(position.x, position.y, transform.position.z);
            _marker.transform.localScale = new Vector3(size, size, 1f);
        }

        /// <summary>Dots are sized in world units, so undo any scale inherited from the weapon rig.</summary>
        private float ParentScale()
        {
            float s = Mathf.Abs(transform.lossyScale.x);
            return s > 0.0001f ? s : 1f;
        }

        private bool AnyEnemyIn(Vector2 center, float radius)
        {
            Utils.OverlapQuery.Circle(center, radius, m_EnemyLayerMask, _hits);
            foreach (Collider2D col in _hits)
            {
                if (col.CompareTag(Constants.GameConstants.TAG_Enemy))
                    return true;
            }
            return false;
        }

#endregion
    }
}
