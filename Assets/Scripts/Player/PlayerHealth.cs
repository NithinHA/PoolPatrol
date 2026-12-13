using System;
using UnityEngine;

namespace Player
{
    public class PlayerHealth : MonoBehaviour
    {
        public int MaxHealth = 5;
        public int CurrentHealth = 5;
        public float DamageCooldown = 1f;

        public bool IsPlayerAlive => CurrentHealth > 0;

        /// <summary>
        /// Fired whenever health changes (damage or heal). Passes (newHealth, maxHealth).
        /// </summary>
        public event Action<int, int> OnHealthChanged;

        /// <summary>
        /// Fired the instant a hit actually lands (after the damage cooldown check, so it never
        /// fires for ignored hits). Used by <c>DamageRevenge</c> to push nearby enemies away.
        /// </summary>
        public event Action OnDamaged;

        /// <summary>
        /// Seconds of damage immunity remaining. Counts down on scaled time, so it does not drain
        /// while the game is paused.
        /// </summary>
        public float ImmunityRemaining { get; private set; }

        public bool IsInvulnerable => ImmunityRemaining > 0f;

        /// <summary>
        /// Length of the immunity window currently running (the value it was last granted with).
        /// With <see cref="ImmunityRemaining"/> it gives visuals a 0..1 progress.
        /// </summary>
        public float ImmunityDuration { get; private set; }

        /// <summary>
        /// World position of whatever dealt the latest hit, or null when the hit had no source
        /// (e.g. <see cref="SetHealth"/>). Valid inside <see cref="OnDamaged"/> listeners; used by
        /// <c>PlayerDamageFeedback</c> to aim the impact burst and knockback.
        /// </summary>
        public Vector2? LastHitSource { get; private set; }

        /// <summary>
        /// Lives never drop below this. Guided Training drills set it to 1 so a beginner can't fail
        /// while learning; 0 (the default) means normal, losable play. Hits still land (shake,
        /// <see cref="OnDamaged"/>, immunity), they just stop costing lives at the floor.
        /// </summary>
        public int HealthFloor { get; set; }

        /// <summary>Debug god mode: every hit is ignored outright (no life lost, no feedback).</summary>
        public bool GodMode { get; set; }

        private void Awake()
        {
            CurrentHealth = MaxHealth;
        }

        private void Update()
        {
            if (ImmunityRemaining > 0f)
                ImmunityRemaining = Mathf.Max(0f, ImmunityRemaining - Time.deltaTime);
        }

        /// <summary>
        /// Makes the player immune to damage for <paramref name="seconds"/>. Used as the
        /// re-entry grace period after the Goddess shop closes, so the player is not immediately
        /// punished by whatever moved in while the game was frozen. Never shortens an immunity
        /// that is already longer than the requested one.
        /// </summary>
        public void GrantDamageImmunity(float seconds)
        {
            if (seconds > ImmunityRemaining)
            {
                ImmunityRemaining = seconds;
                ImmunityDuration = seconds;
            }
        }

        public void TakeDamage() => TakeDamage(null);

        /// <summary>
        /// Lands a hit unless the player is immune. <paramref name="source"/> is the world position
        /// of what hit the player (the contact point, ideally) and only steers the feedback.
        /// </summary>
        public void TakeDamage(Vector2? source)
        {
            if (IsInvulnerable || GodMode)
                return;

            LastHitSource = source;

            if (CurrentHealth > Mathf.Max(0, HealthFloor))
                CurrentHealth--;

            OnHealthChanged?.Invoke(CurrentHealth, MaxHealth);
            OnDamaged?.Invoke();

            if (!IsPlayerAlive)
                KillPlayer();
            else
                GrantDamageImmunity(DamageCooldown);
        }

        /// <summary>
        /// Sets lives directly (clamped to 1..MaxHealth) and plays the hurt feedback when it drops.
        /// Used by the Training Ground to stage "you're hurt, grab a heart".
        /// </summary>
        public void SetHealth(int value)
        {
            int newHealth = Mathf.Clamp(value, 1, MaxHealth);
            if (newHealth == CurrentHealth)
                return;

            bool hurt = newHealth < CurrentHealth;
            CurrentHealth = newHealth;
            OnHealthChanged?.Invoke(CurrentHealth, MaxHealth);
            if (hurt)
            {
                LastHitSource = null;
                OnDamaged?.Invoke();
            }
        }

        /// <summary>
        /// Restores one point of health, up to MaxHealth. Suitable for heart-drop pickups.
        /// </summary>
        public void Heal(int amount = 1)
        {
            CurrentHealth = Mathf.Min(CurrentHealth + amount, MaxHealth);
            OnHealthChanged?.Invoke(CurrentHealth, MaxHealth);
        }

        /// <summary>
        /// Raises or lowers the maximum health (e.g. the "+1 Max Life" ability) and notifies
        /// listeners so the HUD can add/remove icons. An increase grants the new capacity as
        /// current health immediately too — the whole point of "+1 Max Life" is an extra life
        /// right now, not an empty slot the player has to go fill some other way. A decrease only
        /// clamps current health down; nothing in the game lowers max health today, but this keeps
        /// the method correct if something does.
        /// </summary>
        public void SetMaxHealth(int newMax)
        {
            newMax = Mathf.Max(1, newMax);
            if (newMax == MaxHealth)
                return;

            int delta = newMax - MaxHealth;
            MaxHealth = newMax;
            CurrentHealth = delta > 0
                ? Mathf.Min(CurrentHealth + delta, MaxHealth)
                : Mathf.Min(CurrentHealth, MaxHealth);

            OnHealthChanged?.Invoke(CurrentHealth, MaxHealth);
        }

        private void KillPlayer()
        {
            ImmunityRemaining = 0f;
            ImmunityDuration = 0f;
            Debug.Log("=> Player dieded!");
        }
    }
}