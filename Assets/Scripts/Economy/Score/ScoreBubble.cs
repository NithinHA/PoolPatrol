using System;
using DG.Tweening;
using Pooling;
using TMPro;
using UnityEngine;

namespace Economy
{
    /// <summary>
    /// World-space popup showing the score one shot (or one gem pickup) earned: the final integer
    /// only, no breakdown and no "+". Floats upward and fades, then returns itself to the pool.
    /// Size, lifetime and pop grow with the score (log curve, clamped), so a big multi-kill reads
    /// differently from a lone kill at any combo level. Colour follows score tiers unless the caller
    /// tints it (kills at Mid combo and above take the level colour).
    ///
    /// Spawned by <see cref="ScoreKeeper"/> through <see cref="ObjectPoolManager"/>
    /// (<see cref="PoolableItemType.ScoreBubble"/>); call <see cref="Show"/> right after spawning.
    /// </summary>
    public class ScoreBubble : MonoBehaviour, IPoolableObject
    {
        [Serializable]
        private struct Tier
        {
            [Tooltip("Lowest score that uses this tier.")]
            public int MinScore;
            public Color Color;
        }

        [SerializeField] private TMP_Text m_Text;

        [Header("Colour tiers (ascending by Min Score). Used when the bubble isn't tinted.")]
        [SerializeField] private Tier[] m_Tiers =
        {
            new() { MinScore = 0,   Color = Color.white                },
            new() { MinScore = 40,  Color = new Color(1f, 0.85f, 0.2f) },
            new() { MinScore = 100, Color = new Color(1f, 0.4f, 0.25f) },
        };

        [Header("Weight: size and lifetime follow the score, whatever the colour")]
        [Tooltip("Scores at or below x get the minimum size/lifetime, at or above y the maximum. " +
                 "In between it follows a log curve, so going from 20 to 40 matters as much as 100 to 200.")]
        [SerializeField] private Vector2 m_ScoreRange = new(10f, 300f);
        [Tooltip("Scale at the min / max of the score range.")]
        [SerializeField] private Vector2 m_ScaleRange = new(0.8f, 1.8f);
        [Tooltip("Seconds on screen at the min / max of the score range.")]
        [SerializeField] private Vector2 m_DurationRange = new(0.45f, 1.2f);
        [Tooltip("World units risen at the min / max of the score range.")]
        [SerializeField] private Vector2 m_RiseRange = new(0.7f, 1.1f);
        [Tooltip("Pop overshoot at the min / max of the score range.")]
        [SerializeField] private Vector2 m_OvershootRange = new(1.2f, 3f);
        [Tooltip("Sorting order at the min score; heavier bubbles draw up to this many orders above lighter ones.")]
        [SerializeField] private int m_SortingSpread = 10;

        [Header("Animation")]
        [Tooltip("Fraction of the duration it stays fully opaque before fading.")]
        [Range(0f, 1f)] [SerializeField] private float m_HoldFraction = 0.4f;
        [Tooltip("Pop-in: scale starts at this fraction of the final scale.")]
        [Range(0f, 1f)] [SerializeField] private float m_PopFrom = 0.6f;

        [Header("Keep clear of the HUD (viewport 0..1)")]
        [Tooltip("Min / max viewport x the bubble's spawn point is clamped into.")]
        [SerializeField] private Vector2 m_ViewportX = new(0.1f, 0.85f);
        [Tooltip("Min / max viewport y. The top is lower so the rise never runs into the top HUD.")]
        [SerializeField] private Vector2 m_ViewportY = new(0.08f, 0.8f);

        private PoolableItemType _itemType;
        private Sequence _sequence;
        private Camera _camera;
        private Renderer _renderer;
        private int _baseSortingOrder;

        private void Awake()
        {
            _camera = Camera.main;
            if (m_Text == null)
                m_Text = GetComponentInChildren<TMP_Text>();
            _renderer = m_Text != null ? m_Text.GetComponent<Renderer>() : null;
            if (_renderer != null)
                _baseSortingOrder = _renderer.sortingOrder;
        }

        private void OnDisable()
        {
            _sequence?.Kill();
            _sequence = null;
        }

        public void Show(int score) => Show(score, null);

        /// <summary>
        /// Shows <paramref name="score"/>. <paramref name="tint"/> overrides the tier colour (the
        /// combo level's colour on kills). Size, lifetime, rise and pop always follow the score, so a
        /// big hit lands big at any combo level and a small one stays small.
        /// </summary>
        public void Show(int score, Color? tint)
        {
            float weight = WeightFor(score);
            float scale = Mathf.Lerp(m_ScaleRange.x, m_ScaleRange.y, weight);
            float duration = Mathf.Lerp(m_DurationRange.x, m_DurationRange.y, weight);
            float rise = Mathf.Lerp(m_RiseRange.x, m_RiseRange.y, weight);
            float overshoot = Mathf.Lerp(m_OvershootRange.x, m_OvershootRange.y, weight);

            transform.position = KeepOnScreen(transform.position);
            transform.localScale = Vector3.one * (scale * m_PopFrom);
            if (_renderer != null)
                _renderer.sortingOrder = _baseSortingOrder + Mathf.RoundToInt(weight * m_SortingSpread);

            m_Text.text = score.ToString();
            Color color = tint ?? TierFor(score).Color;
            color.a = 1f;
            m_Text.color = color;

            _sequence?.Kill();
            _sequence = DOTween.Sequence()
                .Join(transform.DOMoveY(transform.position.y + rise, duration).SetEase(Ease.OutCubic))
                .Join(transform.DOScale(Vector3.one * scale, Mathf.Min(0.25f, duration * 0.3f)).SetEase(Ease.OutBack, overshoot))
                .Insert(duration * m_HoldFraction, m_Text.DOFade(0f, duration * (1f - m_HoldFraction)).SetEase(Ease.InQuad))
                .OnComplete(ReturnToPool);
        }

        /// <summary>0 at or below the score range's min, 1 at or above its max, log-scaled between.</summary>
        private float WeightFor(int score)
        {
            float min = Mathf.Max(1f, m_ScoreRange.x);
            float max = Mathf.Max(min + 1f, m_ScoreRange.y);
            float clamped = Mathf.Clamp(score, min, max);
            return Mathf.InverseLerp(Mathf.Log(min), Mathf.Log(max), Mathf.Log(clamped));
        }

        private Tier TierFor(int score)
        {
            Tier best = m_Tiers is { Length: > 0 } ? m_Tiers[0] : new Tier { Color = Color.white };
            if (m_Tiers == null)
                return best;

            foreach (Tier tier in m_Tiers)
                if (score >= tier.MinScore && tier.MinScore >= best.MinScore)
                    best = tier;
            return best;
        }

        /// <summary>Nudges the spawn point inside the safe viewport rect, so it neither clips nor sits under the HUD.</summary>
        private Vector3 KeepOnScreen(Vector3 world)
        {
            if (_camera == null)
                _camera = Camera.main;
            if (_camera == null)
                return world;

            Vector3 viewport = _camera.WorldToViewportPoint(world);
            viewport.x = Mathf.Clamp(viewport.x, m_ViewportX.x, m_ViewportX.y);
            viewport.y = Mathf.Clamp(viewport.y, m_ViewportY.x, m_ViewportY.y);

            Vector3 clamped = _camera.ViewportToWorldPoint(viewport);
            clamped.z = world.z;
            return clamped;
        }

#region IPoolableObject

        public void Initialize(PoolableItemType type)
        {
            _itemType = type;
        }

        /// <summary>All per-show state is set by <see cref="Show"/>.</summary>
        public void Reset() { }

        public void ReturnToPool()
        {
            _sequence = null;
            ObjectPoolManager.Instance.ReleaseItem(_itemType, this);
        }

#endregion
    }
}
