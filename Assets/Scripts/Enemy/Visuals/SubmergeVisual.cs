using DG.Tweening;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// Sinks a visual below the water surface and brings it back up, as a look only: it never moves
    /// the physics root. Two independent values drive it:
    /// <list type="bullet">
    /// <item><b>Depth</b> (0 = at the surface, 1 = submerged): blue tint, see-through, smaller and
    /// slightly lower, bubbles rising.</item>
    /// <item><b>Visibility</b> (1 = shown, 0 = gone): an extra fade on top, for things that appear
    /// out of the deep or vanish into it.</item>
    /// </list>
    /// Spawn sequences (rise from the water), death sequences (sink away) and movement (a turtle
    /// diving) all animate through this, so every enemy reads "underwater" the same way.
    /// </summary>
    public class SubmergeVisual : MonoBehaviour
    {
        [Tooltip("Visual-only transform that is offset and scaled. Never the physics root. " +
                 "Empty = this transform.")]
        [SerializeField] private Transform m_Target;
        [Tooltip("Renderers tinted and faded. Empty = every SpriteRenderer under the target.")]
        [SerializeField] private SpriteRenderer[] m_Renderers;
        [Tooltip("Optional: its shadow and waterline ring fade out as this goes under.")]
        [SerializeField] private WaterContactFX m_WaterContact;

        [Header("Submerged look")]
        [SerializeField] private Color m_DepthTint = new(0.35f, 0.7f, 1f, 1f);
        [Range(0f, 1f)] [SerializeField] private float m_SubmergedAlpha = 0.4f;
        [SerializeField] private float m_SubmergedScale = 0.85f;
        [SerializeField] private Vector2 m_SubmergedOffset = new(0f, -0.12f);

        [Header("Bubbles (optional)")]
        [Tooltip("Plays while the depth is past halfway.")]
        [SerializeField] private ParticleSystem m_Bubbles;

        private Color[] _baseColors;
        private Vector3 _baseLocalPosition;
        private Vector3 _baseLocalScale;
        private float _depth;
        private float _visibility = 1f;
        private Tween _depthTween;
        private Tween _visibilityTween;
        private bool _initialised;

        public float Depth => _depth;
        public float Visibility => _visibility;
        public bool IsSubmerged => _depth > 0.5f;

        private void Awake() => Initialise();

        private void OnDestroy()
        {
            _depthTween?.Kill();
            _visibilityTween?.Kill();
        }

        private void Initialise()
        {
            if (_initialised)
                return;
            _initialised = true;

            if (m_Target == null)
                m_Target = transform;
            if (m_Renderers == null || m_Renderers.Length == 0)
                m_Renderers = m_Target.GetComponentsInChildren<SpriteRenderer>(true);

            _baseColors = new Color[m_Renderers.Length];
            for (int i = 0; i < m_Renderers.Length; i++)
                _baseColors[i] = m_Renderers[i] != null ? m_Renderers[i].color : Color.white;

            _baseLocalPosition = m_Target.localPosition;
            _baseLocalScale = m_Target.localScale;

            if (m_Bubbles != null)
                m_Bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>Jumps straight to a look, killing any running animation.</summary>
        public void SetState(float depth, float visibility)
        {
            Initialise();
            _depthTween?.Kill();
            _visibilityTween?.Kill();
            _depth = depth;
            _visibility = visibility;
            Apply();
        }

        // These tweens are owned here (a new call replaces the running one) and killed in OnDestroy.
        // Callers that choreograph several steps should start them from sequence callbacks rather
        // than nesting them in a Sequence, since DOTween can't kill a nested tween on its own.

        /// <summary>Animates the depth (0 = surface, 1 = submerged).</summary>
        public Tween DiveTo(float depth, float duration, Ease ease = Ease.InOutSine)
        {
            Initialise();
            _depthTween?.Kill();
            _depthTween = DOTween.To(() => _depth, v => { _depth = v; Apply(); }, depth, duration)
                .SetEase(ease);
            return _depthTween;
        }

        /// <summary>Animates the extra fade (1 = shown, 0 = gone).</summary>
        public Tween FadeTo(float visibility, float duration, Ease ease = Ease.Linear)
        {
            Initialise();
            _visibilityTween?.Kill();
            _visibilityTween = DOTween.To(() => _visibility, v => { _visibility = v; Apply(); }, visibility, duration)
                .SetEase(ease);
            return _visibilityTween;
        }

        private void Apply()
        {
            float depth = _depth;
            m_Target.localPosition = _baseLocalPosition + (Vector3)(m_SubmergedOffset * depth);
            m_Target.localScale = _baseLocalScale * Mathf.LerpUnclamped(1f, m_SubmergedScale, depth);

            float alpha = Mathf.Lerp(1f, m_SubmergedAlpha, depth) * _visibility;
            for (int i = 0; i < m_Renderers.Length; i++)
            {
                SpriteRenderer sr = m_Renderers[i];
                if (sr == null)
                    continue;
                Color baseColor = _baseColors[i];
                Color c = Color.Lerp(baseColor, baseColor * m_DepthTint, depth);
                c.a = baseColor.a * alpha;
                sr.color = c;
            }

            if (m_WaterContact != null)
                m_WaterContact.SetPresence((1f - depth) * _visibility);

            if (m_Bubbles != null)
            {
                bool bubbling = depth > 0.5f && _visibility > 0.05f;
                if (bubbling && !m_Bubbles.isEmitting)
                    m_Bubbles.Play(true);
                else if (!bubbling && m_Bubbles.isEmitting)
                    m_Bubbles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}
