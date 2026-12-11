using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Menu
{
    /// <summary>
    /// One tab (Character / Floatie / Weapon) along the top of the loadout grid: yellow while active,
    /// blue otherwise, with a small tick badge once the player has made that pick this visit.
    /// </summary>
    public class LoadoutTabButton : MonoBehaviour
    {
        [SerializeField] private Button m_Button;
        [SerializeField] private Image m_Background;
        [SerializeField] private TMP_Text m_Label;
        [Tooltip("Small tick shown once this category has been picked.")]
        [SerializeField] private GameObject m_DoneBadge;

        [Header("Look")]
        [SerializeField] private Sprite m_ActiveSprite;
        [SerializeField] private Sprite m_InactiveSprite;
        [SerializeField] private Color m_ActiveTint = Color.white;
        [SerializeField] private Color m_InactiveTint = Color.white;
        [SerializeField] private Color m_ActiveTextColor = new(0.36f, 0.2f, 0.06f, 1f);
        [SerializeField] private Color m_InactiveTextColor = Color.white;

        private bool _selected;
        private bool _done;

        public void Bind(Action onClick)
        {
            if (m_Button == null) return;
            m_Button.onClick.RemoveAllListeners();
            m_Button.onClick.AddListener(() => onClick?.Invoke());
        }

        public void SetSelected(bool selected, bool animate)
        {
            bool changed = selected != _selected;
            _selected = selected;

            if (m_Background != null)
            {
                Sprite target = selected ? m_ActiveSprite : m_InactiveSprite;
                if (target != null) m_Background.sprite = target;
                m_Background.color = selected ? m_ActiveTint : m_InactiveTint;
            }
            if (m_Label != null) m_Label.color = selected ? m_ActiveTextColor : m_InactiveTextColor;

            transform.DOKill(true);
            transform.localScale = Vector3.one;
            if (animate && selected && changed)
                transform.DOPunchScale(Vector3.one * 0.08f, 0.3f, 6, 0.6f).SetUpdate(true);
        }

        public void SetDone(bool done, bool animate)
        {
            if (m_DoneBadge == null) return;
            bool changed = done != _done;
            _done = done;

            Transform badge = m_DoneBadge.transform;
            badge.DOKill();
            m_DoneBadge.SetActive(done);
            badge.localScale = Vector3.one;
            if (done && animate && changed)
            {
                badge.localScale = Vector3.zero;
                badge.DOScale(1f, 0.35f).SetEase(Ease.OutBack).SetUpdate(true);
            }
        }

        private void OnDestroy()
        {
            transform.DOKill();
            if (m_DoneBadge != null) m_DoneBadge.transform.DOKill();
        }
    }
}
