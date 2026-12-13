using System;
using Player;
using UnityEngine;

namespace Economy
{
    /// <summary>
    /// How each combo level looks: its name, colour and the capsule sprite that fills the HUD
    /// combo meter. Shared by <see cref="UI.HUD.ComboMeterUI"/>, <see cref="ComboLevelUpPopup"/>
    /// and the score bubble tint, so one asset re-skins every combo cue.
    /// </summary>
    [CreateAssetMenu(fileName = "ComboStyle", menuName = "PoolPatrol/Economy/Combo Style")]
    public class ComboStyleSO : ScriptableObject
    {
        [Serializable]
        public struct LevelStyle
        {
            [Tooltip("Shown on the HUD meter, e.g. \"HIGH\".")]
            public string Label;
            [Tooltip("Shown at the hit point when this level is reached, e.g. \"HIGH!\".")]
            public string LevelUpText;
            public Color Color;
            [Tooltip("Optional sliced capsule for the meter fill at this level. Empty keeps the meter's " +
                     "own (grayscale) fill sprite. The fill is always tinted with Color.")]
            public Sprite FillSprite;
        }

        [Tooltip("Indexed by PlayerCombo.ComboLevel: Low, Mid, High, Max.")]
        [SerializeField] private LevelStyle[] m_Levels =
        {
            new() { Label = "LOW",  LevelUpText = "LOW",   Color = new Color(0.35f, 0.85f, 1f)   },
            new() { Label = "MID",  LevelUpText = "MID!",  Color = new Color(1f, 0.824f, 0.247f) },   // #FFD23F gold
            new() { Label = "HIGH", LevelUpText = "HIGH!", Color = new Color(1f, 0.416f, 0.169f) },   // #FF6A2B orange-red
            new() { Label = "MAX",  LevelUpText = "MAX!",  Color = new Color(1f, 0.18f, 0.494f)  },   // #FF2E7E crimson-magenta
        };

        [Tooltip("Colour of the HUD meter's \"broken streak\" flash.")]
        [SerializeField] private Color m_BrokenColor = new(1f, 0.25f, 0.25f);
        [Tooltip("Text the meter shows when a High or Max streak breaks.")]
        [SerializeField] private string m_BrokenText = "BROKEN!";

        [Tooltip("Floating badge that replaces the meter at Max. Rich text is allowed.")]
        [SerializeField] private string m_MaxBadgeText = "<size=62%>COMBO</size> MAX!";

        public Color BrokenColor => m_BrokenColor;
        public string MaxBadgeText => m_MaxBadgeText;
        public string BrokenText => m_BrokenText;

        public LevelStyle Get(PlayerCombo.ComboLevel level)
        {
            if (m_Levels == null || m_Levels.Length == 0)
                return new LevelStyle { Label = level.ToString(), LevelUpText = level.ToString(), Color = Color.white };
            return m_Levels[Mathf.Clamp((int)level, 0, m_Levels.Length - 1)];
        }
    }
}
