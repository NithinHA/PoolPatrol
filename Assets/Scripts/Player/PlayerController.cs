using System;
using Movement;
using PTL.Framework;
using PTL.Framework.Services;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using Weapon;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Player
{
    public class PlayerController : MonoBehaviour
    {
        /// <summary>
        /// The local player on this device.
        /// Set by LevelManager.SetLocalPlayer() at game-start.
        /// In multiplayer, only the locally-controlled PlayerController has IsLocalPlayer = true.
        /// </summary>
        public static PlayerController Local { get; private set; }
        public bool IsLocalPlayer { get; private set; }

        [Header("Player references")]
        public PlayerHealth PlayerHealth;
        public PlayerWeaponController PlayerWeaponController;
        public RippleCausingParticleEmitter WaterRippleParticleEmitter;
        public PlayerCombo PlayerCombo;

        private ImpulseMover _impulseMover;
        public ImpulseMover ImpulseMover => _impulseMover;

        public Action<Vector2> OnPointerDownEvent;
        public Action<Vector2> OnPointerUpdateEvent;
        public Action<Vector2, Vector2> OnHoldStartEvent;
        public Action<Vector2, Vector2> OnHoldUpdateEvent;
        public Action<Vector2, Vector2> OnFireReleaseEvent;
        /// <summary>A press was dropped without firing (pause, debug panel, system-cancelled touch).</summary>
        public Action OnPointerCancelEvent;

        [Header("Input Settings")]
        public float HoldThreshold = 0.15f;

        /// <summary>
        /// Optional shot helper (Training Ground). When set, the release point is bent toward a
        /// target before the shot fires, so the bullet and the recoil both follow the assisted aim.
        /// </summary>
        public IAimAssist AimAssist { get; set; }

        /// <summary>
        /// Whether the press that raised the latest <see cref="OnFireReleaseEvent"/> was a
        /// tap-and-hold (held past <see cref="HoldThreshold"/>) rather than a quick tap. Valid
        /// inside release listeners.
        /// </summary>
        public bool LastReleaseWasHold { get; private set; }

        private bool _isPointerDown;
        private bool _isHolding;
        private float _pointerDownTime;
        private Vector2 _currentPointerPos;

        // The one press being followed. Other fingers are ignored until it lifts.
        private TouchControl _finger;    // null when the press is a mouse or pen
        private int _fingerId;
        private Pointer _pointer;        // the mouse or pen, when _finger is null

        private Camera _mainCam;
        private IPauseService _pause;

#region Unity callbacks
        
        private void Awake()
        {
            // in multiplayer scenario, ImpulseMover should be attached to the common floatie instead of PlayerController.
            _impulseMover = GetComponent<ImpulseMover>();
            _impulseMover.AssignParticleEmitter(WaterRippleParticleEmitter);
            _mainCam = Camera.main;
        }

        private void Start()
        {
            _pause = ServiceLocator.GetPauseService();
        }

        /// <summary>
        /// Designates this instance as the local player for this session.
        /// </summary>
        public void SetLocal()
        {
            Local = this;
            IsLocalPlayer = true;
        }

        private void OnDestroy()
        {
            if (Local == this) Local = null;
        }

        void Update()
        {
            // A timescale freeze stops physics and every deltaTime-driven system, but Update still
            // runs - so input has to be gated explicitly or the player could shoot from inside the
            // Goddess shop. Any half-finished press is dropped so releasing over the UI cannot fire.
            if ((_pause != null && _pause.IsPaused) || DebugInputGate.IsBlocking)
            {
                CancelPress();
                return;
            }

            _impulseMover.Tick();

            // The current press is handled before looking for a new one, so a finger lifting and
            // another landing in the same frame both count.
            if (_isPointerDown)
                TrackPress();

            if (!_isPointerDown && TryBeginPress())
            {
                _isPointerDown = true;
                _isHolding = false;
                _pointerDownTime = Time.time;
                _currentPointerPos = PressPosition();
                OnPointerDownEvent?.Invoke(_mainCam.ScreenToWorldPoint(_currentPointerPos));
                TrackPress();    // a tap can begin and end within one frame
            }
        }

#endregion

#region Press tracking

        private bool TryBeginPress()
        {
            if (Touchscreen.current != null)
            {
                foreach (TouchControl touch in Touchscreen.current.touches)
                {
                    if (!touch.press.wasPressedThisFrame) continue;

                    _finger = touch;
                    _fingerId = touch.touchId.ReadValue();
                    _pointer = null;
                    return true;
                }
            }

            Pointer pointer = Pointer.current;
            if (pointer == null || pointer is Touchscreen || !pointer.press.wasPressedThisFrame)
                return false;

            _finger = null;
            _pointer = pointer;
            return true;
        }

        private Vector2 PressPosition() => _finger != null
            ? _finger.position.ReadValue()
            : _pointer.position.ReadValue();

        private void TrackPress()
        {
            // A touch slot is reused once its finger lifts, so a changed id means ours is gone.
            bool isSamePress = _finger != null
                ? _finger.touchId.ReadValue() == _fingerId
                : _pointer.added;

            if (isSamePress && _finger != null && _finger.phase.ReadValue() == TouchPhase.Canceled)
            {
                CancelPress();
                return;
            }

            if (isSamePress)
                _currentPointerPos = PressPosition();

            // Checked as state rather than as a release edge, so a missed release can't strand the press.
            bool isStillDown = isSamePress && (_finger != null ? _finger.press.isPressed : _pointer.press.isPressed);

            Vector3 worldPos = _mainCam.ScreenToWorldPoint(_currentPointerPos);
            Vector2 fireDir = ((Vector2)worldPos - (Vector2)transform.position).normalized;

            OnPointerUpdateEvent?.Invoke(worldPos);

            if (!_isHolding && Time.time - _pointerDownTime >= HoldThreshold)
            {
                _isHolding = true;
                OnHoldStartEvent?.Invoke(fireDir, worldPos);
            }

            if (_isHolding)
            {
                OnHoldUpdateEvent?.Invoke(fireDir, worldPos);
            }

            if (isStillDown)
                return;

            if (AimAssist != null)
            {
                worldPos = AimAssist.Adjust(transform.position, worldPos);
                fireDir = ((Vector2)worldPos - (Vector2)transform.position).normalized;
            }

            LastReleaseWasHold = _isHolding;
            _isPointerDown = false;
            _isHolding = false;
            OnFireReleaseEvent?.Invoke(fireDir, worldPos);
            _impulseMover.ApplyImpulse(-fireDir);
        }

        private void CancelPress()
        {
            if (!_isPointerDown) return;

            _isPointerDown = false;
            _isHolding = false;
            OnPointerCancelEvent?.Invoke();
        }

#endregion

#region Physics callbacks

        private void FixedUpdate()
        {
            _impulseMover.FixedTick();
        }

        private void OnCollisionEnter2D(Collision2D other)
        {
            if (other.gameObject.CompareTag(Constants.GameConstants.TAG_Enemy))
            {
                Vector2 source = other.contactCount > 0
                    ? other.GetContact(0).point
                    : (Vector2)other.transform.position;
                PlayerHealth.TakeDamage(source);
            }
        }

#endregion
    }
}
