using UnityEngine;

namespace Loadout
{
    /// <summary>
    /// One selectable character. The head art has no eyes; they are a separate animated sprite placed
    /// by the values here, so a new character is just a new asset (no prefab). The inspector shows a
    /// live preview where the eyes can be dragged into place, and bakes the <see cref="LoadoutItemSO.Icon"/>
    /// portrait (head + eyes) used by cards, the shop and the HUD.
    /// </summary>
    [CreateAssetMenu(menuName = "PoolPatrol/Loadout/Character", fileName = "Character")]
    public class CharacterDefinitionSO : LoadoutItemSO
    {
        [Header("Head")]
        [Tooltip("Head without eyes. Its pivot should be the middle of the skull (not of the hat or hair), " +
                 "so every head sits and wobbles the same way.")]
        public Sprite HeadSprite;

        [Header("Eyes")]
        [Tooltip("Off for heads whose eyes are covered (e.g. sunglasses).")]
        public bool ShowEyes = true;
        [Tooltip("Midpoint between the eyes, in the head sprite's units from its pivot.")]
        public Vector2 EyesOffset = new(0.1f, -0.45f);
        [Tooltip("Degrees, counter-clockwise.")]
        [Range(-45f, 45f)] public float EyesTilt = 8f;
        [Min(0.01f)] public float EyesScale = 1f;
        [Tooltip("Optional: a different eye style for this character. Empty = the shared default.")]
        public EyeSetSO EyeSetOverride;
    }
}
