using UnityEngine;

namespace Enemy.Attack
{
    /// <summary>
    /// Shows where a strike will land: a dashed line along the aim and a ring at the target. It
    /// starts faint while the enemy is still tracking, then turns solid and pulses once the aim is
    /// locked, the player's cue to get off the line. Driven by an attack (see
    /// <see cref="EnemyTongueAttack"/>); reusable for any straight-line strike (a crab's claw, a
    /// charge).
    /// <para>The line is a SpriteRenderer in Tiled draw mode with its pivot at the left edge, so
    /// setting its width repeats the dash instead of stretching it.</para>
    /// </summary>
    public class StrikeTelegraph : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer m_Line;
        [SerializeField] private SpriteRenderer m_TargetRing;

        [Header("Look")]
        [SerializeField] private Color m_TrackingColor = new(1f, 1f, 1f, 0.35f);
        [SerializeField] private Color m_LockedColor = new(1f, 0.25f, 0.3f, 0.9f);
        [SerializeField] private float m_TrackingWidth = 0.06f;
        [SerializeField] private float m_LockedWidth = 0.1f;
        [Tooltip("Ring size while tracking / when locked, in world units.")]
        [SerializeField] private Vector2 m_RingSize = new(0.35f, 0.5f);
        [SerializeField] private float m_LockedPulseSpeed = 18f;
        [Tooltip("Dash scroll speed toward the target, in world units per second.")]
        [SerializeField] private float m_DashScrollSpeed = 1.5f;
        [Tooltip("Seconds the colour takes to switch to locked.")]
        [SerializeField] private float m_LockBlend = 0.08f;

        private bool _visible;
        private bool _locked;
        private float _lockBlend;
        private float _scroll;
        private float _dashLength = 0.25f;

        // Keep this object inactive in the prefab: Awake only runs on the first Show(), so it
        // must not hide anything itself.
        private void Awake()
        {
            if (m_Line != null && m_Line.sprite != null)
                _dashLength = m_Line.sprite.bounds.size.x;
        }

        public void Show()
        {
            _visible = true;
            _locked = false;
            _lockBlend = 0f;
            gameObject.SetActive(true);
        }

        public void Lock() => _locked = true;

        public void Hide()
        {
            _visible = false;
            gameObject.SetActive(false);
        }

        /// <summary>
        /// Places the telegraph: a line from <paramref name="origin"/> along
        /// <paramref name="direction"/> for <paramref name="length"/>, and the ring at
        /// <paramref name="targetDistance"/> along it.
        /// </summary>
        public void SetAim(Vector2 origin, Vector2 direction, float length, float targetDistance)
        {
            if (!_visible)
                return;

            float dt = Time.deltaTime;
            if (_locked)
                _lockBlend = m_LockBlend > 0f ? Mathf.MoveTowards(_lockBlend, 1f, dt / m_LockBlend) : 1f;
            float pulse = _locked ? 0.5f + 0.5f * Mathf.Sin(Time.time * m_LockedPulseSpeed) : 0f;

            Color color = Color.Lerp(m_TrackingColor, m_LockedColor, _lockBlend);
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

            if (m_Line != null)
            {
                Transform line = m_Line.transform;
                line.SetPositionAndRotation(origin, Quaternion.Euler(0f, 0f, angle));

                // Scroll the dashes outward by sliding the line back along itself and growing it by
                // the same amount (a dash length at most), so its far end stays put.
                _scroll = (_scroll + m_DashScrollSpeed * dt) % _dashLength;
                float scaleX = line.lossyScale.x != 0f ? line.lossyScale.x : 1f;
                line.position = (Vector3)(origin - direction * (_dashLength - _scroll));
                float width = Mathf.Lerp(m_TrackingWidth, m_LockedWidth, _lockBlend) * (1f + 0.25f * pulse);
                m_Line.size = new Vector2((length + _dashLength - _scroll) / scaleX, width / Mathf.Abs(line.lossyScale.y != 0f ? line.lossyScale.y : 1f));
                m_Line.color = color;
            }

            if (m_TargetRing != null)
            {
                Transform ring = m_TargetRing.transform;
                ring.position = origin + direction * Mathf.Min(targetDistance, length);
                float size = Mathf.Lerp(m_RingSize.x, m_RingSize.y, _lockBlend) * (1f + 0.12f * pulse);
                float spriteSize = m_TargetRing.sprite != null ? m_TargetRing.sprite.bounds.size.x : 1f;
                ring.localScale = Vector3.one * (size / spriteSize);
                ring.rotation = Quaternion.Euler(0f, 0f, Time.time * (_locked ? 240f : 60f));
                m_TargetRing.color = color;
            }
        }
    }
}
