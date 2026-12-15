using System;
using DG.Tweening;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Enemy.Attack
{
    /// <summary>
    /// The "spot, wind up, strike, cool down" loop shared by ranged enemies, plus the range disk
    /// that shows how close is too close. A subclass only decides what the strike is: a pistol
    /// shot, a tongue lash, a crab's claw. Everything here is driven from <see cref="Tick"/>, so it
    /// pauses with the enemy (spawning, dead).
    /// <list type="number">
    /// <item><b>Idle</b>: waits for a player inside <see cref="m_AlertRadius"/>.</item>
    /// <item><b>Charging</b>: tracks the target for <see cref="m_ChargeTime"/> (the telegraph). The last
    /// <see cref="m_AimLockTime"/> seconds the aim is locked and the strike is committed, so the
    /// player can see where it will land and dodge.</item>
    /// <item><b>Striking</b>: the subclass's strike runs until it reports done.</item>
    /// <item><b>Cooldown</b>: keeps tracking for <see cref="m_CooldownTime"/>, then charges again.</item>
    /// </list>
    /// Losing the target (out of range, gone) while charging or cooling down drops back to Idle.
    /// </summary>
    public abstract class EnemyTargetedAttack : EnemyAttack
    {
        public enum AttackState
        {
            Idle,
            Charging,
            Striking,
            Cooldown
        }

        [Header("Targeting")]
        [SerializeField] protected float m_ChargeTime = 1.5f;
        [SerializeField] protected float m_CooldownTime = 2f;
        [Tooltip("Wind up for the full charge time before every strike. Off: only the first strike " +
                 "after spotting the player is telegraphed; later ones follow the cooldown directly.")]
        [SerializeField] protected bool m_ChargeEveryStrike = false;
        [Tooltip("Seconds at the end of the charge with the aim frozen. The strike can no longer be " +
                 "called off. 0 = tracks until the strike.")]
        [Min(0f)] [SerializeField] protected float m_AimLockTime = 0f;
        [Space]
        [SerializeField] protected float m_AlertRadius = 5f;
        [SerializeField] private SpriteRenderer m_AlertDisk;
        [SerializeField] private Color m_DiskNormalColor = Color.gray;
        [SerializeField] private Color m_DiskAlertColor = Color.yellow;
        [SerializeField] private float m_DiskScaleAnimDuration = .4f;

        [Header("Facing (optional)")]
        [Tooltip("Turns a 3/4-view character toward its target by sprite swap while charging, " +
                 "striking and cooling down.")]
        [SerializeField] private DirectionalSpriteSet m_FacingSprites = new();

        /// <summary>Raised as (old, new) on every state change.</summary>
        public event Action<AttackState, AttackState> OnStateChange;

        public AttackState State => _state;
        public float AlertRadius => m_AlertRadius;

        /// <summary>The player being attacked, or null while idle.</summary>
        protected Transform Target { get; private set; }

        /// <summary>True during the end of the charge, once the aim is frozen.</summary>
        protected bool IsAimLocked { get; private set; }

        /// <summary>Unit direction from this enemy to <see cref="Target"/>, as of the last tracking update.</summary>
        protected Vector2 AimDirection { get; private set; }

        private AttackState _state;
        private float _stateTimer;
        private float _chargeDuration;
        private Tween _alertDiskScaleTween;

        protected override void Awake()
        {
            base.Awake();
            if (m_AlertDisk != null)
            {
                UpdateDiskColor(false);
                m_AlertDisk.transform.localScale = Vector3.zero;
            }
        }

        protected virtual void Start()
        {
            // The disk pops up once the enemy is in the pool, not while it is still emerging.
            if (Controller.IsReady)
                ShowAlertDisk();
            else
                Controller.OnReady += ShowAlertDisk;
            Controller.OnDied += HandleOwnerDied;
        }

        protected virtual void OnDestroy()
        {
            if (Controller != null)
            {
                Controller.OnReady -= ShowAlertDisk;
                Controller.OnDied -= HandleOwnerDied;
            }
            _alertDiskScaleTween?.Kill();
        }

        public sealed override void Tick()
        {
            OnTick(Time.deltaTime);
            switch (_state)
            {
                case AttackState.Idle: TickIdle(); break;
                case AttackState.Charging: TickCharging(); break;
                case AttackState.Striking: TickStriking(); break;
                case AttackState.Cooldown: TickCooldown(); break;
            }
        }

#region Subclass hooks

        /// <summary>Starts the strike. <see cref="AimDirection"/> holds the final aim.</summary>
        protected abstract void BeginStrike();

        /// <summary>Advances the strike; return true once it has finished.</summary>
        protected abstract bool TickStrike(float deltaTime);

        /// <summary>The telegraph begins.</summary>
        protected virtual void OnChargeStarted() { }

        /// <summary>Every tick, before the state runs. For ambient animation (breathing, idling).</summary>
        protected virtual void OnTick(float deltaTime) { }

        /// <summary>Every charging tick, with the charge's progress 0..1. For the wind-up animation.</summary>
        protected virtual void TickCharge(float progress) { }

        /// <summary>The aim just froze: the strike will land along <see cref="AimDirection"/>.</summary>
        protected virtual void OnAimLocked() { }

        /// <summary>The telegraph was abandoned because the target escaped.</summary>
        protected virtual void OnChargeCancelled() { }

        /// <summary>
        /// Called every frame the target is tracked (charging, cooling down) after
        /// <see cref="AimDirection"/> is refreshed. The default faces the target via the facing sprites.
        /// </summary>
        protected virtual void TrackTarget()
        {
            m_FacingSprites.Face(AimDirection);
        }

        /// <summary>The enemy died, possibly mid-strike: put any strike visuals away.</summary>
        protected virtual void OnOwnerDied() { }

#endregion

#region States

        private void TickIdle()
        {
            Transform target = FindTargetInRange();
            if (target == null)
                return;

            Target = target;
            RefreshAim();
            StartCharging(m_ChargeTime);
        }

        private void TickCharging()
        {
            if (!IsAimLocked)
            {
                if (!IsTargetInRange())
                {
                    LoseTarget();
                    OnChargeCancelled();
                    return;
                }

                RefreshAim();
                TrackTarget();

                if (m_AimLockTime > 0f && _stateTimer <= m_AimLockTime)
                {
                    IsAimLocked = true;
                    OnAimLocked();
                }
            }

            _stateTimer -= Time.deltaTime;
            TickCharge(_chargeDuration > 0f ? Mathf.Clamp01(1f - _stateTimer / _chargeDuration) : 1f);
            if (_stateTimer <= 0f)
            {
                ChangeState(AttackState.Striking);
                BeginStrike();
            }
        }

        private void TickStriking()
        {
            if (!TickStrike(Time.deltaTime))
                return;

            _stateTimer = m_CooldownTime;
            ChangeState(AttackState.Cooldown);
        }

        private void TickCooldown()
        {
            if (!IsTargetInRange())
            {
                LoseTarget();
                return;
            }

            RefreshAim();
            TrackTarget();

            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
                StartCharging(m_ChargeEveryStrike ? m_ChargeTime : 0f);
        }

#endregion

        private void StartCharging(float duration)
        {
            _stateTimer = duration;
            _chargeDuration = duration;
            IsAimLocked = false;
            ChangeState(AttackState.Charging);
            OnChargeStarted();
        }

        private void LoseTarget()
        {
            Target = null;
            ChangeState(AttackState.Idle);
        }

        private void RefreshAim()
        {
            Vector2 toTarget = Target.position - transform.position;
            if (toTarget.sqrMagnitude > 0.0001f)
                AimDirection = toTarget.normalized;
        }

        private bool IsTargetInRange() =>
            Target != null && Vector2.Distance(Target.position, transform.position) <= m_AlertRadius;

        /// <summary>The closest player inside the alert radius, or null.</summary>
        private Transform FindTargetInRange()
        {
            GameObject[] players = GameObject.FindGameObjectsWithTag(Constants.GameConstants.TAG_Player);
            Transform closest = null;
            float closestDist = m_AlertRadius;

            foreach (GameObject player in players)
            {
                float dist = Vector2.Distance(player.transform.position, transform.position);
                if (dist <= closestDist)
                {
                    closest = player.transform;
                    closestDist = dist;
                }
            }
            return closest;
        }

        private void ChangeState(AttackState newState)
        {
            AttackState oldState = _state;
            _state = newState;

            if (newState == AttackState.Charging && oldState == AttackState.Idle)
                UpdateDiskColor(true);
            else if (newState == AttackState.Idle && oldState != AttackState.Idle)
                UpdateDiskColor(false);

            OnStateChange?.Invoke(oldState, _state);
        }

        private void HandleOwnerDied()
        {
            OnOwnerDied();
            if (m_AlertDisk != null)
            {
                _alertDiskScaleTween?.Kill();
                m_AlertDisk.gameObject.SetActive(false);
            }
        }

#region Range disk

        private void ShowAlertDisk()
        {
            if (m_AlertDisk == null)
                return;
            float diskScale = m_AlertRadius * 2;
            _alertDiskScaleTween = m_AlertDisk.transform.DOScale(diskScale, m_DiskScaleAnimDuration)
                .SetEase(Ease.OutBack).OnComplete(() => _alertDiskScaleTween = null);
        }

        private void UpdateDiskColor(bool isAlert)
        {
            if (m_AlertDisk != null)
                m_AlertDisk.color = isAlert ? m_DiskAlertColor : m_DiskNormalColor;
        }

#endregion

#if UNITY_EDITOR
#region Debug

        protected virtual void OnDrawGizmos()
        {
            Handles.color = Target != null ? Color.yellow : Color.green;
            Handles.DrawWireDisc(transform.position, Vector3.forward, m_AlertRadius);

            if (Target != null)
                Handles.DrawLine(transform.position, Target.position + (Vector3)AimDirection);
        }

#endregion
#endif
    }
}
