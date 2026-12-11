using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Menu
{
    /// <summary>
    /// One tile in the <see cref="LoadoutGridUI"/>: an item's icon on a light-blue card that turns yellow
    /// and shows a green tick while it is the selected item. Pops when picked.
    /// </summary>
    public class LoadoutCard : MonoBehaviour
    {
        [SerializeField] private Button m_Button;
        [SerializeField] private Image m_Background;
        [Tooltip("Optional solid shape behind the glossy, semi-transparent background, so its colour reads true.")]
        [SerializeField] private Image m_Underlay;
        [SerializeField] private Image m_Icon;
        [Tooltip("Green tick badge shown on the selected card.")]
        [SerializeField] private GameObject m_CheckBadge;
        [Tooltip("The part that pops on selection (usually the card's visual root).")]
        [SerializeField] private RectTransform m_AnimateRoot;

        [Header("Look")]
        [SerializeField] private Sprite m_NormalSprite;
        [SerializeField] private Sprite m_SelectedSprite;
        [Tooltip("Background tint. The glossy yellow sprite is pale on its own; tint it gold when selected.")]
        [SerializeField] private Color m_NormalTint = Color.white;
        [SerializeField] private Color m_SelectedTint = new(1f, 0.82f, 0.25f, 1f);
        [SerializeField] private Color m_NormalUnderlayColor = new(0.78f, 0.92f, 1f, 1f);
        [SerializeField] private Color m_SelectedUnderlayColor = new(1f, 0.83f, 0.18f, 1f);

        private Action _onClicked;
        private Tween _popTween;
        private bool _selected;

        private void Awake()
        {
            if (m_Button != null) m_Button.onClick.AddListener(() => _onClicked?.Invoke());
        }

        public void Set(Sprite icon, bool selected, Action onClicked)
        {
            gameObject.SetActive(true);
            _onClicked = onClicked;

            if (m_Icon != null)
            {
                m_Icon.sprite = icon;
                m_Icon.enabled = icon != null;
            }

            SetSelected(selected, false);
        }

        public void SetSelected(bool selected, bool animate)
        {
            bool changed = selected != _selected;
            _selected = selected;

            if (m_Background != null)
            {
                Sprite target = selected ? m_SelectedSprite : m_NormalSprite;
                if (target != null) m_Background.sprite = target;
                m_Background.color = selected ? m_SelectedTint : m_NormalTint;
            }
            if (m_Underlay != null) m_Underlay.color = selected ? m_SelectedUnderlayColor : m_NormalUnderlayColor;
            if (m_CheckBadge != null) m_CheckBadge.SetActive(selected);

            if (animate && selected && changed) Pop();
            else if (!animate) ResetScale();
        }

        public void Hide()
        {
            ResetScale();
            gameObject.SetActive(false);
        }

        private void Pop()
        {
            RectTransform root = m_AnimateRoot != null ? m_AnimateRoot : (RectTransform)transform;
            _popTween?.Kill(true);
            root.localScale = Vector3.one;
            _popTween = root.DOPunchScale(Vector3.one * 0.14f, 0.35f, 6, 0.6f).SetUpdate(true);

            if (m_CheckBadge != null)
            {
                Transform badge = m_CheckBadge.transform;
                badge.DOKill();
                badge.localScale = Vector3.zero;
                badge.DOScale(1f, 0.3f).SetEase(Ease.OutBack).SetUpdate(true);
            }
        }

        private void ResetScale()
        {
            _popTween?.Kill();
            RectTransform root = m_AnimateRoot != null ? m_AnimateRoot : (RectTransform)transform;
            root.localScale = Vector3.one;
            if (m_CheckBadge != null)
            {
                m_CheckBadge.transform.DOKill();
                m_CheckBadge.transform.localScale = Vector3.one;
            }
        }

        private void OnDestroy()
        {
            _popTween?.Kill();
            if (m_CheckBadge != null) m_CheckBadge.transform.DOKill();
        }
    }
}
