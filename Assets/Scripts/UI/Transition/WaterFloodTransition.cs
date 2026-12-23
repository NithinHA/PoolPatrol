using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Transition
{
    /// <summary>
    /// Shader-driven water transition. Covering floods the screen from both side edges behind a white
    /// foam front, leaving a blue gradient with drifting foam and faint caustics; revealing opens a
    /// radial wipe that takes the water away.
    ///
    /// All the shaping lives in PoolPatrol/WaterFlood, so this only has to drive four float properties
    /// and keep the shader told about the aspect ratio. The water is drawn into a small render texture
    /// that the RawImage stretches over the screen; shading it at a phone's native resolution is what
    /// used to drop the frame rate. Everything runs on unscaled time so a paused or
    /// mid-load game cannot stall the transition.
    /// </summary>
    public class WaterFloodTransition : ScreenTransitionEffect
    {
        private static readonly int FloodId = Shader.PropertyToID("_Flood");
        private static readonly int WipeId = Shader.PropertyToID("_Wipe");
        private static readonly int FoamId = Shader.PropertyToID("_FoamAmount");
        private static readonly int CenterId = Shader.PropertyToID("_Center");
        private static readonly int AspectId = Shader.PropertyToID("_Aspect");
        private static readonly int NoiseTexId = Shader.PropertyToID("_NoiseTex");

        private const int NoiseSize = 128;

        [Tooltip("The object toggled on/off for the whole effect (usually this GameObject).")]
        [SerializeField] private GameObject m_Root;
        [Tooltip("Full-screen graphic carrying the WaterFlood material.")]
        [SerializeField] private RawImage m_Surface;

        [Header("Performance")]
        [Tooltip("The water is rendered with its shorter side at most this many pixels, then upscaled. " +
                 "Lower is faster and softer.")]
        [SerializeField] private int m_MaxShortSide = 480;

        [Header("Timing")]
        [SerializeField] private float m_CoverDuration = 0.7f;
        [SerializeField] private float m_RevealDuration = 0.75f;
        [Tooltip("How long the surface foam takes to dissipate once the screen is covered.")]
        [SerializeField] private float m_FoamSettleDuration = 0.45f;
        [Tooltip("Flood easing. Ease out reads as water thrown in hard that then spreads and settles.")]
        [SerializeField] private Ease m_CoverEase = Ease.OutSine;
        [SerializeField] private Ease m_RevealEase = Ease.InOutSine;

        private Material _material;
        private Texture2D _noise;
        private RenderTexture _target;
        private Sequence _sequence;
        private Vector2 _wipeCenter = new Vector2(0.5f, 0.5f);

        private void Awake() => EnsureInitialized();

        // After DOTween's Update, so the frame shows this frame's values.
        private void LateUpdate() => RenderWater();

        private void OnDisable() => ReleaseTarget();

        private void OnDestroy()
        {
            _sequence?.Kill();
            ReleaseTarget();
            if (_material != null) Destroy(_material);
            if (_noise != null) Destroy(_noise);
        }

        /// <summary>Draws one throwaway frame so the driver compiles the shader now, not mid-cover.</summary>
        public override void Prewarm()
        {
            EnsureInitialized();
            RenderTexture throwaway = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGB32);
            Draw(throwaway);
            RenderTexture.ReleaseTemporary(throwaway);
        }

        public override void Cover(Vector2 screenOrigin, Action onComplete)
        {
            Begin();

            // The reveal opens from wherever the cover was triggered, so the whole transition reads as
            // one gesture centred on the button the player actually pressed.
            _wipeCenter = new Vector2(
                Mathf.Clamp01(screenOrigin.x / Mathf.Max(Screen.width, 1)),
                Mathf.Clamp01(screenOrigin.y / Mathf.Max(Screen.height, 1)));

            _material.SetFloat(FloodId, 0f);
            _material.SetFloat(WipeId, 0f);
            _material.SetFloat(FoamId, 1f);

            _sequence = DOTween.Sequence().SetUpdate(true);
            _sequence.Append(_material.DOFloat(1f, FloodId, m_CoverDuration).SetEase(m_CoverEase));
            _sequence.AppendCallback(() => onComplete?.Invoke());
            // Patches linger a moment, then erode away while the next scene loads behind the water.
            _sequence.Append(_material.DOFloat(0f, FoamId, m_FoamSettleDuration).SetEase(Ease.InQuad));

            RenderWater();
        }

        public override void Reveal(Action onComplete = null)
        {
            Begin();

            _material.SetFloat(FloodId, 1f);
            _material.SetFloat(WipeId, 0f);
            _material.SetVector(CenterId, new Vector4(_wipeCenter.x, _wipeCenter.y, 0f, 0f));

            _sequence = DOTween.Sequence().SetUpdate(true);
            _sequence.Append(_material.DOFloat(0f, FoamId, 0.2f));
            _sequence.Join(_material.DOFloat(1f, WipeId, m_RevealDuration).SetEase(m_RevealEase));
            _sequence.OnComplete(() =>
            {
                if (m_Root != null) m_Root.SetActive(false);
                onComplete?.Invoke();
            });

            RenderWater();
        }

        /// <summary>Shows the overlay and re-syncs the aspect, which can change between transitions.</summary>
        private void Begin()
        {
            _sequence?.Kill();
            EnsureInitialized();
            if (m_Root != null) m_Root.SetActive(true);
            _material.SetFloat(AspectId, Screen.width / (float)Mathf.Max(Screen.height, 1));
            EnsureTarget();
        }

        // The object starts inactive, so Prewarm can get here before Awake does.
        private void EnsureInitialized()
        {
            if (_material != null) return;

            // Instance the material so tweening never writes back into the shared asset.
            _material = new Material(m_Surface.material);
            _noise = BuildNoise();
            _material.SetTexture(NoiseTexId, _noise);
            // The surface only shows the finished texture, with the plain UI shader.
            m_Surface.material = null;
        }

        private void EnsureTarget()
        {
            int shortSide = Mathf.Max(1, Mathf.Min(Screen.width, Screen.height));
            float scale = Mathf.Min(1f, m_MaxShortSide / (float)shortSide);
            int width = Mathf.Max(1, Mathf.RoundToInt(Screen.width * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(Screen.height * scale));
            if (_target != null && _target.width == width && _target.height == height) return;

            ReleaseTarget();
            _target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            _target.filterMode = FilterMode.Bilinear;
            _target.wrapMode = TextureWrapMode.Clamp;
            m_Surface.texture = _target;
        }

        private void ReleaseTarget()
        {
            if (_target == null) return;
            if (m_Surface != null) m_Surface.texture = null;
            RenderTexture.ReleaseTemporary(_target);
            _target = null;
        }

        private void RenderWater()
        {
            if (_target != null) Draw(_target);
        }

        private void Draw(RenderTexture target)
        {
            RenderTexture previous = RenderTexture.active;
            target.DiscardContents();   // fully overwritten, so tiled GPUs needn't load it back
            Graphics.Blit(null, target, _material);
            RenderTexture.active = previous;
        }

        /// <summary>
        /// The random lattice the shader interpolates. Each texel holds the four corners of one noise
        /// cell (R, G = lower left, lower right; B, A = the two above). Tiles.
        /// </summary>
        private static Texture2D BuildNoise()
        {
            var lattice = new byte[NoiseSize * NoiseSize];
            for (int y = 0; y < NoiseSize; y++)
                for (int x = 0; x < NoiseSize; x++)
                    lattice[y * NoiseSize + x] = (byte)(Hash(x, y) * 255f + 0.5f);

            var pixels = new Color32[NoiseSize * NoiseSize];
            for (int y = 0; y < NoiseSize; y++)
            {
                int row = y * NoiseSize;
                int above = (y + 1) % NoiseSize * NoiseSize;
                for (int x = 0; x < NoiseSize; x++)
                {
                    int right = (x + 1) % NoiseSize;
                    pixels[row + x] = new Color32(
                        lattice[row + x], lattice[row + right], lattice[above + x], lattice[above + right]);
                }
            }

            var texture = new Texture2D(NoiseSize, NoiseSize, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                name = "WaterFloodNoise",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.DontSave,
            };
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }

        private static float Hash(float x, float y)
        {
            x = Mathf.Repeat(x * 123.34f, 1f);
            y = Mathf.Repeat(y * 456.21f, 1f);
            float d = x * (x + 45.32f) + y * (y + 45.32f);
            return Mathf.Repeat((x + d) * (y + d), 1f);
        }
    }
}
