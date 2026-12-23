using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// How a weapon is held and how it feels in the hand: where the fist closes on it and how hard it
    /// kicks. Put one on every player weapon; PlayerHandRig reads it and does the moving. Positions use
    /// the weapon's own space, where the barrel points along -X and up is +Y (same as the fire point).
    /// </summary>
    public class WeaponGrip : MonoBehaviour
    {
        [Tooltip("The gun picture. It is moved by the hand, so don't put the fire point under it.")]
        [SerializeField] private SpriteRenderer m_Gfx;
        [Tooltip("Centre of the handle, where the fist closes.")]
        [SerializeField] private Vector2 m_GripPoint;

        [Header("Shot")]
        [Tooltip("How far a shot shoves the gun back, world units.")]
        [Min(0f)] [SerializeField] private float m_Kick = 0.16f;
        [Tooltip("How far a shot throws the muzzle up, degrees.")]
        [Min(0f)] [SerializeField] private float m_KickTilt = 22f;

        [Header("Reload")]
        [Tooltip("How far the muzzle hangs while the gun can't fire, degrees.")]
        [SerializeField] private float m_ReloadDip = 26f;
        [Tooltip("How far the gun is pulled in while it can't fire, world units.")]
        [SerializeField] private float m_ReloadPull = 0.06f;
        [Tooltip("Shove for each round loaded one at a time (shotgun pump), world units.")]
        [Min(0f)] [SerializeField] private float m_Pump = 0.08f;

        public SpriteRenderer Gfx => m_Gfx;
        public Vector2 GripPoint => m_GripPoint;
        public float Kick => m_Kick;
        public float KickTilt => m_KickTilt;
        public float ReloadDip => m_ReloadDip;
        public float ReloadPull => m_ReloadPull;
        public float Pump => m_Pump;

        // How the picture was authored; the rig poses it relative to this.
        public Vector3 RestPosition { get; private set; }
        public float RestAngle { get; private set; }
        public Vector3 RestScale { get; private set; }

        private void Awake()
        {
            if (m_Gfx == null)
            {
                Debug.LogError("[WeaponGrip] Gfx is not assigned.", this);
                return;
            }

            Transform gfx = m_Gfx.transform;
            RestPosition = gfx.localPosition;
            RestAngle = gfx.localEulerAngles.z;
            RestScale = gfx.localScale;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(transform.TransformPoint(m_GripPoint), 0.05f);
        }
    }
}
