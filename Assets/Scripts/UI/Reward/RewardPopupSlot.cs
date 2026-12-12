using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Reward
{
    /// <summary>
    /// One item in the reward screen's multi-item row: rotating rays, the item art and a name pill.
    /// The prefab holds one template slot; <see cref="RewardPopup"/> clones it as needed and reuses clones.
    /// </summary>
    public class RewardPopupSlot : MonoBehaviour
    {
        [SerializeField] private RectTransform m_Rays;
        [SerializeField] private RectTransform m_IconHolder;
        [SerializeField] private Image m_Icon;
        [SerializeField] private RectTransform m_Pill;
        [SerializeField] private TMP_Text m_Label;

        public RectTransform Rect => (RectTransform)transform;

        public void Bind(RewardEntry entry)
        {
            m_Icon.sprite = entry.Icon;
            m_Icon.enabled = entry.Icon != null;
            m_Icon.preserveAspect = true;
            m_Label.text = entry.Name;
        }

        /// <summary>Pops in after <paramref name="delay"/>, then keeps the rays turning and the art bobbing.</summary>
        public void PlayIn(float delay)
        {
            Kill();
            Rect.localScale = Vector3.zero;
            m_Pill.localScale = Vector3.zero;
            m_IconHolder.anchoredPosition = Vector2.zero;
            m_Rays.localRotation = Quaternion.identity;

            Rect.DOScale(1f, 0.4f).SetEase(Ease.OutBack).SetDelay(delay).SetUpdate(true);
            m_Pill.DOScale(1f, 0.3f).SetEase(Ease.OutBack).SetDelay(delay + 0.2f).SetUpdate(true);
            m_Rays.DORotate(new Vector3(0f, 0f, -360f), 14f, RotateMode.FastBeyond360)
                .SetLoops(-1).SetEase(Ease.Linear).SetUpdate(true);
            m_IconHolder.DOAnchorPosY(10f, 1.2f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo)
                .SetDelay(delay + 0.4f).SetUpdate(true);
        }

        public void Kill()
        {
            Rect.DOKill();
            m_Pill.DOKill();
            m_Rays.DOKill();
            m_IconHolder.DOKill();
        }

        private void OnDisable() => Kill();
    }
}
