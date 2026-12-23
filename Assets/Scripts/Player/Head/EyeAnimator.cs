using Loadout;
using UnityEngine;

namespace Player.Head
{
    /// <summary>
    /// Picks which eye sprite shows, from an <see cref="EyeSetSO"/>. Plain class with no renderer and no
    /// allocations, shared by the in-game <see cref="CharacterHead"/> and the menu's CharacterHeadUI.
    ///
    /// Priority: hurt, then blink, then the resting look (focused or idle).
    /// </summary>
    public class EyeAnimator
    {
        private EyeSetSO _set;
        private EyeClip _clip;       // playing one-shot; null = resting
        private int _frame;
        private float _frameTimer;
        private int _focusFrame = -1; // -1 = idle eyes, otherwise an index into Focus
        private float _focusTimer;
        private float _nextBlink;
        private bool _blinkAgain;

        public Sprite Current { get; private set; }

        /// <summary>Resting look is the focused one.</summary>
        public bool Focused { get; set; }

        /// <summary>Stops the random idle blinks (e.g. while lining up a shot).</summary>
        public bool HoldBlinks { get; set; }

        /// <summary>Keeps the eyes shut once <see cref="Hurt"/> reaches its hold frame.</summary>
        public bool StayHurt { get; set; }

        public void SetEyes(EyeSetSO set)
        {
            _set = set;
            _clip = null;
            _focusFrame = -1;
            _blinkAgain = false;
            ScheduleBlink();
            Refresh();
        }

        /// <summary>Soft blink. Ignored while one is already playing, so rapid fire doesn't strobe.</summary>
        public void Blink()
        {
            if (_set == null || _clip != null || !_set.Blink.IsValid) return;
            Play(_set.Blink);
        }

        /// <summary>
        /// Quick hard blink for a shot. Cuts off an idle blink, but not a hurt or an earlier shot's blink,
        /// so the eyes still open between rapid shots.
        /// </summary>
        public void Shoot()
        {
            if (_set == null || !_set.Shoot.IsValid) return;
            if (_clip != null && _clip != _set.Blink) return;
            _blinkAgain = false;
            Play(_set.Shoot);
        }

        /// <summary>Hard close. Interrupts anything.</summary>
        public void Hurt()
        {
            if (_set == null || !_set.Hurt.IsValid) return;
            _blinkAgain = false;
            Play(_set.Hurt);
        }

        /// <summary>Advances time. Returns true when <see cref="Current"/> changed.</summary>
        public bool Tick(float dt)
        {
            if (_set == null) return false;

            Sprite before = Current;
            if (_clip != null) TickClip(dt);
            else TickRest(dt);
            Refresh();
            return !ReferenceEquals(before, Current);
        }

        private void Play(EyeClip clip)
        {
            _clip = clip;
            _frame = 0;
            _frameTimer = 0f;
            ScheduleBlink();
            Refresh();
        }

        private void TickClip(float dt)
        {
            if (StayHurt && _clip == _set.Hurt && _frame == _clip.HoldFrame) return;

            _frameTimer += dt;
            while (_frameTimer >= _clip.DurationOf(_frame))
            {
                _frameTimer -= _clip.DurationOf(_frame);
                if (++_frame < _clip.Frames.Length)
                {
                    if (StayHurt && _clip == _set.Hurt && _frame == _clip.HoldFrame) return;
                    continue;
                }

                // Open straight into whichever look is wanted now.
                _clip = null;
                _focusFrame = Focused ? _set.Focus.Frames.Length - 1 : -1;
                _focusTimer = 0f;
                return;
            }
        }

        private void TickRest(float dt)
        {
            int target = Focused ? _set.Focus.Frames.Length - 1 : -1;
            if (_focusFrame != target)
            {
                _focusTimer += dt;
                if (_focusTimer >= _set.Focus.FrameTime)
                {
                    _focusTimer = 0f;
                    _focusFrame += target > _focusFrame ? 1 : -1;
                }
            }

            if (HoldBlinks) return;

            _nextBlink -= dt;
            if (_nextBlink > 0f) return;

            bool wasSecond = _blinkAgain;
            Blink();
            _blinkAgain = !wasSecond && Random.value < _set.DoubleBlinkChance;
            if (_blinkAgain) _nextBlink = 0.08f;
        }

        private void ScheduleBlink()
        {
            if (_set != null) _nextBlink = Random.Range(_set.BlinkInterval.x, _set.BlinkInterval.y);
        }

        private void Refresh()
        {
            Current = _set == null ? null
                : _clip != null ? _clip.Frames[_frame]
                : _focusFrame >= 0 ? _set.Focus.Frames[_focusFrame]
                : _set.Idle;
        }
    }
}
