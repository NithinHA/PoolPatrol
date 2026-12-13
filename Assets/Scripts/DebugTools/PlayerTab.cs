#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Abilities;
using Player;
using PTL.Framework;
using PTL.Framework.Services;
using UnityEngine;
using Weapon;

namespace DebugTools
{
    /// <summary>Local player: weapon and ammo, combo level and in-run Goddess abilities.</summary>
    public class PlayerTab : DebugTab
    {
        public override string Title => "Player";

        public override void Draw(DebugPanel ui)
        {
            ui.Header("Cheats");
            bool infinite = ui.Toggle(WeaponMagazine.DebugInfiniteAmmo, "Infinite ammo");
            if (infinite != WeaponMagazine.DebugInfiniteAmmo)
                WeaponMagazine.DebugInfiniteAmmo = infinite;

            PlayerController player = DebugContext.Player;
            if (player == null)
            {
                ui.Label("No local player in this scene.");
                return;
            }

            if (player.PlayerHealth != null)
            {
                bool god = ui.Toggle(player.PlayerHealth.GodMode, "God mode (ignore all hits)");
                if (god != player.PlayerHealth.GodMode)
                    player.PlayerHealth.GodMode = god;
            }

            DrawWeapon(ui, player);
            DrawCombo(ui, player);
            DrawAbilities(ui);
        }

        private static void DrawWeapon(DebugPanel ui, PlayerController player)
        {
            PlayerWeaponController weapons = player.PlayerWeaponController;
            if (weapons == null)
                return;

            ui.Header("Weapon");
            WeaponBase weapon = weapons.ActiveWeapon;
            WeaponMagazine magazine = weapon != null ? weapon.Magazine : null;
            ui.KeyValue("Active", weapon != null ? $"{weapon.name}  ({weapon.Kind})" : "-");
            if (magazine != null)
                ui.KeyValue("Ammo", $"{magazine.CurrentAmmo} / {magazine.MagazineSize}" + (magazine.IsReloading ? "  reloading" : ""));

            ui.BeginRow();
            if (ui.Button("Refill magazine", magazine != null))
                magazine.Refill();
            if (ui.Button("Next weapon"))
                weapons.SwitchWeapon();
            ui.EndRow();
        }

        private static void DrawCombo(DebugPanel ui, PlayerController player)
        {
            PlayerCombo combo = player.PlayerCombo;
            if (combo == null)
                return;

            ui.Header("Combo");
            ui.KeyValue("Streak", $"{combo.CurrentCombo}  ({combo.CurrentComboLevel}, {combo.LevelProgress01 * 100f:0}%)");
            ui.KeyValue("Faster Combo", combo.FasterComboLevel.ToString());

            ui.BeginRow();
            foreach (PlayerCombo.ComboLevel level in System.Enum.GetValues(typeof(PlayerCombo.ComboLevel)))
            {
                if (ui.Button(level.ToString()))
                    SetComboLevel(combo, level, player.transform.position);
            }
            ui.EndRow();

            ui.BeginRow();
            if (ui.Button("+1 hit"))
                combo.AddCombo(player.transform.position);
            if (ui.Button("Break"))
                combo.BreakCombo();
            if (ui.Button("Faster -", combo.FasterComboLevel > 0))
                combo.SetFasterComboLevel(combo.FasterComboLevel - 1);
            if (ui.Button("Faster +"))
                combo.SetFasterComboLevel(combo.FasterComboLevel + 1);
            ui.EndRow();
        }

        /// <summary>Breaks the streak if needed, then adds hits until it reaches <paramref name="target"/>.</summary>
        private static void SetComboLevel(PlayerCombo combo, PlayerCombo.ComboLevel target, Vector2 hitPosition)
        {
            if (combo.CurrentComboLevel > target || target == PlayerCombo.ComboLevel.Low)
                combo.BreakCombo();

            for (int guard = 0; guard < 200 && combo.CurrentComboLevel < target; guard++)
                combo.AddCombo(hitPosition);
        }

        private static void DrawAbilities(DebugPanel ui)
        {
            IAbilityService abilities = ServiceLocator.GetAbilityService();
            if (abilities == null || abilities.Database == null)
                return;

            ui.Header("Goddess abilities");
            ui.Hint("Grant = buy the next level for free (gems are added, then spent).");

            foreach (AbilityDefinition ability in abilities.Database.Abilities)
            {
                if (ability == null)
                    continue;

                int level = abilities.GetLevel(ability);
                bool maxed = abilities.IsMaxed(ability);
                bool eligible = abilities.IsEligible(ability);
                string state = maxed ? "max" : eligible ? $"lv {level}" : $"lv {level} · n/a";

                ui.BeginRow();
                ui.Label($"{ability.DisplayName}  <i>{state}</i>");
                if (ui.Button("Grant", !maxed, 80f))
                    Grant(ui, abilities, ability);
                ui.EndRow();
            }
        }

        private static void Grant(DebugPanel ui, IAbilityService abilities, AbilityDefinition ability)
        {
            if (!abilities.TryBuildOffer(ability, out AbilityOffer offer))
            {
                ui.Notify($"{ability.DisplayName}: no offer available (maxed or not eligible).");
                return;
            }

            IEconomyService economy = ServiceLocator.GetEconomyService();
            economy?.Grant(CurrencyType.Gems, offer.Cost);
            if (abilities.TryPurchase(offer))
            {
                ui.Notify($"Granted {ability.DisplayName} lv {offer.Level}.");
            }
            else
            {
                economy?.TrySpend(CurrencyType.Gems, offer.Cost);
                ui.Notify($"{ability.DisplayName}: purchase refused.");
            }
        }
    }
}
#endif
