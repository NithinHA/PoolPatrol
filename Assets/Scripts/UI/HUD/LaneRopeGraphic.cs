using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace UI.HUD
{
    /// <summary>
    /// The lives readout as a pool lane rope: one buoy per life strung on a rope tied to the avatar.
    /// Losing a life snaps a buoy off and leaves a knot; every remaining buoy shares one colour that
    /// says how many lives are left. Driven entirely by <see cref="LivesPanel"/>.
    ///
    /// There is no physics: the rope is a sum of sine waves, and a hit adds a bigger wave that fades
    /// out. Rope, buoys and shadows are one mesh from one texture, so the whole thing is a single draw
    /// call with no child objects. It redraws every frame, so keep it on its own nested Canvas.
    ///
    /// Art: all sprites must come from the same texture. The buoy is neutral grey-white and tinted here.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class LaneRopeGraphic : MaskableGraphic
    {
        private const int MaxSlots = 16;
        private const int MaxDrops = 24;
        private const int MaxRopeSegments = 48;
        private const int DropsPerSnap = 6;
        private const float Never = -100f;

        [Header("Sprites (one shared texture)")]
        [SerializeField] private Sprite m_Buoy;
        [SerializeField] private Sprite m_BuoyShine;
        [SerializeField] private Sprite m_Rope;
        [SerializeField] private Sprite m_Knot;
        [SerializeField] private Sprite m_EndFloat;
        [SerializeField] private Sprite m_Drop;

        [Header("Colour by lives left (first = 1 life, last = that many or more)")]
        [SerializeField] private Color[] m_LivesColors =
        {
            new Color(1f, 0.27f, 0.22f),
            new Color(1f, 0.56f, 0.13f),
            new Color(1f, 0.85f, 0.24f),
            Color.white
        };
        [SerializeField] private float m_ColorFadeDuration = 0.3f;

        [Header("Layout (canvas units)")]
        [Tooltip("Where the rope starts, from the left edge of this rect. Hidden behind the avatar.")]
        [SerializeField] private float m_RopeStart = 50f;
        [Tooltip("Centre of the first buoy, from the left edge of this rect.")]
        [SerializeField] private float m_FirstBuoy = 104f;
        [SerializeField] private float m_Spacing = 58f;
        [Tooltip("Longest run from the first to the last buoy. Extra max lives tighten the spacing past this.")]
        [SerializeField] private float m_MaxRun = 350f;
        [SerializeField] private float m_EndGap = 46f;
        [SerializeField] private Vector2 m_BuoySize = new Vector2(44f, 64f);
        [Tooltip("Buoys slim down so they never take more than this share of the spacing.")]
        [SerializeField, Range(0.3f, 1f)] private float m_MaxBuoyFill = 0.78f;
        [SerializeField] private float m_RopeThickness = 15f;
        [SerializeField, Range(8, MaxRopeSegments)] private int m_RopeSegments = 28;
        [SerializeField] private float m_KnotSize = 19f;
        [SerializeField] private float m_EndFloatSize = 30f;
        [SerializeField] private Vector2 m_ShadowOffset = new Vector2(3f, -6f);
        [SerializeField] private Color m_ShadowColor = new Color(0f, 0f, 0f, 0.28f);

        [Header("Motion")]
        [SerializeField] private float m_Sag = 11f;
        [SerializeField] private float m_SagPerLostLife = 2f;
        [SerializeField] private float m_IdleSway = 3f;
        [SerializeField] private float m_WhipHeight = 19f;
        [SerializeField] private float m_WhipDuration = 1.3f;
        [Tooltip("Share of the hit whip used when a life is gained.")]
        [SerializeField, Range(0f, 1f)] private float m_HealWhip = 0.45f;
        [SerializeField] private float m_PopInDuration = 0.5f;

        [Header("Snapped buoy")]
        [SerializeField] private Vector2 m_SnapVelocity = new Vector2(55f, 230f);
        [SerializeField] private float m_SnapGravity = 950f;
        [SerializeField] private float m_SnapSpin = -420f;
        [SerializeField] private float m_SnapDuration = 0.85f;

        [Header("Last life")]
        [SerializeField] private float m_LowPulse = 0.1f;
        [SerializeField] private float m_LowPulseSpeed = 8f;

        private struct Slot
        {
            public bool On;
            public float PopAt;
            public bool Falling;
            public float FallAt;
            public Vector2 FallFrom;
            public float FallAngle;
            public Color FallColor;
        }

        private struct Drop
        {
            public Vector2 From;
            public Vector2 Velocity;
            public float At;
            public float Size;
        }

        private readonly Slot[] _slots = new Slot[MaxSlots];
        private readonly Drop[] _drops = new Drop[MaxDrops];
        private int _nextDrop;

        // Rope pose for the current redraw, so the shadow pass reuses the maths of the main pass.
        private readonly Vector2[] _ropePoints = new Vector2[MaxRopeSegments + 1];
        private readonly Vector2[] _ropeNormals = new Vector2[MaxRopeSegments + 1];
        private readonly Vector2[] _slotPoints = new Vector2[MaxSlots];
        private readonly float[] _slotAngles = new float[MaxSlots];
        private Vector2 _endPoint;

        private int _lives;
        private int _max;
        private bool _built;

        // Own clock: unscaled so it moves while the Goddess shop freezes timeScale, clamped so a
        // loading hitch doesn't swallow an animation.
        private float _time;
        private float _whipAt = Never;
        private float _whipStrength;
        private float _spacing;
        private Color _colorFrom = Color.white;
        private Color _colorTo = Color.white;
        private float _colorAt = Never;

        public override Texture mainTexture => m_Buoy != null ? m_Buoy.texture : s_WhiteTexture;

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
            for (int i = 0; i < MaxDrops; i++)
                _drops[i].At = Never;
        }

        /// <summary>Shows <paramref name="lives"/> buoys and knots for the rest of <paramref name="max"/>.</summary>
        public void SetLives(int lives, int max, bool animate)
        {
            max = Mathf.Clamp(max, 0, MaxSlots);
            lives = Mathf.Clamp(lives, 0, max);
            animate &= _built;

            if (_built && lives == _lives && max == _max)
                return;

            int previous = _lives;
            Color shown = CurrentColor();

            _max = max;
            if (!animate)
                _spacing = TargetSpacing();

            for (int i = 0; i < MaxSlots; i++)
            {
                bool on = i < lives;
                if (on == _slots[i].On)
                    continue;

                if (animate && !on)
                    Snap(ref _slots[i], i, shown);
                else
                    _slots[i].PopAt = animate ? _time : Never;

                _slots[i].On = on;
            }

            _lives = lives;
            _built = true;

            _colorTo = ColorFor(lives);
            _colorFrom = animate ? shown : _colorTo;
            _colorAt = animate ? _time : Never;

            if (animate && lives != previous)
            {
                _whipAt = _time;
                _whipStrength = lives < previous ? 1f : m_HealWhip;
            }

            SetVerticesDirty();
        }

        private void Update()
        {
            if (!_built)
                return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _time += dt;
            _spacing = Mathf.Lerp(_spacing, TargetSpacing(), 1f - Mathf.Exp(-9f * dt));
            SetVerticesDirty();
        }

        private void Snap(ref Slot slot, int index, Color shown)
        {
            float x = BuoyX(index);
            slot.Falling = true;
            slot.FallAt = _time;
            slot.FallFrom = new Vector2(x, RopeY(x));
            slot.FallAngle = RopeAngle(x);
            slot.FallColor = shown;

            for (int i = 0; i < DropsPerSnap; i++)
            {
                float angle = Mathf.Lerp(20f, 160f, i / (DropsPerSnap - 1f)) * Mathf.Deg2Rad;
                float speed = i % 2 == 0 ? 210f : 150f;
                _drops[_nextDrop] = new Drop
                {
                    From = slot.FallFrom,
                    Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed,
                    At = _time,
                    Size = i % 2 == 0 ? 13f : 9f
                };
                _nextDrop = (_nextDrop + 1) % MaxDrops;
            }
        }

        // ── Shape ───────────────────────────────────────────────────────────

        private float TargetSpacing() => _max > 1 ? Mathf.Min(m_Spacing, m_MaxRun / (_max - 1)) : m_Spacing;

        private float BuoyX(int index) => m_FirstBuoy + index * _spacing;

        private float RopeEnd => BuoyX(Mathf.Max(0, _max - 1)) + m_EndGap;

        /// <summary>Height of the rope at <paramref name="x"/>, relative to the rect's centre line.</summary>
        private float RopeY(float x)
        {
            float u = Mathf.Clamp01((x - m_RopeStart) / Mathf.Max(1f, RopeEnd - m_RopeStart));
            float arch = Mathf.Sin(u * Mathf.PI);

            float y = 4f - arch * (m_Sag + m_SagPerLostLife * (_max - _lives));
            y += Mathf.Sin(u * 11f - _time * 2.4f) * m_IdleSway * u;

            float t = (_time - _whipAt) / m_WhipDuration;
            if (t < 1f)
            {
                float fade = 1f - t;
                y += Mathf.Sin(u * 13f - _time * 17f) * m_WhipHeight * _whipStrength * fade * fade * Mathf.Sin(u * Mathf.PI * 0.75f);
            }
            return y;
        }

        /// <summary>Slope of the rope at <paramref name="x"/>, in radians.</summary>
        private float RopeAngle(float x) => Mathf.Atan2(RopeY(x + 5f) - RopeY(x - 5f), 10f);

        private Color ColorFor(int lives)
        {
            if (m_LivesColors == null || m_LivesColors.Length == 0)
                return Color.white;
            return m_LivesColors[Mathf.Clamp(lives - 1, 0, m_LivesColors.Length - 1)];
        }

        private Color CurrentColor() =>
            Color.Lerp(_colorFrom, _colorTo, (_time - _colorAt) / Mathf.Max(0.01f, m_ColorFadeDuration));

        private static float OutBack(float t)
        {
            t = Mathf.Clamp01(t) - 1f;
            return 1f + 2.7f * t * t * t + 1.7f * t * t;
        }

        // ── Mesh ────────────────────────────────────────────────────────────

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!_built || _max == 0 || m_Buoy == null)
                return;

            Rect rect = rectTransform.rect;
            Vector2 origin = new Vector2(rect.xMin, rect.center.y);

            PoseRope();
            Draw(vh, origin + m_ShadowOffset, true);
            Draw(vh, origin, false);
            DrawSnapped(vh, origin);
        }

        private void PoseRope()
        {
            float end = RopeEnd;
            float step = (end - m_RopeStart) / m_RopeSegments;
            float half = m_RopeThickness * 0.5f;

            for (int i = 0; i <= m_RopeSegments; i++)
            {
                float x = m_RopeStart + step * i;
                _ropePoints[i] = new Vector2(x, RopeY(x));
            }

            for (int i = 0; i <= m_RopeSegments; i++)
            {
                Vector2 along = _ropePoints[Mathf.Min(i + 1, m_RopeSegments)] - _ropePoints[Mathf.Max(i - 1, 0)];
                _ropeNormals[i] = new Vector2(-along.y, along.x).normalized * half;
            }

            for (int i = 0; i < _max; i++)
            {
                float x = BuoyX(i);
                _slotPoints[i] = new Vector2(x, RopeY(x));
                _slotAngles[i] = _slots[i].On ? RopeAngle(x) + Mathf.Sin(_time * 2f + i) * 0.05f : 0f;
            }

            _endPoint = new Vector2(end, RopeY(end));
        }

        private void Draw(VertexHelper vh, Vector2 origin, bool shadow)
        {
            Color plain = shadow ? m_ShadowColor : Color.white;
            Color buoyColor = shadow ? m_ShadowColor : CurrentColor();

            DrawRope(vh, origin, plain);

            Quad(vh, m_EndFloat, origin + _endPoint, Vector2.one * m_EndFloatSize, 0f, plain);

            float width = Mathf.Min(m_BuoySize.x, _spacing * m_MaxBuoyFill);
            float pulse = _lives == 1 ? 1f + Mathf.Sin(_time * m_LowPulseSpeed) * m_LowPulse : 1f;

            for (int i = 0; i < _max; i++)
            {
                Vector2 pos = origin + _slotPoints[i];

                if (!_slots[i].On)
                {
                    Quad(vh, m_Knot, pos, Vector2.one * m_KnotSize, 0f, plain);
                    continue;
                }

                float scale = OutBack((_time - _slots[i].PopAt) / m_PopInDuration) * pulse;
                float angle = _slotAngles[i];
                Vector2 size = new Vector2(width, m_BuoySize.y) * scale;
                Quad(vh, m_Buoy, pos, size, angle, buoyColor);
                if (!shadow)
                    Quad(vh, m_BuoyShine, pos, size, angle, plain);
            }
        }

        private void DrawRope(VertexHelper vh, Vector2 origin, Color tint)
        {
            if (m_Rope == null)
                return;

            Vector4 uv = DataUtility.GetOuterUV(m_Rope);
            Color32 color32 = tint * color;

            // Two vertices more per joint than a plain strip: each segment repeats the whole rope
            // tile, so neighbours need their own UVs but share positions (no gaps at bends).
            Vector2 lastTop = default, lastBottom = default;
            for (int i = 0; i <= m_RopeSegments; i++)
            {
                Vector2 pos = origin + _ropePoints[i];
                Vector2 top = pos + _ropeNormals[i];
                Vector2 bottom = pos - _ropeNormals[i];

                if (i > 0)
                {
                    int v = vh.currentVertCount;
                    vh.AddVert(lastBottom, color32, new Vector4(uv.x, uv.y));
                    vh.AddVert(lastTop, color32, new Vector4(uv.x, uv.w));
                    vh.AddVert(top, color32, new Vector4(uv.z, uv.w));
                    vh.AddVert(bottom, color32, new Vector4(uv.z, uv.y));
                    vh.AddTriangle(v, v + 1, v + 2);
                    vh.AddTriangle(v + 2, v + 3, v);
                }

                lastTop = top;
                lastBottom = bottom;
            }
        }

        private void DrawSnapped(VertexHelper vh, Vector2 origin)
        {
            float width = Mathf.Min(m_BuoySize.x, _spacing * m_MaxBuoyFill);

            for (int i = 0; i < MaxSlots; i++)
            {
                if (!_slots[i].Falling)
                    continue;

                float t = _time - _slots[i].FallAt;
                if (t >= m_SnapDuration)
                {
                    _slots[i].Falling = false;
                    continue;
                }

                Vector2 pos = origin + _slots[i].FallFrom + m_SnapVelocity * t + new Vector2(0f, -0.5f * m_SnapGravity * t * t);
                float angle = _slots[i].FallAngle + m_SnapSpin * Mathf.Deg2Rad * t;
                float alpha = Mathf.Clamp01((m_SnapDuration - t) / (m_SnapDuration * 0.35f));
                // A quick swell sells the snap before gravity takes over.
                Vector2 size = new Vector2(width, m_BuoySize.y) * (1f + 0.25f * Mathf.Clamp01(1f - t / 0.18f));

                Color body = _slots[i].FallColor;
                body.a = alpha;
                Quad(vh, m_Buoy, pos, size, angle, body);
                Quad(vh, m_BuoyShine, pos, size, angle, new Color(1f, 1f, 1f, alpha));
            }

            const float dropLife = 0.55f;
            for (int i = 0; i < MaxDrops; i++)
            {
                float t = _time - _drops[i].At;
                if (t >= dropLife)
                    continue;

                float left = 1f - t / dropLife;
                Vector2 pos = origin + _drops[i].From + _drops[i].Velocity * t + new Vector2(0f, -0.5f * m_SnapGravity * 0.6f * t * t);
                Quad(vh, m_Drop, pos, Vector2.one * (_drops[i].Size * (0.4f + 0.6f * left)), 0f, new Color(1f, 1f, 1f, Mathf.Clamp01(left * 2f)));
            }
        }

        private void Quad(VertexHelper vh, Sprite sprite, Vector2 centre, Vector2 size, float angle, Color tint)
        {
            if (sprite == null || size.x <= 0f)
                return;

            Vector4 uv = DataUtility.GetOuterUV(sprite);
            Color32 color32 = tint * color;
            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);
            Vector2 right = new Vector2(cos, sin) * (size.x * 0.5f);
            Vector2 up = new Vector2(-sin, cos) * (size.y * 0.5f);

            int v = vh.currentVertCount;
            vh.AddVert(centre - right - up, color32, new Vector4(uv.x, uv.y));
            vh.AddVert(centre - right + up, color32, new Vector4(uv.x, uv.w));
            vh.AddVert(centre + right + up, color32, new Vector4(uv.z, uv.w));
            vh.AddVert(centre + right - up, color32, new Vector4(uv.z, uv.y));
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v + 2, v + 3, v);
        }
    }
}
