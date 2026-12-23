using PTL.Framework;
using TMPro;
using UnityEngine;

namespace UI.HUD
{
    /// <summary>
    /// Static bits of the HUD that come from the menu selection: the "LV n" tab above the
    /// progress bar. Set once at Start; it doesn't change during a run. (The avatar bubble is a
    /// CharacterHeadUI mirroring the player's head.)
    /// </summary>
    public class HudPlayerBadge : MonoBehaviour
    {
        [SerializeField] private TMP_Text m_LevelText;
        [SerializeField] private string m_LevelFormat = "LV {0}";

        private void Start()
        {
            if (m_LevelText != null)
                m_LevelText.text = string.Format(m_LevelFormat, GameSession.SelectedLevelIndex + 1);
        }
    }
}
