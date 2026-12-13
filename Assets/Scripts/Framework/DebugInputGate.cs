namespace PTL.Framework
{
    /// <summary>
    /// Lets the in-game debug panel claim the pointer so a tap on one of its buttons doesn't also
    /// fire the player's weapon. Gameplay input readers (<c>PlayerController</c>) treat
    /// <see cref="IsBlocking"/> like a pause. Always false in release builds, where the panel is
    /// compiled out.
    /// </summary>
    public static class DebugInputGate
    {
        public static bool IsBlocking { get; set; }
    }
}
