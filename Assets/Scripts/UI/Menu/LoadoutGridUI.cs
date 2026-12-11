using System;
using System.Collections.Generic;
using DG.Tweening;
using Loadout;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UI.Menu
{
    /// <summary>
    /// The paged item grid on the loadout screen, shared by the Character / Floatie / Weapon tabs. Shows
    /// one card per unlocked option (locked ones live in the Shop), a page at a time, with arrows, page
    /// dots and swipe to move between pages. Indices are always absolute into the full option list, so
    /// the screen and service never see the filtering. Fires <see cref="OnPicked"/> when a card is tapped.
    /// </summary>
    public class LoadoutGridUI : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [Header("Cards")]
        [Tooltip("Holds the cards (GridLayoutGroup). Slides and fades when the page changes.")]
        [SerializeField] private RectTransform m_Page;
        [SerializeField] private LoadoutCard m_CardPrefab;
        [Min(1)] [SerializeField] private int m_PageSize = 8;

        [Header("Paging")]
        [SerializeField] private Button m_PrevButton;
        [SerializeField] private Button m_NextButton;
        [Tooltip("Parent of the page dots. Its first child is the dot template.")]
        [SerializeField] private Transform m_DotContainer;
        [SerializeField] private Color m_DotActiveColor = new(1f, 0.82f, 0.2f, 1f);
        [SerializeField] private Color m_DotInactiveColor = new(0.16f, 0.42f, 0.7f, 1f);
        [SerializeField] private float m_DotActiveScale = 1.3f;

        [Header("Animation")]
        [SerializeField] private float m_PageSlideDistance = 90f;
        [SerializeField] private float m_PageSlideDuration = 0.22f;
        [SerializeField] private float m_SwipeThreshold = 80f;

        /// <summary>Fired with the absolute option index of the tapped card.</summary>
        public event Action<int> OnPicked;

        private readonly List<LoadoutCard> _cards = new();
        private readonly List<Image> _dots = new();
        private readonly List<int> _visible = new();   // absolute option index of each listed item
        private IReadOnlyList<LoadoutItemSO> _options;
        private CanvasGroup _pageGroup;
        private Image _dotTemplate;
        private Sequence _pageTween;
        private Vector2 _pageHome;
        private int _page;
        private int _selected = -1;
        private float _dragDelta;

        private int PageCount => Mathf.Max(1, Mathf.CeilToInt(_visible.Count / (float)m_PageSize));

        private bool _initialized;

        // Show() can run while the screen is still inactive (before Awake), so set up lazily.
        private void Awake() => EnsureInitialized();

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            _pageHome = m_Page.anchoredPosition;
            _pageGroup = m_Page.GetComponent<CanvasGroup>();
            if (_pageGroup == null) _pageGroup = m_Page.gameObject.AddComponent<CanvasGroup>();

            if (m_PrevButton != null) m_PrevButton.onClick.AddListener(() => GoToPage(_page - 1, -1));
            if (m_NextButton != null) m_NextButton.onClick.AddListener(() => GoToPage(_page + 1, 1));

            if (m_DotContainer != null && m_DotContainer.childCount > 0)
            {
                _dotTemplate = m_DotContainer.GetChild(0).GetComponent<Image>();
                if (_dotTemplate != null) _dotTemplate.gameObject.SetActive(false);
            }

            // Clear any designer-placed placeholder cards, then build the reusable page of cards.
            for (int i = m_Page.childCount - 1; i >= 0; i--)
                Destroy(m_Page.GetChild(i).gameObject);
            for (int i = 0; i < m_PageSize; i++)
            {
                LoadoutCard card = Instantiate(m_CardPrefab, m_Page);
                card.name = $"Card_{i}";
                card.Hide();
                _cards.Add(card);
            }
        }

        /// <summary>Lists the unlocked options and opens the page that holds the selected one.</summary>
        public void Show(IReadOnlyList<LoadoutItemSO> options, Func<int, bool> isUnlocked, int selectedIndex)
        {
            EnsureInitialized();
            _options = options ?? Array.Empty<LoadoutItemSO>();
            _visible.Clear();
            for (int i = 0; i < _options.Count; i++)
                if (isUnlocked == null || isUnlocked(i))
                    _visible.Add(i);

            _selected = selectedIndex;
            int position = Mathf.Max(0, _visible.IndexOf(selectedIndex));

            BuildDots();
            _pageTween?.Kill();
            m_Page.anchoredPosition = _pageHome;
            _pageGroup.alpha = 1f;
            SetPage(position / m_PageSize);
        }

        /// <summary>Moves the highlight to <paramref name="absoluteIndex"/> (pops the card if it's visible).</summary>
        public void SetSelected(int absoluteIndex, bool animate)
        {
            _selected = absoluteIndex;
            for (int slot = 0; slot < _cards.Count; slot++)
            {
                int pos = _page * m_PageSize + slot;
                if (pos < _visible.Count)
                    _cards[slot].SetSelected(_visible[pos] == _selected, animate);
            }
        }

        private void GoToPage(int page, int direction)
        {
            if (page < 0 || page >= PageCount || page == _page) return;

            _pageTween?.Kill();
            float d = m_PageSlideDistance * direction;
            float half = m_PageSlideDuration * 0.5f;

            _pageTween = DOTween.Sequence().SetUpdate(true);
            _pageTween.Append(m_Page.DOAnchorPosX(_pageHome.x - d, half).SetEase(Ease.InQuad));
            _pageTween.Join(_pageGroup.DOFade(0f, half));
            _pageTween.AppendCallback(() =>
            {
                SetPage(page);
                m_Page.anchoredPosition = new Vector2(_pageHome.x + d, _pageHome.y);
            });
            _pageTween.Append(m_Page.DOAnchorPosX(_pageHome.x, half).SetEase(Ease.OutQuad));
            _pageTween.Join(_pageGroup.DOFade(1f, half));
        }

        private void SetPage(int page)
        {
            _page = Mathf.Clamp(page, 0, PageCount - 1);

            for (int slot = 0; slot < _cards.Count; slot++)
            {
                int pos = _page * m_PageSize + slot;
                if (pos >= _visible.Count)
                {
                    _cards[slot].Hide();
                    continue;
                }

                int absolute = _visible[pos];
                _cards[slot].Set(_options[absolute].Icon, absolute == _selected, () => OnPicked?.Invoke(absolute));
            }

            bool paged = PageCount > 1;
            if (m_PrevButton != null)
            {
                m_PrevButton.gameObject.SetActive(paged);
                m_PrevButton.interactable = _page > 0;
            }
            if (m_NextButton != null)
            {
                m_NextButton.gameObject.SetActive(paged);
                m_NextButton.interactable = _page < PageCount - 1;
            }

            for (int i = 0; i < _dots.Count && i < PageCount; i++)
            {
                bool active = i == _page;
                _dots[i].color = active ? m_DotActiveColor : m_DotInactiveColor;
                _dots[i].transform.localScale = Vector3.one * (active ? m_DotActiveScale : 1f);
            }
        }

        private void BuildDots()
        {
            if (_dotTemplate == null) return;

            int count = PageCount > 1 ? PageCount : 0;   // no dots for a single page
            while (_dots.Count < count)
            {
                Image dot = Instantiate(_dotTemplate, m_DotContainer);
                dot.gameObject.SetActive(true);
                _dots.Add(dot);
            }
            // Extra dots from a longer list stay pooled, just hidden.
            for (int i = 0; i < _dots.Count; i++)
                _dots[i].gameObject.SetActive(i < count);
        }

#region Swipe

        public void OnBeginDrag(PointerEventData eventData) => _dragDelta = 0f;

        public void OnDrag(PointerEventData eventData) => _dragDelta += eventData.delta.x;

        public void OnEndDrag(PointerEventData eventData)
        {
            // Drag deltas are in screen pixels; compare in canvas units so the threshold holds on any screen.
            Canvas canvas = GetComponentInParent<Canvas>();
            float scale = canvas != null ? canvas.rootCanvas.scaleFactor : 1f;
            float delta = _dragDelta / Mathf.Max(0.01f, scale);

            if (delta <= -m_SwipeThreshold) GoToPage(_page + 1, 1);
            else if (delta >= m_SwipeThreshold) GoToPage(_page - 1, -1);
        }

#endregion

        private void OnDestroy() => _pageTween?.Kill();
    }
}
