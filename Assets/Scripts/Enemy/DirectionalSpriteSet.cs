using System;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// Faces a character toward a direction by swapping its sprite (8-way) instead of rotating its
    /// transform, which would tip 3/4-view art over. Five views are drawn (front, back and three
    /// sides); the other three side views reuse them mirrored via <see cref="SpriteRenderer.flipX"/>.
    /// Any sprite left empty keeps the renderer's current sprite, so a two-sprite character
    /// (front + side) still flips correctly.
    /// <para>Optionally the renderer also turns by the leftover angle between the true direction
    /// and the nearest drawn view (at most 22.5°), so a top-down character turns smoothly instead
    /// of snapping between eight poses.</para>
    /// Shared by movement (face where it swims) and attacks (face what it targets).
    /// </summary>
    [Serializable]
    public class DirectionalSpriteSet
    {
        [SerializeField] private SpriteRenderer m_Renderer;
        [SerializeField] private Sprite m_Front;   // facing down  (S)
        [SerializeField] private Sprite m_Back;    // facing up    (N)
        [Tooltip("Diagonal view toward the camera: facing down-left (SW), or down-right (SE) when the side art faces right.")]
        [SerializeField] private Sprite m_Left45;
        [Tooltip("Side view: facing left (W), or right (E) when the side art faces right.")]
        [SerializeField] private Sprite m_Left90;
        [Tooltip("Diagonal view away from the camera: facing up-left (NW), or up-right (NE) when the side art faces right.")]
        [SerializeField] private Sprite m_Left135;

        [Tooltip("The three side sprites are drawn facing right instead of left.")]
        [SerializeField] private bool m_SidesFaceRight;
        [Tooltip("How much of the leftover angle (up to 22.5°) the renderer turns by. 0 = snaps " +
                 "between the eight views (3/4 art); 1 = faces exactly (top-down art).")]
        [Range(0f, 1f)] [SerializeField] private float m_TurnBetweenViews;

        public bool IsAssigned => m_Renderer != null;
        public SpriteRenderer Renderer => m_Renderer;

        /// <summary>The last direction passed to <see cref="Face"/>.</summary>
        public Vector2 LastDirection { get; private set; } = Vector2.down;

        /// <summary>
        /// Picks the sprite for <paramref name="direction"/>. The circle is split into eight 45°
        /// octants CCW from +X (right). Front/Back are symmetric so never flip.
        /// </summary>
        public void Face(Vector2 direction)
        {
            if (m_Renderer == null || direction == Vector2.zero)
                return;

            LastDirection = direction;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            int nearest = Mathf.RoundToInt(angle / 45f);
            int octant = nearest < 0 ? nearest + 8 : nearest; // 0..7

            Sprite sprite;
            bool flip;
            switch (octant)
            {
                case 0: sprite = m_Left90;  flip = true;  break; // right      (E)
                case 1: sprite = m_Left135; flip = true;  break; // up-right   (NE)
                case 2: sprite = m_Back;    flip = false; break; // up         (N)
                case 3: sprite = m_Left135; flip = false; break; // up-left    (NW)
                case 4: sprite = m_Left90;  flip = false; break; // left       (W)
                case 5: sprite = m_Left45;  flip = false; break; // down-left  (SW)
                case 6: sprite = m_Front;   flip = false; break; // down       (S)
                case 7: sprite = m_Left45;  flip = true;  break; // down-right (SE)
                default: sprite = m_Front;  flip = false; break;
            }

            if (sprite != null)
                m_Renderer.sprite = sprite;
            // Front/Back have no handedness: keep whichever side the character was last facing.
            if (octant != 2 && octant != 6)
                m_Renderer.flipX = flip != m_SidesFaceRight;

            if (m_TurnBetweenViews > 0f)
            {
                float leftover = Mathf.DeltaAngle(nearest * 45f, angle) * m_TurnBetweenViews;
                m_Renderer.transform.localRotation = Quaternion.Euler(0f, 0f, leftover);
            }
        }

        /// <summary>Re-applies the last direction, e.g. after <see cref="CopySpritesFrom"/>.</summary>
        public void Refresh() => Face(LastDirection);

        /// <summary>
        /// Takes the five views of <paramref name="other"/> (and its handedness), keeping this set's
        /// renderer. Lets a death effect swap a whole look at once (the turtle losing its dome).
        /// </summary>
        public void CopySpritesFrom(DirectionalSpriteSet other)
        {
            if (other == null)
                return;
            m_Front = other.m_Front;
            m_Back = other.m_Back;
            m_Left45 = other.m_Left45;
            m_Left90 = other.m_Left90;
            m_Left135 = other.m_Left135;
            m_SidesFaceRight = other.m_SidesFaceRight;
        }
    }
}
