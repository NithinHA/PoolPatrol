using Player;
using UnityEngine;

namespace UI.HUD
{
    /// <summary>
    /// Feeds the local player's lives to the lane rope HUD.
    /// Subscribes to PlayerHealth.OnHealthChanged; <see cref="LaneRopeGraphic"/> does the drawing.
    /// </summary>
    public class LivesPanel : MonoBehaviour
    {
        [SerializeField] private LaneRopeGraphic m_Rope;

        private PlayerHealth _health;

        private void Start()
        {
            PlayerController localPlayer = PlayerController.Local;
            if (localPlayer == null)
            {
                Debug.LogWarning("[LivesPanel] PlayerController.Local is null. " +
                                 "Ensure PlayerController.Local is set before this Start().");
                return;
            }

            _health = localPlayer.PlayerHealth;
            _health.OnHealthChanged += OnHealthChanged;

            m_Rope.SetLives(_health.CurrentHealth, _health.MaxHealth, animate: false);
        }

        private void OnDestroy()
        {
            if (_health != null)
                _health.OnHealthChanged -= OnHealthChanged;
        }

        private void OnHealthChanged(int newHealth, int maxHealth) =>
            m_Rope.SetLives(newHealth, maxHealth, animate: true);
    }
}
