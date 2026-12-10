using System;
using System.Collections.Generic;
using UnityEngine;
using Utils;

namespace Weapon
{
    /// <summary>What a grenade does when it touches down.</summary>
    public enum GrenadeLanding
    {
        /// <summary>Fused grenade: sits, blinks and explodes with an area blast (hold-to-aim shots).</summary>
        Explode,

        /// <summary>Cannonball: kills an enemy it lands right on, otherwise splashes and sinks (tap shots).</summary>
        Sink,
    }

    /// <summary>
    /// Per-shot tuning, so the tap cannonball, the charged grenade and their chain bomblets can each
    /// have their own arc, landing and look while sharing one <see cref="Grenade"/> prefab.
    /// </summary>
    [Serializable]
    public class GrenadeProfile
    {
        [Tooltip("Arc shape and fake-height cues for this shot's flight.")]
        public GrenadeArc Arc = new();

        [Tooltip("Visual size multiplier for the body and shadow.")]
        [Min(0.05f)] public float VisualScale = 1f;

        [Tooltip("Explode: area blast after the fuse. Sink: kills only what it lands on, then sinks with a splash.")]
        public GrenadeLanding Landing = GrenadeLanding.Explode;

        [Tooltip("Flicker while in the air. Tells cannonballs (which never explode) apart from grenades.")]
        public bool BlinkInFlight;

        [Header("Impact")]
        [Tooltip("Explode: blow up at once, skipping the fuse, when an enemy is this close to the landing point.\n" +
                 "Sink: always on. This is the cannonball's hit radius.")]
        public bool DetonateOnDirectHit = true;

        [Tooltip("How close (world units) an enemy must be to the landing point to count as a direct hit.")]
        [Min(0f)] public float DirectHitRadius = 0.45f;

        [Tooltip("Explode only: seconds the grenade glows red after a direct hit before it explodes. Keep this tiny.")]
        [Min(0f)] public float DirectHitDelay = 0.06f;

        [Header("Fuse (Explode only)")]
        [Tooltip("Seconds the grenade sits blinking on the ground before it explodes.")]
        [Min(0f)] public float FuseDuration = 0.5f;

        [Tooltip("Number of red blinks during the fuse.")]
        [Min(1)] public int FuseBlinks = 2;
    }

    /// <summary>
    /// One lobbed shot. Flies a fake-3D arc (see <see cref="GrenadeArc"/>), lands, and depending on its
    /// <see cref="GrenadeLanding"/> either blinks and explodes, or sinks. Either way it reports to its owner
    /// once through <c>onDetonate</c>; damage, scoring and chain reactions are the owner's job.
    ///
    /// It also plays its own cheap aftermath on the same GameObject, so nothing extra is pooled or
    /// spawned: an expanding shockwave ring, a scorch mark that fades out, and a burst of debris
    /// particles. Then it hands itself back to its owner's pool (or destroys itself if it has none).
    ///
    /// Runs on scaled time, so a paused run freezes it in place.
    /// </summary>
    public class Grenade : MonoBehaviour
    {
        private enum State { Idle, Flying, Fused, Aftermath }

        [Header("Renderers")]
        [Tooltip("Moves along the arc. It's lifted and scaled with height, and holds the body sprite and the optional trail.")]
        [SerializeField] private Transform m_Body;
        [SerializeField] private SpriteRenderer m_BodyRenderer;
        [Tooltip("Stays on the ground path under the body.")]
        [SerializeField] private SpriteRenderer m_ShadowRenderer;
        [SerializeField] private TrailRenderer m_Trail;

        [Header("Look")]
        [SerializeField] private Color m_BodyColor = new(0.36f, 0.45f, 0.2f, 1f);
        [SerializeField] private Color m_BlinkColor = new(1f, 0.15f, 0.1f, 1f);
        [Tooltip("Body size in world units at ground level, before the profile's visual scale.")]
        [Min(0.01f)] [SerializeField] private float m_BodySize = 0.45f;
        [Tooltip("Shadow size relative to the body.")]
        [Min(0.01f)] [SerializeField] private float m_ShadowSize = 1.15f;

        [Header("Shadow vs height")]
        [Tooltip("Shadow scale at the apex, relative to its ground size.")]
        [Range(0f, 1f)] [SerializeField] private float m_ShadowScaleAtApex = 0.55f;
        [Tooltip("Shadow opacity at the apex, relative to its ground opacity.")]
        [Range(0f, 1f)] [SerializeField] private float m_ShadowAlphaAtApex = 0.5f;
        [Tooltip("Reference height for the two values above. Lobs below this shrink the shadow less.")]
        [Min(0.1f)] [SerializeField] private float m_ShadowReferenceHeight = 2.5f;

        [Header("Motion")]
        [Tooltip("Tumble speed in degrees per second (direction is random per grenade).")]
        [SerializeField] private float m_SpinSpeed = 540f;
        [Tooltip("Scale pop on each fuse blink.")]
        [Min(0f)] [SerializeField] private float m_BlinkPulse = 0.25f;
        [Tooltip("Squash on touchdown: x/y scale multipliers that ease back to 1.")]
        [SerializeField] private Vector2 m_LandSquash = new(1.3f, 0.75f);
        [Min(0.01f)] [SerializeField] private float m_LandSquashDuration = 0.12f;

        [Header("In-flight blink (cannonballs)")]
        [SerializeField] private Color m_FlightBlinkColor = new(1f, 0.95f, 0.7f, 1f);
        [Tooltip("Blinks per second while airborne.")]
        [Min(0.1f)] [SerializeField] private float m_FlightBlinkRate = 9f;

        [Header("Fuse shake (grenades)")]
        [Tooltip("World-unit jitter of the body while the fuse burns. It ramps up toward the blast.")]
        [Min(0f)] [SerializeField] private float m_FuseShake = 0.05f;
        [Tooltip("Jitter changes this many times per second.")]
        [Min(1f)] [SerializeField] private float m_FuseShakeRate = 40f;

        [Header("Sink (cannonballs)")]
        [Min(0.01f)] [SerializeField] private float m_SinkDuration = 0.18f;

        [Header("Explosion aftermath")]
        [Tooltip("Expanding ring at the blast edge. Optional.")]
        [SerializeField] private SpriteRenderer m_Shockwave;
        [Tooltip("Ring grows from this fraction of the blast radius to the full radius.")]
        [Range(0f, 1f)] [SerializeField] private float m_ShockwaveStart = 0.3f;
        [Min(0.01f)] [SerializeField] private float m_ShockwaveDuration = 0.25f;
        [Tooltip("Dark scorch left on the water. Optional.")]
        [SerializeField] private SpriteRenderer m_Scorch;
        [Tooltip("Scorch diameter as a fraction of the blast diameter.")]
        [Min(0f)] [SerializeField] private float m_ScorchSize = 0.75f;
        [Tooltip("Seconds the scorch stays fully visible, then seconds it takes to fade.")]
        [SerializeField] private Vector2 m_ScorchHoldAndFade = new(1.2f, 1.8f);
        [Tooltip("Debris burst. It should simulate in world space. Optional.")]
        [SerializeField] private ParticleSystem m_Debris;
        [Tooltip("Debris particles per unit of blast radius (capped by the system's max particles).")]
        [Min(0f)] [SerializeField] private float m_DebrisPerRadius = 8f;

        [Header("Direct hit")]
        [SerializeField] private LayerMask m_EnemyMask = 1 << 8;

        /// <summary>Ground position (where it lands).</summary>
        public Vector2 Position { get; private set; }

        /// <summary>Blast radius for an exploding grenade. Unused by cannonballs.</summary>
        public float Radius { get; private set; }

        /// <summary>0 for a launched shot, 1 for a bomblet popped by it, and so on.</summary>
        public int Generation { get; private set; }

        /// <summary>How this one lands (explode or sink).</summary>
        public GrenadeLanding Landing => _profile.Landing;

        /// <summary>Hit radius used by a sinking cannonball.</summary>
        public float ImpactRadius => _profile.DirectHitRadius;

        /// <summary>True if it went off on a direct hit rather than after its fuse.</summary>
        public bool WasDirectHit { get; private set; }

        private State _state = State.Idle;
        private GrenadeProfile _profile = new();
        private Action<Grenade> _onDetonate;

        private Vector2 _from;
        private Vector2 _to;
        private float _apex;
        private float _flightTime;
        private float _timer;
        private float _fuseTime;
        private float _spinDirection;
        private float _shadowBaseAlpha = 0.35f;
        private float _shakeTimer;
        private Vector2 _shakeOffset;
        private Color _scorchColor = Color.black;
        private Color _shockwaveColor = Color.white;
        private Vector3 _bodyScaleAtSink;
        private float _aftermathLife;
        private Action<Grenade> _onFinished;

        private static readonly List<Collider2D> s_Hits = new();

        private void Awake()
        {
            if (m_BodyRenderer != null && m_BodyRenderer.sprite == null)
                m_BodyRenderer.sprite = ProceduralSprites.Grenade;
            if (m_ShadowRenderer != null)
            {
                if (m_ShadowRenderer.sprite == null)
                    m_ShadowRenderer.sprite = ProceduralSprites.SoftDisc;
                _shadowBaseAlpha = m_ShadowRenderer.color.a;
            }
            if (m_Scorch != null)
            {
                if (m_Scorch.sprite == null)
                    m_Scorch.sprite = ProceduralSprites.Scorch;
                _scorchColor = m_Scorch.color;
                m_Scorch.enabled = false;
            }
            if (m_Shockwave != null)
            {
                if (m_Shockwave.sprite == null)
                    m_Shockwave.sprite = ProceduralSprites.Ring;
                _shockwaveColor = m_Shockwave.color;
                m_Shockwave.enabled = false;
            }
        }

        /// <summary>
        /// Starts the throw. <paramref name="onDetonate"/> is invoked exactly once, on landing (cannonball)
        /// or on explosion (grenade). The grenade then cleans itself up.
        /// </summary>
        public void Launch(Vector2 from, Vector2 to, float groundSpeed, float radius, int generation,
                           GrenadeProfile profile, Action<Grenade> onDetonate, Action<Grenade> onFinished = null)
        {
            _profile = profile ?? new GrenadeProfile();
            _onDetonate = onDetonate;
            _onFinished = onFinished;
            ResetVisuals();
            _from = from;
            _to = to;
            Position = to;
            Radius = radius;
            Generation = generation;

            float distance = Vector2.Distance(from, to);
            _apex = _profile.Arc.ApexFor(distance);
            _flightTime = _profile.Arc.FlightTimeFor(distance, groundSpeed);
            _timer = 0f;
            _spinDirection = UnityEngine.Random.value < 0.5f ? -1f : 1f;

            SetBodyColor(m_BodyColor);
            transform.position = from;
            ApplyFlightPose(0f);
            if (m_Trail != null)
            {
                m_Trail.Clear();
                m_Trail.emitting = true;
            }

            _state = State.Flying;
        }

        /// <summary>Undoes everything a previous flight and aftermath changed, so a pooled grenade starts clean.</summary>
        private void ResetVisuals()
        {
            WasDirectHit = false;
            _shakeTimer = 0f;
            _shakeOffset = Vector2.zero;

            if (m_Body != null)
                m_Body.localRotation = Quaternion.identity;
            if (m_BodyRenderer != null)
                m_BodyRenderer.enabled = true;
            if (m_ShadowRenderer != null)
            {
                m_ShadowRenderer.enabled = true;
                Color c = m_ShadowRenderer.color;
                c.a = _shadowBaseAlpha;
                m_ShadowRenderer.color = c;
            }
            if (m_Scorch != null)
                m_Scorch.enabled = false;
            if (m_Shockwave != null)
                m_Shockwave.enabled = false;
            if (m_Debris != null)
                m_Debris.Clear();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            switch (_state)
            {
                case State.Flying:    TickFlight(dt);    break;
                case State.Fused:     TickFuse(dt);      break;
                case State.Aftermath: TickAftermath(dt); break;
            }
        }

#region Flight

        private void TickFlight(float dt)
        {
            _timer += dt;
            float t = Mathf.Clamp01(_timer / _flightTime);
            ApplyFlightPose(t);

            if (_profile.BlinkInFlight)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(_timer * m_FlightBlinkRate * Mathf.PI * 2f);
                SetBodyColor(Color.Lerp(m_BodyColor, m_FlightBlinkColor, wave * wave));
            }

            if (t >= 1f)
                Land();
        }

        private void ApplyFlightPose(float t)
        {
            GrenadeArc arc = _profile.Arc;
            Vector2 ground = Vector2.Lerp(_from, _to, t);
            float height = GrenadeArc.HeightAt(t, _apex);
            float scale = _profile.VisualScale;

            transform.position = ground;

            if (m_Body != null)
            {
                m_Body.position = arc.Project(ground, height);
                float bodySize = m_BodySize * scale * arc.ScaleAt(height);
                m_Body.localScale = new Vector3(bodySize, bodySize, 1f);
                m_Body.Rotate(0f, 0f, m_SpinSpeed * _spinDirection * Time.deltaTime);
            }

            if (m_ShadowRenderer != null)
            {
                float k = Mathf.Clamp01(height / m_ShadowReferenceHeight);
                float shadowSize = m_BodySize * m_ShadowSize * scale * Mathf.Lerp(1f, m_ShadowScaleAtApex, k);
                m_ShadowRenderer.transform.localScale = new Vector3(shadowSize, shadowSize * 0.6f, 1f);
                Color c = m_ShadowRenderer.color;
                c.a = _shadowBaseAlpha * Mathf.Lerp(1f, m_ShadowAlphaAtApex, k);
                m_ShadowRenderer.color = c;
            }
        }

        private void Land()
        {
            if (m_Trail != null)
                m_Trail.emitting = false;
            if (m_Body != null)
                m_Body.position = (Vector2)transform.position;

            if (_profile.Landing == GrenadeLanding.Sink)
            {
                // Cannonball: no fuse. The owner decides hit or splash; we just go under.
                SetBodyColor(m_BodyColor);
                Detonate();
                return;
            }

            WasDirectHit = _profile.DetonateOnDirectHit && HasEnemyUnder(_to, _profile.DirectHitRadius);

            _timer = 0f;
            _fuseTime = WasDirectHit ? _profile.DirectHitDelay : _profile.FuseDuration;
            SetBodyColor(WasDirectHit ? m_BlinkColor : m_BodyColor);

            _state = State.Fused;
            if (_fuseTime <= 0f)
                Detonate();
        }

#endregion

#region Fuse

        private void TickFuse(float dt)
        {
            _timer += dt;
            float progress = Mathf.Clamp01(_timer / Mathf.Max(0.0001f, _fuseTime));

            float bodySize = m_BodySize * _profile.VisualScale;
            Vector3 scale = new(bodySize, bodySize, 1f);

            // Touchdown squash, easing back to round.
            float squashT = Mathf.Clamp01(_timer / m_LandSquashDuration);
            scale.x *= Mathf.Lerp(m_LandSquash.x, 1f, squashT);
            scale.y *= Mathf.Lerp(m_LandSquash.y, 1f, squashT);

            float redness = 1f;
            if (!WasDirectHit)
            {
                // Each blink is a cycle of off → red → off. The grenade stays red for the last
                // moment, so the explosion visibly comes out of a red grenade.
                float phase = progress * _profile.FuseBlinks;
                float wave = Mathf.Sin(Mathf.Repeat(phase, 1f) * Mathf.PI);
                redness = phase >= _profile.FuseBlinks - 0.5f ? 1f : wave;
                SetBodyColor(Color.Lerp(m_BodyColor, m_BlinkColor, redness));
            }
            scale *= 1f + m_BlinkPulse * redness;

            if (m_Body != null)
            {
                m_Body.localScale = scale;

                // A nervous rattle that grows toward the blast.
                _shakeTimer -= dt;
                if (_shakeTimer <= 0f)
                {
                    _shakeTimer = 1f / m_FuseShakeRate;
                    _shakeOffset = UnityEngine.Random.insideUnitCircle * (m_FuseShake * (0.35f + 0.65f * progress));
                }
                m_Body.position = (Vector2)transform.position + _shakeOffset;
            }

            if (_timer >= _fuseTime)
                Detonate();
        }

#endregion

#region Detonation & aftermath

        private void Detonate()
        {
            if (_state == State.Aftermath)
                return;
            _state = State.Aftermath;
            _timer = 0f;

            if (m_Body != null)
            {
                m_Body.position = (Vector2)transform.position;
                _bodyScaleAtSink = m_Body.localScale;
            }

            Action<Grenade> callback = _onDetonate;
            _onDetonate = null;
            callback?.Invoke(this);

            if (_profile.Landing == GrenadeLanding.Explode)
            {
                if (m_BodyRenderer != null) m_BodyRenderer.enabled = false;
                if (m_ShadowRenderer != null) m_ShadowRenderer.enabled = false;
                StartExplosionAftermath();
            }
            else if (m_ShadowRenderer != null)
            {
                m_ShadowRenderer.enabled = false;
            }

            _aftermathLife = AftermathLifetime();
        }

        private void Finish()
        {
            _state = State.Idle;
            if (m_Trail != null)
                m_Trail.Clear();

            Action<Grenade> finished = _onFinished;
            _onFinished = null;
            if (finished != null)
                finished(this);
            else
                Destroy(gameObject);
        }

        private void StartExplosionAftermath()
        {
            float diameter = Radius * 2f;
            float rootScale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));

            if (m_Scorch != null && diameter > 0f)
            {
                float size = diameter * m_ScorchSize / rootScale;
                m_Scorch.transform.localScale = new Vector3(size, size, 1f);
                m_Scorch.transform.rotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
                m_Scorch.color = _scorchColor;
                m_Scorch.enabled = true;
            }

            if (m_Shockwave != null && diameter > 0f)
            {
                m_Shockwave.enabled = true;
                ApplyShockwave(0f);
            }

            if (m_Debris != null && Radius > 0f)
            {
                ParticleSystem.ShapeModule shape = m_Debris.shape;
                shape.radius = Radius * 0.25f;
                m_Debris.transform.position = transform.position;
                m_Debris.Emit(Mathf.Max(1, Mathf.RoundToInt(Radius * m_DebrisPerRadius)));
            }
        }

        private void TickAftermath(float dt)
        {
            _timer += dt;
            if (_timer >= _aftermathLife)
            {
                Finish();
                return;
            }

            if (_profile.Landing == GrenadeLanding.Sink)
            {
                // Shrink, darken and slide a touch down-screen, as if going under the surface.
                float k = Mathf.Clamp01(_timer / m_SinkDuration);
                if (m_Body != null)
                {
                    m_Body.localScale = _bodyScaleAtSink * (1f - k);
                    m_Body.position = (Vector2)transform.position + Vector2.down * (0.08f * k);
                }
                Color c = Color.Lerp(m_BodyColor, new Color(0.1f, 0.25f, 0.35f, 0f), k);
                SetBodyColor(c);
                return;
            }

            if (m_Shockwave != null && m_Shockwave.enabled)
            {
                float k = Mathf.Clamp01(_timer / m_ShockwaveDuration);
                ApplyShockwave(k);
                if (k >= 1f)
                    m_Shockwave.enabled = false;
            }

            if (m_Scorch != null && m_Scorch.enabled)
            {
                float fade = Mathf.Clamp01((_timer - m_ScorchHoldAndFade.x) / Mathf.Max(0.01f, m_ScorchHoldAndFade.y));
                Color c = _scorchColor;
                c.a *= 1f - fade;
                m_Scorch.color = c;
            }
        }

        private void ApplyShockwave(float k)
        {
            float rootScale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
            float eased = 1f - (1f - k) * (1f - k);
            float size = Radius * 2f * Mathf.Lerp(m_ShockwaveStart, 1f, eased) / rootScale;
            m_Shockwave.transform.localScale = new Vector3(size, size, 1f);
            Color c = _shockwaveColor;
            c.a *= 1f - k;
            m_Shockwave.color = c;
        }

        private float AftermathLifetime()
        {
            float life = m_Trail != null ? m_Trail.time : 0f;
            if (_profile.Landing == GrenadeLanding.Sink)
                return Mathf.Max(life, m_SinkDuration);

            if (m_Shockwave != null) life = Mathf.Max(life, m_ShockwaveDuration);
            if (m_Scorch != null) life = Mathf.Max(life, m_ScorchHoldAndFade.x + m_ScorchHoldAndFade.y);
            if (m_Debris != null) life = Mathf.Max(life, m_Debris.main.startLifetime.constantMax);
            return life;
        }

#endregion

        private void SetBodyColor(Color color)
        {
            if (m_BodyRenderer != null)
                m_BodyRenderer.color = color;
        }

        private bool HasEnemyUnder(Vector2 point, float radius)
        {
            OverlapQuery.Circle(point, radius, m_EnemyMask, s_Hits);
            foreach (Collider2D col in s_Hits)
            {
                if (col.CompareTag(Constants.GameConstants.TAG_Enemy)
                    && col.TryGetComponent(out Enemy.EnemyController enemy) && !enemy.IsDead)
                    return true;
            }
            return false;
        }
    }
}
