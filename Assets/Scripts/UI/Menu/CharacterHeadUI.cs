using Loadout;
using Player.Head;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Menu
{
    /// <summary>
    /// UI version of the character head: head image plus an eyes image as its child, placed from the
    /// same <see cref="CharacterDefinitionSO"/> data as the in-game head, blinking while idle. The
    /// canvas is only touched on the frames where the eye sprite changes. Give it a source head and it
    /// mirrors that one live instead (the HUD avatar copying the player).
    /// </summary>
    public class CharacterHeadUI : MonoBehaviour
    {
        [SerializeField] private Image m_Head;
        [Tooltip("Child of the head image.")]
        [SerializeField] private Image m_Eyes;
        [SerializeField] private EyeSetSO m_DefaultEyes;
        [Tooltip("Canvas units per unit of the head sprite. One scale for all heads, so hats and buns " +
                 "stick out instead of shrinking the face.")]
        [SerializeField] private float m_UnitSize = 119f;

        [Header("Mirror (optional)")]
        [Tooltip("In-game head to copy: character, eyes and motion. Put this object on its own nested " +
                 "Canvas, since it then moves every frame.")]
        [SerializeField] private CharacterHead m_Source;
        [Tooltip("Exaggerates (or calms) the copied movement.")]
        [SerializeField] private float m_MotionScale = 1f;

        private readonly EyeAnimator _eyes = new();
        private CharacterDefinitionSO _character;
        private Vector2 _restPosition;

        private void Awake()
        {
            if (m_Head != null) _restPosition = m_Head.rectTransform.anchoredPosition;
        }

        private void Update()
        {
            if (m_Source != null) return;

            if (_character != null && _character.ShowEyes && _eyes.Tick(Time.unscaledDeltaTime))
                ShowEyes();
        }

        // After the source head has moved this frame.
        private void LateUpdate()
        {
            if (m_Source == null || m_Source.Character == null) return;

            if (m_Source.Character != _character) Show(m_Source.Character);
            if (_character.ShowEyes && m_Eyes.sprite != m_Source.EyeSprite)
                Fit(m_Eyes, m_Source.EyeSprite, _character.EyesScale);
            if (Time.deltaTime > 0f) Strike(m_Source.Pose);

            // The hit flash, but not the see-through immunity blink: the avatar stays solid.
            Color tint = m_Source.Tint;
            tint.a = 1f;
            m_Head.color = tint;
            m_Eyes.color = tint;
        }

        private void Strike(CharacterHead.HeadPose pose)
        {
            float move = m_UnitSize * m_MotionScale;
            float stretch = Mathf.Clamp(pose.Stretch * m_MotionScale, -0.4f, 0.4f);
            RectTransform head = m_Head.rectTransform;
            head.anchoredPosition = _restPosition + pose.Offset * move;
            head.localRotation = Quaternion.Euler(0f, 0f, pose.Tilt * m_MotionScale);
            head.localScale = new Vector3(1f - stretch, 1f + stretch, 1f);
            if (_character.ShowEyes)
                m_Eyes.rectTransform.localPosition = (_character.EyesOffset + pose.Look) * m_UnitSize;
        }

        public void Show(CharacterDefinitionSO character)
        {
            bool changed = character != _character;
            _character = character;

            bool visible = character != null && character.HeadSprite != null;
            if (m_Head != null) m_Head.enabled = visible;
            if (m_Eyes != null) m_Eyes.enabled = visible && character.ShowEyes;
            if (!visible || m_Head == null || m_Eyes == null) return;

            Fit(m_Head, character.HeadSprite, 1f);

            RectTransform eyes = m_Eyes.rectTransform;
            eyes.localRotation = Quaternion.Euler(0f, 0f, character.EyesTilt);
            EyeSetSO set = character.EyeSetOverride != null ? character.EyeSetOverride : m_DefaultEyes;
            if (set == null) Debug.LogError("[CharacterHeadUI] No eye set assigned.", this);
            _eyes.SetEyes(set);
            if (changed) _eyes.Blink();
            ShowEyes();
        }

        private void ShowEyes()
        {
            Fit(m_Eyes, _eyes.Current, _character.EyesScale);
            // Local position is measured from the head's pivot, like the in-game child transform.
            m_Eyes.rectTransform.localPosition = _character.EyesOffset * m_UnitSize;
        }

        /// <summary>Sizes and pivots the image like a SpriteRenderer would draw the sprite.</summary>
        private void Fit(Image image, Sprite sprite, float scale)
        {
            image.sprite = sprite;
            if (sprite == null)
            {
                image.enabled = false;    // an Image without a sprite draws a white box
                return;
            }

            Vector2 pixels = sprite.rect.size;
            RectTransform rect = image.rectTransform;
            rect.pivot = sprite.pivot / pixels;
            rect.sizeDelta = pixels / sprite.pixelsPerUnit * (m_UnitSize * scale);
        }
    }
}
