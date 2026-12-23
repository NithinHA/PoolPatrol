using System;
using UnityEngine;

namespace Loadout
{
    /// <summary>A short run of eye sprites, optionally holding on one of its frames.</summary>
    [Serializable]
    public class EyeClip
    {
        public Sprite[] Frames = Array.Empty<Sprite>();
        [Tooltip("Seconds each frame shows.")]
        [Min(0.01f)] public float FrameTime = 0.04f;
        [Tooltip("Frame that stays up longer (e.g. the fully closed one).")]
        [Min(0)] public int HoldFrame;
        [Tooltip("Extra seconds on the hold frame.")]
        [Min(0f)] public float HoldTime;

        public bool IsValid => Frames is { Length: > 0 };
        public float DurationOf(int frame) => FrameTime + (frame == HoldFrame ? HoldTime : 0f);
    }

    /// <summary>
    /// One style of eyes: the sprites and timing for every expression. All characters share the
    /// default set; a character can point at its own (<see cref="CharacterDefinitionSO.EyeSetOverride"/>).
    /// Every sprite's pivot must be the midpoint between the two open eyes, so frames line up.
    /// </summary>
    [CreateAssetMenu(menuName = "PoolPatrol/Loadout/Eye Set", fileName = "EyeSet")]
    public class EyeSetSO : ScriptableObject
    {
        [Tooltip("Relaxed, open eyes.")]
        public Sprite Idle;
        [Tooltip("Soft blink: closing, closed, opening. Used for idle blinks.")]
        public EyeClip Blink = new();
        [Tooltip("Quick hard blink on a shot. Starts shut so it lands with the shot; Hold Time sets how " +
                 "long it stays shut. Keep it shorter than Hurt.")]
        public EyeClip Shoot = new();
        [Tooltip("Hard close when hurt. The first frame shows during the hit-stop, so it should already be shut.")]
        public EyeClip Hurt = new();
        [Tooltip("Narrowing to a focused look. The last frame is held while aiming or at max streak; " +
                 "played backwards to relax.")]
        public EyeClip Focus = new();

        [Header("Idle blinking")]
        [Tooltip("Random seconds between idle blinks (min, max).")]
        public Vector2 BlinkInterval = new(2.2f, 5.5f);
        [Tooltip("Chance that an idle blink is a quick double blink.")]
        [Range(0f, 1f)] public float DoubleBlinkChance = 0.18f;
    }
}
