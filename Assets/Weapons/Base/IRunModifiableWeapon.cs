using PTL.Framework.Services;

namespace Weapon
{
    /// <summary>
    /// Optional hook for weapon-specific run upgrades that <see cref="WeaponBase"/> doesn't know about
    /// (e.g. the grenade launcher's explosion radius). <see cref="WeaponStatBinder"/> calls it after
    /// applying the shared stats, and again whenever the run modifiers change.
    ///
    /// Implementations must derive every upgraded value from their own inspector baseline, never
    /// from the previously upgraded value, so reapplying never compounds.
    /// </summary>
    public interface IRunModifiableWeapon
    {
        void ApplyRunModifiers(IRunModifierService modifiers);
    }
}
