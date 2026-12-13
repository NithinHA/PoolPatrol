using DG.Tweening;
using Player;
using Pooling;
using TMPro;
using UnityEngine;

namespace Economy
{
    /// <summary>
    /// World-space "MID!" / "HIGH!" / "MAX!" callout at the hit that raised the combo level, with a
    /// short particle burst tinted to the level colour. It sits just under the hit point, so the
    /// score bubble rising from the same spot reads as "number, then level" like a stacked badge.
    ///
    /// Spawned by <see cref="ScoreKeeper"/> through <see cref="ObjectPoolManager"/>
    /// (<see cref="PoolableItemType.ComboLevelUpPopup"/>); call <see cref="Show"/> right after
    /// spawning. Tinting only touches particle start colours, so the layers keep sharing their
    /// materials and batch with the other CFXR effects.
    /// </summary>
    public class ComboLevelUpPopup : MonoBehaviour, IPoolableObject
    {
        [SerializeField] private TMP_Text m_Text;
        [Tooltip("Burst layers tinted with the level colour. Their authored alpha is kept.")]
        [SerializeField] private ParticleSystem[] m_Tinted = System.Array.Empty<ParticleSystem>();

        [Header("Placement")]
        [Tooltip("Offset from the hit point, in world units. Negative y keeps it under the score bubble.")]
        [SerializeField] private Vector2 m_Offset = new(0f, -0.45f);
        [Tooltip("Min / max viewport x the popup is clamped into.")]
        [SerializeField] private Vector2 m_ViewportX = new(0.12f, 0.85f);
        [Tooltip("Min / max viewport y.")]
        [SerializeField] private Vector2 m_ViewportY = new(0.1f, 0.78f);

        [Header("Animation")]
        [SerializeField] private float m_PopDuration = 0.22f;
        [SerializeField] private float m_HoldDuration = 0.35f;
        [SerializeField] private float m_FadeDuration = 0.3f;
        [SerializeField] private float m_RiseDistance = 0.35f;
        [Tooltip("Scale per level (Low, Mid, High, Max). Higher levels shout louder.")]
        [SerializeField] private float[] m_LevelScale = { 0.9f, 1f, 1.15f, 1.35f };
        [Tooltip("Seconds kept alive after the text fades, so the particles finish.")]
        [SerializeField] private float m_ParticleTail = 0.25f;

        private PoolableItemType _itemType;
        private Sequence _sequence;
        private Camera _camera;
        private float[] _tintedAlpha;
        private TweenCallback _returnToPool;

        private void Awake()
        {
            _camera = Camera.main;
            if (m_Text == null)
                m_Text = GetComponentInChildren<TMP_Text>();
            _returnToPool = ReturnToPool;

            _tintedAlpha = new float[m_Tinted.Length];
            for (int i = 0; i < m_Tinted.Length; i++)
                _tintedAlpha[i] = m_Tinted[i] != null ? m_Tinted[i].main.startColor.color.a : 1f;
        }

        private void OnDisable()
        {
            _sequence?.Kill();
            _sequence = null;
        }

        public void Show(PlayerCombo.ComboLevel level, ComboStyleSO style)
        {
            ComboStyleSO.LevelStyle look = style != null
                ? style.Get(level)
                : new ComboStyleSO.LevelStyle { LevelUpText = level.ToString(), Color = Color.white };

            Vector3 position = transform.position;
            position.x += m_Offset.x;
            position.y += m_Offset.y;
            transform.position = KeepOnScreen(position);

            m_Text.text = look.LevelUpText;
            Color color = look.Color;
            color.a = 1f;
            m_Text.color = color;

            Tint(look.Color);

            float scale = ScaleFor(level);
            Transform text = m_Text.transform;
            text.localScale = Vector3.one * (scale * 0.3f);
            text.localPosition = Vector3.zero;
            text.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-8f, 8f));

            float fadeAt = m_PopDuration + m_HoldDuration;
            _sequence?.Kill();
            _sequence = DOTween.Sequence()
                .Append(text.DOScale(scale, m_PopDuration).SetEase(Ease.OutBack, 2.2f))
                .Join(text.DOLocalRotate(Vector3.zero, m_PopDuration).SetEase(Ease.OutQuad))
                .Insert(fadeAt, text.DOLocalMoveY(m_RiseDistance, m_FadeDuration).SetEase(Ease.OutCubic))
                .Insert(fadeAt, m_Text.DOFade(0f, m_FadeDuration).SetEase(Ease.InQuad))
                .AppendInterval(m_ParticleTail)
                .OnComplete(_returnToPool);

            for (int i = 0; i < m_Tinted.Length; i++)
                if (m_Tinted[i] != null)
                {
                    m_Tinted[i].Clear(true);
                    m_Tinted[i].Play(true);
                }
        }

        private float ScaleFor(PlayerCombo.ComboLevel level)
        {
            int index = (int)level;
            return m_LevelScale != null && index < m_LevelScale.Length ? m_LevelScale[index] : 1f;
        }

        private void Tint(Color color)
        {
            for (int i = 0; i < m_Tinted.Length; i++)
            {
                if (m_Tinted[i] == null)
                    continue;
                ParticleSystem.MainModule main = m_Tinted[i].main;
                Color c = color;
                c.a = _tintedAlpha[i];
                main.startColor = c;
            }
        }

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
