using UnityEngine;
using Weapon;

namespace Player.Head
{
    /// <summary>
    /// Turns what happens to the player into <see cref="CharacterHead"/> reactions: aiming narrows the
    /// eyes, a shot kicks the head and blinks, a hit shakes it with eyes screwed shut, max streak keeps
    /// the focused look, and pool-edge bounces jolt it. Event-driven; has no Update.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerHeadReactions : MonoBehaviour
    {
        [SerializeField] private CharacterHead m_Head;

        private PlayerController _player;

#region Unity callbacks

        private void Start()
        {
            _player = GetComponent<PlayerController>();
            if (m_Head == null)
            {
                Debug.LogError("[PlayerHeadReactions] No CharacterHead assigned.", this);
                enabled = false;
                return;
            }

            _player.OnHoldStartEvent += OnAim;
            _player.OnHoldUpdateEvent += OnAim;
            _player.OnFireReleaseEvent += OnRelease;
            _player.OnPointerCancelEvent += m_Head.StopAim;
            _player.PlayerWeaponController.OnShotFired += OnShotFired;
            _player.PlayerCombo.OnComboLevelChanged += OnComboLevelChanged;
            _player.PlayerHealth.OnDamaged += OnDamaged;
            _player.PlayerHealth.OnHealthChanged += OnHealthChanged;
            _player.ImpulseMover.OnBounce += OnBounce;
        }

        private void OnDestroy()
        {
            if (_player == null || m_Head == null) return;

            _player.OnHoldStartEvent -= OnAim;
            _player.OnHoldUpdateEvent -= OnAim;
            _player.OnFireReleaseEvent -= OnRelease;
            _player.OnPointerCancelEvent -= m_Head.StopAim;
            if (_player.PlayerWeaponController != null) _player.PlayerWeaponController.OnShotFired -= OnShotFired;
            if (_player.PlayerCombo != null) _player.PlayerCombo.OnComboLevelChanged -= OnComboLevelChanged;
            if (_player.PlayerHealth != null)
            {
                _player.PlayerHealth.OnDamaged -= OnDamaged;
                _player.PlayerHealth.OnHealthChanged -= OnHealthChanged;
            }
            if (_player.ImpulseMover != null) _player.ImpulseMover.OnBounce -= OnBounce;
        }

#endregion

        private void OnAim(Vector2 direction, Vector2 pointer) => m_Head.Aim(direction);

        private void OnRelease(Vector2 direction, Vector2 pointer) => m_Head.StopAim();

        // Only shots that really left the weapon. The holder's local -X is the way the gun points.
        private void OnShotFired(WeaponAttack attack, int streak)
            => m_Head.Shoot(-_player.PlayerWeaponController.transform.right);

        private void OnComboLevelChanged(PlayerCombo.ComboLevel level)
            => m_Head.SetLockedIn(level == PlayerCombo.ComboLevel.Max);

        private void OnDamaged()
        {
            Vector2? source = _player.PlayerHealth.LastHitSource;
            Vector2 away = source.HasValue ? (Vector2)transform.position - source.Value : Vector2.up;
            m_Head.Hurt(away.normalized, !_player.PlayerHealth.IsPlayerAlive);
        }

        private void OnHealthChanged(int health, int max)
        {
            if (health > 0) m_Head.Recover();
        }

        // The body has just been turned around; the head carries on for a moment.
        private void OnBounce(Vector2 newDirection) => m_Head.Bump(-newDirection.normalized);
    }
}
