using System;
using Player;
using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// Everything one trigger pull sets off: the launched grenade plus every bomblet its chain
    /// reaction pops. Owns the shot's <see cref="WeaponAttack"/> and settles it only when the last
    /// grenade has exploded:
    /// <list type="bullet">
    /// <item>Combo/streak: one <c>OnHitSuccess</c> if anything in the chain killed (or one per kill,
    ///   if the launcher is set to credit per kill), otherwise <c>OnHitFail</c>. Several volleys
    ///   can be in the air at once, and each settles on its own when it finishes. A grenade fired
    ///   while another is still going doesn't affect it.</item>
    /// <item>Score: every explosion ends a kill batch (<see cref="WeaponAttack.EndKillBatch"/>), so
    ///   each explosion shows its own score bubble at the moment it goes off.</item>
    /// </list>
    /// Plain C#: grenades drive their own timing, so the volley keeps working if the launcher
    /// is switched away mid-chain.
    /// </summary>
    public sealed class GrenadeVolley
    {
        private readonly WeaponGrenadeLauncher _launcher;
        private readonly WeaponAttack _attack;

        private int _pending;
        private int _kills;
        private bool _resolved;
        private bool _hasImpactPoint;
        private Vector2 _impactPoint;

        /// <summary>Who fired. Only the player's kills are scored.</summary>
        public BulletSource Source { get; }

        /// <summary>Combo level when the trigger was pulled. Sets the size of the chain reaction.</summary>
        public PlayerCombo.ComboLevel ComboLevel { get; }

        /// <summary>Cached <see cref="OnGrenadeDetonated"/> delegate, shared by every grenade in the volley.</summary>
        public Action<Grenade> DetonateHandler { get; }

        public GrenadeVolley(WeaponGrenadeLauncher launcher, WeaponAttack attack, BulletSource source,
                             PlayerCombo.ComboLevel comboLevel)
        {
            _launcher = launcher;
            _attack = attack;
            Source = source;
            ComboLevel = comboLevel;
            DetonateHandler = OnGrenadeDetonated;
        }

        /// <summary>Registers a grenade that belongs to this volley. Call before it can detonate.</summary>
        public void Track(Grenade grenade)
        {
            _pending++;
        }

        /// <summary>Detonation callback handed to every grenade in the volley.</summary>
        public void OnGrenadeDetonated(Grenade grenade)
        {
            if (!_hasImpactPoint)
            {
                _impactPoint = grenade.Position;
                _hasImpactPoint = true;
            }

            if (_launcher != null)
            {
                _kills += _launcher.ResolveLanding(this, grenade, _attack);
                // Bomblets are tracked inside SpawnChain, before this grenade is untracked below, so
                // the volley can't resolve between a parent's blast and its bomblets landing.
                _launcher.SpawnChain(this, grenade);
            }

            // Each landing (explosion or cannonball hit) is its own score event.
            _attack?.EndKillBatch();

            _pending--;
            if (_pending <= 0)
                Resolve();
        }

        private void Resolve()
        {
            if (_resolved)
                return;
            _resolved = true;

            if (_attack == null)
                return;

            if (_kills > 0)
            {
                int credits = _launcher != null && _launcher.ComboCreditPerKill ? _kills : 1;
                for (int i = 0; i < credits; i++)
                    _attack.OnHitSuccess?.Invoke(_impactPoint);
            }
            else
            {
                _attack.OnHitFail?.Invoke();
            }

            _attack.OnAttackComplete?.Invoke();
            _attack.Clear();
        }
    }
}
