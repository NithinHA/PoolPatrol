using System.Collections.Generic;
using CartoonFX;
using DG.Tweening;
using Enemy.Death;
using Player.Floatie;
using PTL.Framework;
using PTL.Framework.Services;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Utils;

namespace Player
{
    /// <summary>
    /// All the "you got hurt" juice, driven by <see cref="PlayerHealth"/>:
    ///
    /// On a hit (<see cref="PlayerHealth.OnDamaged"/>): a short hit-stop, camera shake, a red flash
    /// on the player's sprites, an impact burst at the contact point plus a water splash, a
    /// knockback away from the hit, the character squashing and the floatie tipping over, and a
    /// red vignette / chromatic aberration pulse on a private post-processing volume.
    ///
    /// While immune (<see cref="PlayerHealth.IsInvulnerable"/> — after a hit and during the Goddess
    /// shop's re-entry grace alike): the sprites blink, a bubble shield hugs the floatie, both
    /// blink faster in the last moments, and the bubble pops when immunity runs out.
    ///
    /// Attach to the player root, next to <see cref="DamageRevengeHandler"/>. Every reference is
    /// optional; a missing one just skips that effect.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerDamageFeedback : MonoBehaviour
    {
        public enum EffectAnchor
        {
            /// <summary>Where the hit landed (falls back to the player).</summary>
            ContactPoint,
            /// <summary>The player's centre.</summary>
            Player,
        }

        [System.Serializable]
        public class HitEffect
        {
            public GameObject Prefab;
            public EffectAnchor Anchor = EffectAnchor.ContactPoint;
            [Tooltip("World offset from the anchor.")]
            public Vector2 Offset;
            public float Scale = 1f;
            [Tooltip("If the prefab has an EnemyDeathFx (tintable, aimable burst), tint it with this " +
                     "colour and aim its spray away from the hit.")]
            public Color Tint = new(1f, 0.3f, 0.35f, 1f);
        }

        [Header("References")]
        [Tooltip("Tipped over on a hit; the immunity bubble follows it. Found in the scene when empty.")]
        [SerializeField] private FloatieController m_Floatie;
        [Tooltip("Squashed on a hit (the character body). Leave empty to skip.")]
        [SerializeField] private Transform m_CharacterVisual;
        [Tooltip("Every SpriteRenderer under these flashes on a hit and blinks while immune.")]
        [SerializeField] private Transform[] m_FlashRoots = System.Array.Empty<Transform>();
        [Tooltip("Also flash/blink the floatie's visuals (it lives outside the player prefab).")]
        [SerializeField] private bool m_FlashFloatie = true;
        [Tooltip("Sorting reference for the bubble and impact effects (drawn just above it). " +
                 "Usually the character head.")]
        [SerializeField] private SpriteRenderer m_SortingReference;

        [Header("Impact")]
        [SerializeField] private ShakeIntensity m_Shake = ShakeIntensity.PlayerDamage;
        [Tooltip("Bursts played on every hit. One instance of each is made up front and replayed.")]
        [SerializeField] private HitEffect[] m_HitEffects = System.Array.Empty<HitEffect>();
        [Tooltip("Push away from the hit, as a fraction of a normal shot's recoil. 0 = off.")]
        [Range(0f, 1.5f)] [SerializeField] private float m_Knockback = 0.75f;
        [Tooltip("Squash punch on the character body (fraction of its scale).")]
        [SerializeField] private float m_CharacterPunch = 0.3f;
        [SerializeField] private float m_CharacterPunchDuration = 0.35f;

        [Header("Hit Stop")]
        [Tooltip("Real-time seconds the game freezes on impact. 0 = off.")]
        [Range(0f, 0.25f)] [SerializeField] private float m_HitStopDuration = 0.08f;
        [Tooltip("Time scale during the hit-stop. 0 = full freeze.")]
        [Range(0f, 1f)] [SerializeField] private float m_HitStopTimeScale = 0.02f;

        [Header("Flash")]
        [SerializeField] private Color m_FlashColor = new(1f, 0.22f, 0.22f, 1f);
        [Tooltip("Real-time seconds the red flash takes to fade.")]
        [SerializeField] private float m_FlashDuration = 0.25f;

        [Header("Screen Effect")]
        [SerializeField] private bool m_ScreenEffect = true;
        [SerializeField] private Color m_VignetteColor = new(0.75f, 0.02f, 0.08f, 1f);
        [Range(0f, 1f)] [SerializeField] private float m_VignetteIntensity = 0.42f;
        [Tooltip("Chromatic aberration at the peak. Skipped on the Low graphics setting.")]
        [Range(0f, 1f)] [SerializeField] private float m_ChromaticIntensity = 0.6f;
        [Tooltip("Real-time seconds the screen pulse takes to fade.")]
        [SerializeField] private float m_ScreenEffectDuration = 0.5f;
        [Tooltip("Must beat the gameplay Global Volume's priority.")]
        [SerializeField] private float m_VolumePriority = 50f;

        [Header("Immunity — Blink")]
        [Tooltip("Blinks per second while immune.")]
        [SerializeField] private float m_BlinkFrequency = 8f;
        [Tooltip("Blinks per second in the last Warning Time seconds.")]
        [SerializeField] private float m_WarningBlinkFrequency = 16f;
        [Tooltip("Seconds before immunity ends when blinking speeds up.")]
        [SerializeField] private float m_WarningTime = 0.6f;
        [Range(0f, 1f)] [SerializeField] private float m_BlinkMinAlpha = 0.35f;

        [Header("Immunity — Bubble")]
        [Tooltip("Ring sprite drawn around the floatie while immune. Leave empty for no bubble.")]
        [SerializeField] private Sprite m_BubbleRing;
        [Tooltip("Part of the ring sprite to use, normalised (0..1) within its rect — for picking " +
                 "one bubble out of a sheet. (0, 0, 1, 1) uses the whole sprite.")]
        [SerializeField] private Rect m_BubbleRingRegion = new(0f, 0f, 1f, 1f);
        [Tooltip("Soft fill inside the ring. Optional.")]
        [SerializeField] private Sprite m_BubbleFill;
        [SerializeField] private Color m_BubbleColor = new(1f, 1f, 1f, 0.85f);
        [Range(0f, 1f)] [SerializeField] private float m_BubbleFillAlpha = 0.18f;
        [Tooltip("Bubble diameter in world units.")]
        [SerializeField] private float m_BubbleDiameter = 2.4f;
        [Tooltip("Breathing pulse, as a fraction of the size.")]
        [SerializeField] private float m_BubblePulse = 0.05f;
        [SerializeField] private float m_BubblePulseSpeed = 4f;
        [SerializeField] private float m_BubbleAppearDuration = 0.25f;
        [SerializeField] private float m_BubblePopDuration = 0.18f;
        [Tooltip("Burst played where the bubble pops. Optional.")]
        [SerializeField] private GameObject m_BubblePopEffect;
        [SerializeField] private float m_BubblePopEffectScale = 0.6f;

        private PlayerController _player;
        private PlayerHealth _health;
        private IPauseService _pause;

        // Sprite tint (flash + blink) — base colours are captured when an effect starts and
        // restored when it ends, so other code's colours survive.
        private readonly List<SpriteRenderer> _tinted = new();
        private readonly List<Color> _tintedBase = new();
        private bool _tintActive;
        private float _flashTimer;

        // Hit-stop
        private float _hitStopTimer;

        // Screen pulse
        private Volume _volume;
        private VolumeProfile _profile;
        private ChromaticAberration _chromatic;
        private float _screenTimer;

        // Effects (one instance each, replayed)
        private GameObject[] _hitEffects = System.Array.Empty<GameObject>();
        private GameObject _bubblePop;

        // Bubble
        private Transform _bubble;
        private SpriteRenderer _bubbleRingRenderer;
        private SpriteRenderer _bubbleFillRenderer;
        private Sprite _bubbleRegionSprite;
        private float _bubbleAge;
        private float _bubblePopTimer = -1f;
        private bool _wasImmune;

        private Tween _characterPunch;
        private Vector3 _characterBaseScale;

#region Unity callbacks

        private void Awake()
        {
            _player = GetComponent<PlayerController>();
            _health = _player.PlayerHealth;
            if (m_CharacterVisual != null)
                _characterBaseScale = m_CharacterVisual.localScale;
        }

        private void Start()
        {
            _pause = ServiceLocator.GetPauseService();

            if (m_Floatie == null)
                m_Floatie = FindFirstObjectByType<FloatieController>();

            if (m_FlashFloatie && m_Floatie != null && m_Floatie.Visual != null)
            {
                var roots = new Transform[m_FlashRoots.Length + 1];
                m_FlashRoots.CopyTo(roots, 0);
                roots[^1] = m_Floatie.Visual;
                m_FlashRoots = roots;
            }

            if (_health != null)
                _health.OnDamaged += OnDamaged;
            else
                Debug.LogError("[PlayerDamageFeedback] PlayerController has no PlayerHealth.");

            _hitEffects = new GameObject[m_HitEffects.Length];
            for (int i = 0; i < m_HitEffects.Length; i++)
                if (m_HitEffects[i] != null)
                    _hitEffects[i] = PrepareEffect(m_HitEffects[i].Prefab, m_HitEffects[i].Scale);
            _bubblePop = PrepareEffect(m_BubblePopEffect, m_BubblePopEffectScale);

            if (m_ScreenEffect)
                CreateVolume();

            CreateBubble();
        }

        private void OnDisable()
        {
            // Never leave the game frozen or the sprites tinted.
            if (_hitStopTimer > 0f)
            {
                _hitStopTimer = 0f;
                if (_pause != null) _pause.GameplayTimeScale = 1f;
            }

            RestoreTint();
            SetScreenWeight(0f);
            if (_bubble != null) _bubble.gameObject.SetActive(false);
            _wasImmune = false;
        }

        private void OnDestroy()
        {
            if (_health != null)
                _health.OnDamaged -= OnDamaged;

            _characterPunch?.Kill();

            if (_profile != null) Destroy(_profile);
            if (_bubbleRegionSprite != null) Destroy(_bubbleRegionSprite);
            if (_volume != null) Destroy(_volume.gameObject);
            foreach (GameObject fx in _hitEffects)
                if (fx != null) Destroy(fx);
            if (_bubblePop != null) Destroy(_bubblePop);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            TickHitStop(dt);
            TickScreen(dt);
        }

        private void LateUpdate()
        {
            // Tint runs in LateUpdate so it wins over anything that set a colour this frame.
            // The bubble is parented to the floatie, so it needs no positioning here.
            TickTint(Time.unscaledDeltaTime);
            TickBubble();
        }

#endregion

#region Hit

        private void OnDamaged()
        {
            Vector2 playerPos = transform.position;
            Vector2? source = _health.LastHitSource;

            Vector2 away = source.HasValue ? playerPos - source.Value : Vector2.zero;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : Random.insideUnitCircle.normalized;

            // Hit-stop first, so every other effect lands on the frozen frame.
            if (m_HitStopDuration > 0f && _pause != null)
            {
                _pause.GameplayTimeScale = m_HitStopTimeScale;
                _hitStopTimer = m_HitStopDuration;
            }

            CameraShaker.Instance?.Shake(m_Shake);

            Vector2 contact = source ?? playerPos;
            for (int i = 0; i < _hitEffects.Length; i++)
            {
                GameObject fx = _hitEffects[i];
                if (fx == null)
                    continue;

                HitEffect config = m_HitEffects[i];
                Vector2 at = (config.Anchor == EffectAnchor.ContactPoint ? contact : playerPos) + config.Offset;
                if (fx.TryGetComponent(out EnemyDeathFx tintable))
                    tintable.Configure(config.Tint, away);
                PlayEffect(fx, at);
            }

            if (m_Knockback > 0f && source.HasValue && _player.ImpulseMover != null)
                _player.ImpulseMover.ApplyImpulse(away * m_Knockback);

            if (m_Floatie != null)
                m_Floatie.PlayHitReaction(away);

            PunchCharacter(away);

            _flashTimer = m_FlashDuration;
            BeginTint();

            _screenTimer = m_ScreenEffectDuration;
        }

        private void TickHitStop(float dt)
        {
            if (_hitStopTimer <= 0f)
                return;

            _hitStopTimer -= dt;
            if (_hitStopTimer <= 0f && _pause != null)
                _pause.GameplayTimeScale = 1f;
        }

        private void PunchCharacter(Vector2 away)
        {
            if (m_CharacterVisual == null || m_CharacterPunch <= 0f)
                return;

            _characterPunch?.Kill();
            m_CharacterVisual.localScale = _characterBaseScale;

            // Squash along the hit, stretch across it; signs follow the base scale so a mirrored
            // sprite squashes the same way.
            bool horizontal = Mathf.Abs(away.x) >= Mathf.Abs(away.y);
            Vector3 punch = horizontal
                ? new Vector3(-_characterBaseScale.x, _characterBaseScale.y * 0.6f, 0f)
                : new Vector3(_characterBaseScale.x * 0.6f, -_characterBaseScale.y, 0f);

            _characterPunch = m_CharacterVisual
                .DOPunchScale(punch * m_CharacterPunch, m_CharacterPunchDuration, 6, 0.6f)
                .SetUpdate(true)
                .OnKill(() => { if (m_CharacterVisual != null) m_CharacterVisual.localScale = _characterBaseScale; });
        }

#endregion

#region Sprite tint (flash + immunity blink)

        private void BeginTint()
        {
            if (_tintActive)
                return;

            _tinted.Clear();
            _tintedBase.Clear();
            foreach (Transform root in m_FlashRoots)
            {
                if (root == null) continue;
                foreach (SpriteRenderer sr in root.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (_tinted.Contains(sr) || sr == _bubbleRingRenderer || sr == _bubbleFillRenderer)
                        continue;
                    _tinted.Add(sr);
                    _tintedBase.Add(sr.color);
                }
            }

            _tintActive = _tinted.Count > 0;
        }

        private void TickTint(float dt)
        {
            if (_flashTimer > 0f)
                _flashTimer = Mathf.Max(0f, _flashTimer - dt);

            bool immune = _health != null && _health.IsInvulnerable;
            if (immune && !_tintActive)
                BeginTint();

            if (!_tintActive)
                return;

            if (_flashTimer <= 0f && !immune)
            {
                RestoreTint();
                return;
            }

            // Flash: lerp the multiply colour from the flash colour back to white.
            float flash = m_FlashDuration > 0f ? _flashTimer / m_FlashDuration : 0f;
            Color tint = Color.Lerp(Color.white, m_FlashColor, flash * flash);

            // Blink: alpha square wave, faster near the end. Held solid during the flash so the
            // hit reads clearly.
            if (immune && _flashTimer <= 0f)
                tint.a = BlinkOn() ? 1f : m_BlinkMinAlpha;

            for (int i = 0; i < _tinted.Count; i++)
                if (_tinted[i] != null)
                    _tinted[i].color = _tintedBase[i] * tint;
        }

        private bool BlinkOn()
        {
            float remaining = _health.ImmunityRemaining;
            float frequency = remaining <= m_WarningTime ? m_WarningBlinkFrequency : m_BlinkFrequency;
            return Mathf.Repeat(Time.time * frequency, 1f) < 0.5f;
        }

        private void RestoreTint()
        {
            if (!_tintActive)
                return;

            for (int i = 0; i < _tinted.Count; i++)
                if (_tinted[i] != null)
                    _tinted[i].color = _tintedBase[i];

            _tinted.Clear();
            _tintedBase.Clear();
            _tintActive = false;
        }

#endregion

#region Screen effect

        private void CreateVolume()
        {
            var go = new GameObject("PlayerDamageVolume");
            go.transform.SetParent(transform, false);

            // Match the gameplay volume's layer so the camera's volume mask picks this one up too.
            Volume reference = FindFirstObjectByType<Volume>();
            if (reference != null)
                go.layer = reference.gameObject.layer;

            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "PlayerDamageProfile (runtime)";

            Vignette vignette = _profile.Add<Vignette>();
            vignette.color.Override(m_VignetteColor);
            vignette.intensity.Override(m_VignetteIntensity);
            vignette.smoothness.Override(0.5f);

            // Chromatic aberration costs an extra texture fetch per pixel while it runs; skip it on
            // the Low graphics tier (the only tier with the cheap water shaders).
            bool lowQuality = PoolEnvironment.Instance != null && PoolEnvironment.Instance.Profile.CheapWaterShaders;
            if (m_ChromaticIntensity > 0f && !lowQuality)
            {
                _chromatic = _profile.Add<ChromaticAberration>();
                _chromatic.intensity.Override(m_ChromaticIntensity);
            }

            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = m_VolumePriority;
            _volume.sharedProfile = _profile;
            SetScreenWeight(0f);
        }

        private void TickScreen(float dt)
        {
            if (_volume == null || _screenTimer <= 0f)
                return;

            _screenTimer = Mathf.Max(0f, _screenTimer - dt);
            float t = m_ScreenEffectDuration > 0f ? _screenTimer / m_ScreenEffectDuration : 0f;
            SetScreenWeight(t * t);
        }

        private void SetScreenWeight(float weight)
        {
            if (_volume == null)
                return;

            _volume.weight = weight;
            // A zero-weight volume is skipped anyway; disabling it keeps it out of the blend list.
            _volume.enabled = weight > 0f;
        }

#endregion

#region Bursts

        /// <summary>
        /// Instantiates one inactive copy of <paramref name="prefab"/> to replay on every hit.
        /// Cartoon FX effects destroy themselves when done by default; they are switched to
        /// disable instead, and their own camera shake is turned off (CameraShaker owns shake).
        /// </summary>
        private GameObject PrepareEffect(GameObject prefab, float scale)
        {
            if (prefab == null)
                return null;

            GameObject go = Instantiate(prefab);
            go.name = prefab.name + " (PlayerDamageFeedback)";
            go.SetActive(false);
            go.transform.localScale = prefab.transform.localScale * scale;

            foreach (CFXR_Effect effect in go.GetComponentsInChildren<CFXR_Effect>(true))
            {
                effect.clearBehavior = CFXR_Effect.ClearBehavior.Disable;
                if (effect.cameraShake != null)
                    effect.cameraShake.enabled = false;
            }

            if (m_SortingReference != null)
            {
                foreach (ParticleSystemRenderer psr in go.GetComponentsInChildren<ParticleSystemRenderer>(true))
                {
                    psr.sortingLayerID = m_SortingReference.sortingLayerID;
                    // Keep the effect's own layering between its parts, just lifted above the player.
                    psr.sortingOrder = m_SortingReference.sortingOrder + 5 + psr.sortingOrder;
                }
            }

            return go;
        }

        private static void PlayEffect(GameObject effect, Vector2 position)
        {
            if (effect == null)
                return;

            effect.SetActive(false);
            Vector3 p = effect.transform.position;
            effect.transform.position = new Vector3(position.x, position.y, p.z);
            effect.SetActive(true);

            // Play-on-awake covers most effects; restart explicitly in case one was left mid-play.
            if (effect.TryGetComponent(out ParticleSystem ps))
            {
                ps.Clear(true);
                ps.Play(true);
            }
        }

#endregion

#region Immunity bubble

        private void CreateBubble()
        {
            if (m_BubbleRing == null)
                return;

            Transform parent = m_Floatie != null ? m_Floatie.transform : transform;
            _bubble = new GameObject("ImmunityBubble").transform;
            _bubble.SetParent(parent, false);

            Material material = m_SortingReference != null ? m_SortingReference.sharedMaterial : null;

            if (m_BubbleFill != null)
                _bubbleFillRenderer = CreateBubbleLayer("Fill", m_BubbleFill, material, 1);
            _bubbleRingRenderer = CreateBubbleLayer("Ring", RegionOf(m_BubbleRing, m_BubbleRingRegion), material, 2);

            _bubble.gameObject.SetActive(false);
        }

        private Sprite RegionOf(Sprite sprite, Rect region)
        {
            if (region == new Rect(0f, 0f, 1f, 1f))
                return sprite;

            Rect r = sprite.rect;
            var pixels = new Rect(
                r.x + region.x * r.width, r.y + region.y * r.height,
                region.width * r.width, region.height * r.height);
            _bubbleRegionSprite = Sprite.Create(sprite.texture, pixels, new Vector2(0.5f, 0.5f), sprite.pixelsPerUnit);
            _bubbleRegionSprite.name = sprite.name + " (region)";
            return _bubbleRegionSprite;
        }

        private SpriteRenderer CreateBubbleLayer(string layerName, Sprite sprite, Material material, int orderOffset)
        {
            var go = new GameObject(layerName);
            go.transform.SetParent(_bubble, false);

            // Normalise the sprite to a 1-unit diameter so the bubble root's scale is the diameter.
            float size = Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);
            if (size > 0.0001f)
                go.transform.localScale = Vector3.one / size;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            if (material != null) sr.sharedMaterial = material;
            if (m_SortingReference != null)
            {
                sr.sortingLayerID = m_SortingReference.sortingLayerID;
                sr.sortingOrder = m_SortingReference.sortingOrder + orderOffset;
            }
            return sr;
        }

        private void TickBubble()
        {
            if (_bubble == null || _health == null)
                return;

            bool immune = _health.IsInvulnerable && _health.IsPlayerAlive;

            if (immune && !_wasImmune)
            {
                _bubbleAge = 0f;
                _bubblePopTimer = -1f;
                _bubble.gameObject.SetActive(true);
            }
            else if (!immune && _wasImmune)
            {
                _bubblePopTimer = m_BubblePopDuration;
                if (_health.IsPlayerAlive)
                    PlayEffect(_bubblePop, _bubble.position);
            }
            _wasImmune = immune;

            if (immune)
            {
                _bubbleAge += Time.deltaTime;

                float appear = m_BubbleAppearDuration > 0f ? Mathf.Clamp01(_bubbleAge / m_BubbleAppearDuration) : 1f;
                float pulse = 1f + Mathf.Sin(Time.time * m_BubblePulseSpeed * Mathf.PI * 2f) * m_BubblePulse;
                SetBubble(m_BubbleDiameter * EaseOutBack(appear) * pulse, BubbleAlpha(appear));
            }
            else if (_bubblePopTimer >= 0f)
            {
                // Pop: swell and fade out.
                _bubblePopTimer -= Time.deltaTime;
                float t = 1f - Mathf.Clamp01(_bubblePopTimer / Mathf.Max(0.0001f, m_BubblePopDuration));
                SetBubble(m_BubbleDiameter * (1f + 0.35f * t), 1f - t);
                if (_bubblePopTimer <= 0f)
                {
                    _bubblePopTimer = -1f;
                    _bubble.gameObject.SetActive(false);
                }
            }
        }

        private float BubbleAlpha(float appear)
        {
            // Flicker in the warning window, in step with the sprite blink.
            if (_health.ImmunityRemaining <= m_WarningTime)
                return BlinkOn() ? 1f : 0.3f;
            return appear;
        }

        private void SetBubble(float diameter, float alpha)
        {
            // Diameter is in world units; undo the parent's scale (the floatie may be scaled).
            Transform parent = _bubble.parent;
            float parentScale = parent != null ? Mathf.Max(0.0001f, Mathf.Abs(parent.lossyScale.x)) : 1f;
            _bubble.localScale = Vector3.one * (Mathf.Max(0f, diameter) / parentScale);

            Color ring = m_BubbleColor;
            ring.a *= alpha;
            _bubbleRingRenderer.color = ring;

            if (_bubbleFillRenderer != null)
            {
                Color fill = m_BubbleColor;
                fill.a = m_BubbleFillAlpha * alpha;
                _bubbleFillRenderer.color = fill;
            }
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

#endregion
    }
}
