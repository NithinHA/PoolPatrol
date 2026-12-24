using System.Collections.Generic;
using Abilities;
using UnityEngine;

namespace SpawningLogic
{
    [CreateAssetMenu(menuName = "PoolPatrol/Spawning/Arena Definition", fileName = "ArenaDefinition")]
    public class ArenaDefinitionSO : ScriptableObject
    {
        public string ArenaName;
        [TextArea] public string Description;
        public Sprite CardPreview;

        [Tooltip("Which arena this is, for filtering arena-specific Pool Goddess abilities " +
                 "(doc §11). Pick exactly one flag; leave as Any only for a test arena.")]
        public ArenaFlags Arena = ArenaFlags.Any;

        [Tooltip("The FTUE arena (Training Ground). A new player is sent straight into its first " +
                 "unfinished level, its levels chain into each other, and finishing it lands the " +
                 "player in the main menu with the next arena unlocked. At most one arena should set this.")]
        public bool IsTraining;

        [Tooltip("Props and pool materials spawned around the pool for this arena. Empty = the default pool.")]
        public ArenaEnvironment Environment;

        [Tooltip("Ordered list of levels (up to 5). Each entry is the spawn config for that level.")]
        public List<ArenaSpawnConfigSO> Levels = new();

        public int LevelCount => Levels.Count;
    }
}
