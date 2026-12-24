public class Constants
{
    public class GameConstants
    {

#region Tags

        public const string TAG_Player = "Player";
        public const string TAG_Enemy = "Enemy";
        public const string TAG_Bullet = "Bullet";
        public const string TAG_ScreenEdges = "ScreenEdges";

#endregion

    }

    public class EnvironmentConstants
    {
        public const bool IsMovementWithinScreenBounds = true;
        // The pool's limits vary per arena: see PoolArea.
    }
    
    public static class Audio
    {
        public const string BGM = "BGM";

        public const string CLICK = "Click";
        // public const string PICK = "Pick";
        // public const string DROP = "Drop";
        //     
        // public const string WIN = "Win";
        // public const string LOSE = "Lose";
        // public const string DRAW = "Draw";
    }

    public static class SceneNames
    {
        public const string BOOTSTRAP = "Bootstrap";
        public const string MENU = "Menu";
        public const string GAME = "Game";
    }

    public static class MultiplayerConstants
    {
        public const string PlayerProperty_Name = "Name";
        public const string PlayerProperty_Character = "Character";
        public const string PlayerProperty_Floatie = "Floatie";
        public const string PlayerProperty_Weapon = "Weapon";
        public const string PlayerProperty_Ready = "Ready";
    }
}
