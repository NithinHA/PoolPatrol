using UnityEngine;

namespace Player
{
    /// <summary>
    /// Damped spring for procedural character motion. <see cref="Kick"/> takes the rough distance it
    /// should overshoot to. Step it in slices no longer than <see cref="MaxStep"/>: a stiff spring
    /// overshoots into nonsense on a long frame.
    /// </summary>
    public struct Spring
    {
        public const float MaxStep = 1f / 60f;

        public float Value;
        private float _velocity;

        public void Kick(float distance, float stiffness) => _velocity += distance * Mathf.Sqrt(stiffness) * 1.5f;

        public void Step(float target, float stiffness, float damping, float dt)
        {
            _velocity += ((target - Value) * stiffness - _velocity * damping) * dt;
            Value += _velocity * dt;
        }

        public void Reset() { Value = 0f; _velocity = 0f; }
    }
}
