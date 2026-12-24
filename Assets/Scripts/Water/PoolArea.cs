using UnityEngine;

/// <summary>
/// The active pool's outline, and the only place gameplay asks where the pool is. Movement, spawning and
/// the walls all go through here, so an arena can change its pool without touching them.
/// Set by <see cref="ArenaEnvironmentLoader"/> before anything else wakes up. The pool is a rounded
/// rectangle centred on the world origin; a new kind of outline would change the methods below.
/// </summary>
public static class PoolArea
{
    /// <summary>The Game scene's own pool, used by every arena that doesn't set a size.</summary>
    public static readonly Vector2 DefaultSize = new Vector2(26.86f, 16.92f);

    // How far inside the water's edge a swimmer's centre stops, and new arrivals appear.
    private static readonly Vector2 MovementInset = new Vector2(0.43f, 0.46f);
    private static readonly Vector2 SpawnInset = new Vector2(3.93f, 2.96f);

    private const int MaxBounces = 64; // skimming along a curve takes many small ones

    /// <summary>Full width and height of the water.</summary>
    public static Vector2 Size { get; private set; } = DefaultSize;

    /// <summary>Rounding of the water's corners. Zero is square.</summary>
    public static float CornerRadius { get; private set; }

    /// <summary>Half the width and height swimmers can reach.</summary>
    public static Vector2 MovementExtents => Movement.Extents;

    /// <summary>Half the width and height enemies and the goddess appear in.</summary>
    public static Vector2 SpawnExtents => Spawn.Extents;

    /// <summary>Corner rounding of the area swimmers can reach.</summary>
    public static float MovementCornerRadius => Movement.Radius;

    /// <summary>Corner rounding of the area things appear in.</summary>
    public static float SpawnCornerRadius => Spawn.Radius;

    private static RoundedBox Water => new RoundedBox(Size * 0.5f, CornerRadius);
    private static RoundedBox Movement => Water.Shrink(MovementInset);
    private static RoundedBox Spawn => Water.Shrink(SpawnInset);

    // Statics survive between plays when domain reload is off.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetToDefault() => SetShape(DefaultSize, 0f);

    /// <summary>Sets the pool's size and corner rounding. A side of zero or less means the default pool's.</summary>
    public static void SetShape(Vector2 size, float cornerRadius)
    {
        Size = Resolve(size);
        CornerRadius = Mathf.Clamp(cornerRadius, 0f, Mathf.Min(Size.x, Size.y) * 0.5f);
    }

    /// <summary>The size an arena really gets: its own, or the default for a side it leaves at zero.</summary>
    public static Vector2 Resolve(Vector2 size) =>
        new Vector2(size.x > 0f ? size.x : DefaultSize.x, size.y > 0f ? size.y : DefaultSize.y);

    /// <summary>True if a swimmer could be here, staying at least <paramref name="margin"/> from the limit.</summary>
    public static bool Contains(Vector2 point, float margin = 0f) => ClampInside(point, margin) == point;

    /// <summary>The nearest spot a swimmer can be in.</summary>
    public static Vector2 ClampInside(Vector2 point, float margin = 0f) =>
        Movement.Shrink(Vector2.one * margin).Clamp(point);

    /// <summary>The nearest spot things may appear in.</summary>
    public static Vector2 ClampToSpawn(Vector2 point, float margin = 0f) =>
        Spawn.Shrink(Vector2.one * margin).Clamp(point);

    /// <summary>A random spot things may appear in. Lower fractions keep it closer to the middle.</summary>
    public static Vector2 RandomSpawnPoint(float fraction = 1f)
    {
        Vector2 e = SpawnExtents;
        return ClampToSpawn(new Vector2(Random.Range(-e.x, e.x), Random.Range(-e.y, e.y))) * fraction;
    }

    /// <summary>
    /// Bounces a swimmer off the pool's edge: puts it back inside and turns its velocity around.
    /// False if it was inside already.
    /// </summary>
    public static bool Bounce(ref Vector2 position, ref Vector2 velocity)
    {
        RoundedBox area = Movement;
        Vector2 inside = area.Clamp(position);
        if (inside == position) return false;
        if (area.InCorner(position))
        {
            Vector2 outward = (position - inside).normalized;
            if (Vector2.Dot(velocity, outward) > 0f) velocity = Vector2.Reflect(velocity, outward);
        }
        else
        {
            if (inside.x != position.x) velocity.x *= -1f;
            if (inside.y != position.y) velocity.y *= -1f;
        }
        position = inside;
        return true;
    }

    /// <summary>Where a swimmer ends up after moving this far in a straight line, bouncing off the edges.</summary>
    public static Vector2 Travel(Vector2 from, Vector2 displacement)
    {
        RoundedBox area = Movement;
        Vector2 position = area.Clamp(from);
        float left = displacement.magnitude;
        if (left < 1e-5f) return position;

        Vector2 direction = displacement / left;
        for (int i = 0; i < MaxBounces; i++)
        {
            float distance = area.DistanceToEdge(position, direction, out Vector2 outward);
            if (distance >= left) return position + direction * left;
            position += direction * distance;
            left -= distance;
            direction = Vector2.Reflect(direction, outward);
        }
        return position;
    }

    /// <summary>
    /// Turns a heading so it runs along the edge instead of into it, for a swimmer that has come within
    /// <paramref name="margin"/> of the limit. Near zero when it was heading straight at the edge.
    /// </summary>
    public static Vector2 SlideAlongEdge(Vector2 position, Vector2 direction, float margin)
    {
        RoundedBox area = Movement.Shrink(Vector2.one * margin);
        if (area.InCorner(position))
        {
            Vector2 fromCentre = area.FromCornerCentre(position);
            if (fromCentre.sqrMagnitude < area.Radius * area.Radius) return direction;
            Vector2 outward = fromCentre.normalized;
            return direction - outward * Mathf.Max(0f, Vector2.Dot(direction, outward));
        }

        Vector2 e = area.Extents;
        if (Mathf.Abs(position.x) >= e.x && position.x * direction.x > 0f) direction.x = 0f;
        if (Mathf.Abs(position.y) >= e.y && position.y * direction.y > 0f) direction.y = 0f;
        return direction;
    }

    /// <summary>Direction out of the water at a rounded corner. The point must be near that corner.</summary>
    public static Vector2 CornerOutward(Vector2 point) => Water.FromCornerCentre(point).normalized;

    /// <summary>A rectangle with rounded corners, centred on the origin.</summary>
    private readonly struct RoundedBox
    {
        public readonly Vector2 Extents;
        public readonly float Radius;

        public RoundedBox(Vector2 extents, float radius)
        {
            Extents = extents;
            Radius = Mathf.Clamp(radius, 0f, Mathf.Min(extents.x, extents.y));
        }

        // Corners keep their centre as the box shrinks, so they tighten until they are square.
        public RoundedBox Shrink(Vector2 inset) =>
            new RoundedBox(Vector2.Max(Extents - inset, Vector2.zero), Radius - (inset.x + inset.y) * 0.5f);

        /// <summary>True in the four squares the corners are cut from, and beyond them. Never for square corners.</summary>
        public bool InCorner(Vector2 p) =>
            Radius > 0f && Mathf.Abs(p.x) > Extents.x - Radius && Mathf.Abs(p.y) > Extents.y - Radius;

        /// <summary>Offset from the centre of the nearest corner's curve.</summary>
        public Vector2 FromCornerCentre(Vector2 p) =>
            p - new Vector2(Mathf.Sign(p.x) * (Extents.x - Radius), Mathf.Sign(p.y) * (Extents.y - Radius));

        public Vector2 Clamp(Vector2 p)
        {
            if (!InCorner(p))
                return new Vector2(Mathf.Clamp(p.x, -Extents.x, Extents.x), Mathf.Clamp(p.y, -Extents.y, Extents.y));

            Vector2 fromCentre = FromCornerCentre(p);
            return fromCentre.sqrMagnitude <= Radius * Radius ? p : p - fromCentre + fromCentre.normalized * Radius;
        }

        /// <summary>How far a point inside can go in a (normalised) direction, and which way is out there.</summary>
        public float DistanceToEdge(Vector2 from, Vector2 direction, out Vector2 outward)
        {
            float x = DistanceToSide(from.x, direction.x, Extents.x);
            float y = DistanceToSide(from.y, direction.y, Extents.y);
            float distance = Mathf.Min(x, y);
            outward = x <= y ? new Vector2(Mathf.Sign(direction.x), 0f) : new Vector2(0f, Mathf.Sign(direction.y));

            // The straight sides' path ends where a corner was cut away: it meets the curve first.
            Vector2 end = from + direction * distance;
            if (!InCorner(end)) return distance;

            Vector2 centre = end - FromCornerCentre(end);
            Vector2 offset = from - centre;
            float along = Vector2.Dot(offset, direction);
            float root = Mathf.Sqrt(Mathf.Max(0f, along * along - offset.sqrMagnitude + Radius * Radius));
            distance = Mathf.Clamp(root - along, 0f, distance);
            outward = (from + direction * distance - centre).normalized;
            return distance;
        }

        private static float DistanceToSide(float from, float direction, float extent) =>
            Mathf.Abs(direction) < 1e-6f
                ? float.MaxValue
                : Mathf.Max(0f, (Mathf.Sign(direction) * extent - from) / direction);
    }
}
