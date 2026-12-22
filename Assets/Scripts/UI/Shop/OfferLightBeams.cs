using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Shop
{
    /// <summary>
    /// Soft light rays from behind the Goddess up to each offer bubble (shop mockup). Presentation
    /// only, and passive: every frame each beam is stretched from the origin to its bubble and takes
    /// its strength from that bubble's own fade and scale. So beams grow out with the intro, fade
    /// with a pop, follow a float-away and shrink on close without being told.
    ///
    /// Put this under the backdrop so the beams draw behind the Goddess. One child Image is the
    /// template (light_beam sprite, pivot bottom-centre); the rest are cloned from it.
    /// </summary>
    public class OfferLightBeams : MonoBehaviour
    {
        [Tooltip("Beam image, pivot bottom-centre. Cloned once per bubble.")]
        [SerializeField] private Image m_BeamTemplate;

        [SerializeField] private Color m_Color = new(0.75f, 0.95f, 1f, 0.4f);

        [Tooltip("Beam width at the bubble, as a fraction of the bubble's width.")]
        [SerializeField] private float m_WidthFraction = 0.8f;

        [Tooltip("How far short of the bubble centre the beam stops, as a fraction of its radius.")]
        [SerializeField] private float m_EndInset = 0.2f;

        [Tooltip("Gentle shimmer: alpha swings by this fraction.")]
        [Range(0f, 1f)]
        [SerializeField] private float m_Shimmer = 0.2f;

        [SerializeField] private float m_ShimmerPeriod = 2.2f;

        private readonly List<Image> _beams = new();
        private readonly List<RectTransform> _targets = new();
        private readonly List<CanvasGroup> _groups = new();

        private Transform _origin;

        /// <summary>Points one beam at each card. Safe to call again with the same cards.</summary>
        public void Bind(Transform origin, IReadOnlyList<AbilityOfferCard> cards)
        {
            _origin = origin;
            _targets.Clear();
            _groups.Clear();

            foreach (AbilityOfferCard card in cards)
            {
                if (card == null)
                    continue;

                _targets.Add((RectTransform)card.transform);
                _groups.Add(null); // OfferBubble adds the CanvasGroup lazily; looked up in LateUpdate.
            }

            if (m_BeamTemplate == null)
                return;

            m_BeamTemplate.raycastTarget = false;
            while (_beams.Count < _targets.Count)
            {
                Image beam = _beams.Count == 0 ? m_BeamTemplate : Instantiate(m_BeamTemplate, m_BeamTemplate.transform.parent);
                _beams.Add(beam);
            }

            LateUpdate();
        }

        private void LateUpdate()
        {
            if (_origin == null || m_BeamTemplate == null)
                return;

            var parent = (RectTransform)m_BeamTemplate.transform.parent;
            Vector2 start = parent.InverseTransformPoint(_origin.position);
            float shimmer = 1f - m_Shimmer * 0.5f * (1f + Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / m_ShimmerPeriod));

            for (int i = 0; i < _beams.Count; i++)
            {
                Image beam = _beams[i];
                RectTransform target = i < _targets.Count ? _targets[i] : null;

                float strength = Strength(i, target);
                if (strength <= 0.001f)
                {
                    beam.enabled = false;
                    continue;
                }

                Vector2 end = parent.InverseTransformPoint(target.position);
                Vector2 toEnd = end - start;
                float radius = target.rect.height * 0.5f * target.localScale.y;
                float length = Mathf.Max(0f, toEnd.magnitude - radius * m_EndInset);

                RectTransform rect = beam.rectTransform;
                rect.localPosition = start;
                rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(toEnd.y, toEnd.x) * Mathf.Rad2Deg - 90f);
                rect.sizeDelta = new Vector2(target.rect.width * target.localScale.x * m_WidthFraction, length);

                Color color = m_Color;
                color.a *= strength * shimmer;
                beam.color = color;
                beam.enabled = true;
            }
        }

        /// <summary>0..1: how visible the bubble is right now (its fade times its scale).</summary>
        private float Strength(int index, RectTransform target)
        {
            if (target == null || !target.gameObject.activeInHierarchy)
                return 0f;

            if (_groups[index] == null)
                _groups[index] = target.GetComponent<CanvasGroup>();

            float alpha = _groups[index] != null ? _groups[index].alpha : 1f;
            return alpha * Mathf.Clamp01(target.localScale.x);
        }
    }
}
