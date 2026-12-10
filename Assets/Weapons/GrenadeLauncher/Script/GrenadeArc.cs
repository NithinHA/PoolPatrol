using System;
using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// How a lobbed grenade fakes height in a top-down view. Grenades and the aim preview share
    /// these numbers, so the preview traces exactly the path the grenade will fly.
    ///
    /// The grenade moves along the ground in a straight line at constant speed. A parabolic
    /// height <c>h(t) = 4·apex·t·(1−t)</c> rides on top of that, and three cues sell it in
    /// every direction:
    /// <list type="bullet">
    /// <item><b>Shadow</b> stays on the ground path, and shrinks and fades as the grenade climbs.
    ///   This is the strongest cue, and it works the same whichever way the grenade flies.</item>
    /// <item><b>Scale</b>: the body grows with height, as if it came closer to the camera.
    ///   This doesn't depend on direction either.</item>
    /// <item><b>Screen lift</b>: the body is drawn <c>h·ScreenLift</c> up the screen, as in a
    ///   slightly tilted camera. East/west shots get a clear parabola. North/south shots only
    ///   speed up or slow down along the same line, which is why scale and shadow carry those.</item>
    /// </list>
    /// </summary>
    [Serializable]
    public class GrenadeArc
    {
        [Tooltip("Peak height (world units) per unit of ground distance. Longer lobs arc higher.")]
        [Min(0f)] public float ApexHeightPerUnit = 0.3f;

        [Tooltip("Min / max peak height, so point-blank lobs still arc and long ones don't fly off-screen.")]
        public Vector2 ApexHeightClamp = new(0.8f, 3f);

        [Tooltip("Shortest airtime in seconds, so very short lobs still read as a throw.")]
        [Min(0.05f)] public float MinFlightTime = 0.3f;

        [Tooltip("How far up the screen the body is drawn per unit of height.\n" +
                 "0 = camera straight overhead (only scale and shadow show height).\n" +
                 "~0.5 = slight tilt (east/west shots get a clear parabola).")]
        [Range(0f, 1f)] public float ScreenLift = 0.5f;

        [Tooltip("Extra body scale per unit of height. Higher reads as closer to the camera.")]
        [Min(0f)] public float ScalePerHeight = 0.3f;

        public float ApexFor(float groundDistance)
        {
            float lo = Mathf.Min(ApexHeightClamp.x, ApexHeightClamp.y);
            float hi = Mathf.Max(ApexHeightClamp.x, ApexHeightClamp.y);
            return Mathf.Clamp(groundDistance * ApexHeightPerUnit, lo, hi);
        }

        public float FlightTimeFor(float groundDistance, float groundSpeed)
        {
            return Mathf.Max(MinFlightTime, groundDistance / Mathf.Max(0.01f, groundSpeed));
        }

        /// <summary>Height at normalised flight time <paramref name="t"/> (0 = launch, 1 = landing).</summary>
        public static float HeightAt(float t, float apex) => 4f * apex * t * (1f - t);

        /// <summary>Where a point at <paramref name="height"/> above <paramref name="ground"/> is drawn.</summary>
        public Vector2 Project(Vector2 ground, float height) => ground + Vector2.up * (height * ScreenLift);

        /// <summary>Visual scale factor at <paramref name="height"/>.</summary>
        public float ScaleAt(float height) => 1f + height * ScalePerHeight;
    }
}
