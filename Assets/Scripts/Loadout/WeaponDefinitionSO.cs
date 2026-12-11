using Abilities;
using UnityEngine;
using Weapon;

namespace Loadout
{
    /// <summary>
    /// One selectable weapon in the loadout. Maps to an in-game <c>WeaponBase</c> by <see cref="Kind"/>
    /// (no prefab reference, so the loadout stays decoupled from the player prefab). The info fields
    /// below feed the loadout screen's weapon panel when this weapon is selected.
    /// </summary>
    [CreateAssetMenu(menuName = "PoolPatrol/Loadout/Weapon", fileName = "Weapon")]
    public class WeaponDefinitionSO : LoadoutItemSO
    {
        [Tooltip("Which in-game weapon this selects. Matched against WeaponBase.Kind at game start.")]
        public WeaponKind Kind = WeaponKind.Handgun;

        [Header("Loadout info (display only)")]
        [Tooltip("How the magazine refills. Keep in sync with the weapon prefab's WeaponAmmoSettings.")]
        public ReloadStyle ReloadStyle = ReloadStyle.MagazineAtOnce;

        [Tooltip("Rounds in the magazine at the start of a run (abilities can raise it later). " +
                 "Keep in sync with the weapon prefab's WeaponAmmoSettings.")]
        [Min(1)] public int StartingMagazineSize = 6;

        [Tooltip("How the weapon fires on a simple tap, with no streak. One or two short sentences.")]
        [TextArea] public string Description;

        [Tooltip("Streak special: how firing changes as the streak climbs. One or two short sentences.")]
        [TextArea] public string ComboBonusDescription;
    }
}
