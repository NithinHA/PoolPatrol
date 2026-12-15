namespace Enemy.Attack
{
    /// <summary>
    /// How an enemy hurts the player beyond touching them. Ticked by <see cref="EnemyController"/>
    /// only while the enemy is ready and alive. Ranged "spot, wind up, strike, cool down" attacks
    /// derive from <see cref="EnemyTargetedAttack"/>.
    /// </summary>
    public abstract class EnemyAttack : EnemyComponentBase
    {
        public abstract void Tick();
    }
}
