using UnityEngine;

namespace Ftue
{
    /// <summary>
    /// Something the FTUE overlay can point at: a HUD element, a world object (a duck, the player)
    /// or a fixed world point. Resolved to a screen rectangle every frame, so it tracks moving
    /// targets and the camera's group framing. A target whose object has been destroyed resolves to
    /// nothing, and the spotlight simply closes.
    /// </summary>
    public readonly struct FtueTarget
    {
        private enum Kind { None, Ui, WorldTransform, WorldPoint }

        private readonly Kind _kind;
        private readonly RectTransform _rect;
        private readonly Transform _transform;
        private readonly Vector3 _point;
        private readonly float _worldRadius;

        /// <summary>Padding (screen pixels at 1080p) added around the resolved rect.</summary>
        public readonly float Padding;

        /// <summary>Draw as a circle rather than a rounded rectangle.</summary>
        public readonly bool Circle;

        private FtueTarget(Kind kind, RectTransform rect, Transform transform, Vector3 point,
            float worldRadius, float padding, bool circle)
        {
            _kind = kind;
            _rect = rect;
            _transform = transform;
            _point = point;
            _worldRadius = worldRadius;
            Padding = padding;
            Circle = circle;
        }

        public bool IsSet => _kind != Kind.None;

        /// <summary>A HUD element. Its whole rect is highlighted.</summary>
        public static FtueTarget Ui(RectTransform rect, float padding = 14f, bool circle = false)
            => new(Kind.Ui, rect, null, default, 0f, padding, circle);

        /// <summary>A world object, highlighted as a circle of <paramref name="worldRadius"/>.</summary>
        public static FtueTarget World(Transform transform, float worldRadius = 0.9f, float padding = 0f)
            => new(Kind.WorldTransform, null, transform, default, worldRadius, padding, true);

        /// <summary>A fixed spot in the pool.</summary>
        public static FtueTarget Point(Vector3 worldPoint, float worldRadius = 0.9f, float padding = 0f)
            => new(Kind.WorldPoint, null, null, worldPoint, worldRadius, padding, true);

        /// <summary>The world position for world targets (null for UI or a destroyed object).</summary>
        public Vector3? WorldPosition => _kind switch
        {
            Kind.WorldTransform => _transform != null ? _transform.position : null,
            Kind.WorldPoint     => _point,
            _                   => null,
        };

        /// <summary>
        /// Resolves the target to a screen-space rect (pixels, origin bottom-left). False when the
        /// target is gone or there is no camera to project with.
        /// </summary>
        public bool TryGetScreenRect(Camera worldCamera, out Rect screenRect)
        {
            screenRect = default;
            switch (_kind)
            {
                case Kind.Ui:
                {
                    if (_rect == null || !_rect.gameObject.activeInHierarchy)
                        return false;

                    Canvas canvas = _rect.GetComponentInParent<Canvas>();
                    Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                        ? canvas.rootCanvas.worldCamera
                        : null;

                    var corners = new Vector3[4];
                    _rect.GetWorldCorners(corners);
                    Vector2 min = new(float.MaxValue, float.MaxValue);
                    Vector2 max = new(float.MinValue, float.MinValue);
                    foreach (Vector3 corner in corners)
                    {
                        Vector2 s = RectTransformUtility.WorldToScreenPoint(cam, corner);
                        min = Vector2.Min(min, s);
                        max = Vector2.Max(max, s);
                    }
                    screenRect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                    return true;
                }

                case Kind.WorldTransform:
                case Kind.WorldPoint:
                {
                    Vector3? world = WorldPosition;
                    if (world == null || worldCamera == null)
                        return false;

                    Vector2 centre = worldCamera.WorldToScreenPoint(world.Value);
                    Vector2 edge = worldCamera.WorldToScreenPoint(world.Value + Vector3.right * _worldRadius);
                    float radius = Mathf.Max(8f, Vector2.Distance(centre, edge));
                    screenRect = new Rect(centre.x - radius, centre.y - radius, radius * 2f, radius * 2f);
                    return true;
                }

                default:
                    return false;
            }
        }
    }
}
