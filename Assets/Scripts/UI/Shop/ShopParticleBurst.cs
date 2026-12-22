using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Shop
{
    /// <summary>
    /// A one-shot burst of UI images thrown out ballistically: the water droplets when the Goddess
    /// breaks the surface or dives, and the sparkles that spray from her hands on a grant.
    /// Presentation only — <see cref="GoddessShopkeeper"/> fires it from animation events.
    ///
    /// Built from plain UI Images so it sorts with the shop canvas, on unscaled time because the
    /// shop freezes the game through <c>Time.timeScale</c>. Particles are cloned from the template
    /// child once and reused.
    /// </summary>
    public class ShopParticleBurst : MonoBehaviour
    {
        [Tooltip("Particle image. Cloned up to Count times; the template itself stays hidden.")]
        [SerializeField] private Image m_Template;

        [SerializeField] private int m_Count = 16;

        [Tooltip("Particles start spread along a horizontal line this wide, in canvas units.")]
        [SerializeField] private float m_SpreadWidth = 400f;

        [Tooltip("Empty band in the middle of that line, so a splash erupts either side of the " +
                 "Goddess instead of across her face.")]
        [SerializeField] private float m_CenterGap;

        [Tooltip("Launch angle range either side of straight up, in degrees.")]
        [SerializeField] private float m_AngleRange = 35f;

        [Tooltip("Tilts launches outward: particles left of centre lean left, right lean right.")]
        [Range(0f, 1f)]
        [SerializeField] private float m_OutwardBias = 0.6f;

        [SerializeField] private Vector2 m_SpeedRange = new(500f, 1100f);
        [SerializeField] private float m_Gravity = 2600f;
        [SerializeField] private Vector2 m_LifetimeRange = new(0.5f, 0.8f);
        [SerializeField] private Vector2 m_ScaleRange = new(0.4f, 1f);

        [Tooltip("Point each particle along its velocity (droplets). Off: spin instead (sparkles).")]
        [SerializeField] private bool m_AlignToVelocity = true;

        [Tooltip("Spin speed range in degrees per second, when not aligned to velocity.")]
        [SerializeField] private Vector2 m_SpinRange = new(-360f, 360f);

        private struct Particle
        {
            public Image Image;
            public Vector2 Start;
            public Vector2 Velocity;
            public float Lifetime;
            public float Scale;
            public float Spin;
        }

        private readonly List<Image> _pool = new();
        private Particle[] _live = System.Array.Empty<Particle>();
        private Tween _tween;

        private void OnDisable() => Stop();

        /// <summary>Throws a fresh burst from <paramref name="worldPosition"/>, cutting any previous one.</summary>
        public void Play(Vector3 worldPosition)
        {
            if (m_Template == null)
                return;

            Stop();
            var parent = (RectTransform)m_Template.transform.parent;
            Vector2 origin = parent.InverseTransformPoint(worldPosition);

            _live = new Particle[m_Count];
            float longest = 0f;
            for (int i = 0; i < m_Count; i++)
            {
                float side = m_Count > 1 ? i / (m_Count - 1f) * 2f - 1f : 0f; // -1 .. 1, left to right
                side = Mathf.Clamp(side + Random.Range(-0.15f, 0.15f), -1f, 1f);

                float angle = Random.Range(-m_AngleRange, m_AngleRange) * (1f - m_OutwardBias)
                              - side * m_AngleRange * m_OutwardBias;
                Vector2 direction = Quaternion.Euler(0f, 0f, angle) * Vector2.up;

                _live[i] = new Particle
                {
                    Image = Take(i),
                    Start = origin + Vector2.right * StartOffset(side),
                    Velocity = direction * Random.Range(m_SpeedRange.x, m_SpeedRange.y),
                    Lifetime = Random.Range(m_LifetimeRange.x, m_LifetimeRange.y),
                    Scale = Random.Range(m_ScaleRange.x, m_ScaleRange.y),
                    Spin = Random.Range(m_SpinRange.x, m_SpinRange.y),
                };
                longest = Mathf.Max(longest, _live[i].Lifetime);
                _live[i].Image.gameObject.SetActive(true);
            }

            Step(0f);
            float elapsed = 0f;
            _tween = DOTween.To(() => elapsed, t => { elapsed = t; Step(t); }, longest, longest)
                .SetEase(Ease.Linear)
                .SetUpdate(true)
                .OnComplete(Stop);
        }

        public void Stop()
        {
            _tween?.Kill();
            _tween = null;
            foreach (Image image in _pool)
                image.gameObject.SetActive(false);
        }

        private void Step(float t)
        {
            foreach (Particle p in _live)
            {
                float life = Mathf.Clamp01(t / p.Lifetime);
                if (life >= 1f)
                {
                    p.Image.gameObject.SetActive(false);
                    continue;
                }

                Vector2 velocity = p.Velocity + Vector2.down * (m_Gravity * t);
                RectTransform rect = p.Image.rectTransform;
                rect.localPosition = p.Start + p.Velocity * t + 0.5f * m_Gravity * t * t * Vector2.down;

                // Pop in fast, shrink away over the last part of the flight.
                float grow = Mathf.Clamp01(life / 0.12f);
                float shrink = 1f - Mathf.Clamp01((life - 0.6f) / 0.4f);
                rect.localScale = Vector3.one * (p.Scale * grow * shrink);

                // The droplet sprite's tail points up; trail it behind the motion.
                float angle = m_AlignToVelocity
                    ? Mathf.Atan2(-velocity.y, -velocity.x) * Mathf.Rad2Deg - 90f
                    : p.Spin * t;
                rect.localRotation = Quaternion.Euler(0f, 0f, angle);

                Color color = p.Image.color;
                color.a = shrink;
                p.Image.color = color;
            }
        }

        /// <summary>Maps -1..1 across the line, skipping the centre gap.</summary>
        private float StartOffset(float side)
        {
            float gap = Mathf.Clamp(m_CenterGap, 0f, m_SpreadWidth) * 0.5f;
            return Mathf.Sign(side) * (gap + Mathf.Abs(side) * (m_SpreadWidth * 0.5f - gap));
        }

        private Image Take(int index)
        {
            while (_pool.Count <= index)
            {
                Image clone = Instantiate(m_Template, m_Template.transform.parent);
                clone.name = m_Template.name + "_" + _pool.Count;
                clone.raycastTarget = false;
                _pool.Add(clone);
            }

            return _pool[index];
        }
    }
}
