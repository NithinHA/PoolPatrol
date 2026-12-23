using System.Collections.Generic;
using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// Draws the "toy" look shared by the range ring and the aim previews: chunky rounded shapes with a
    /// navy outline, so they stay readable over bright water. Shapes are rebuilt into one mesh, which
    /// keeps each indicator to a single draw call. Edges are feathered, because the game runs without MSAA.
    ///
    /// Usage per redraw: <see cref="Clear"/>, add shapes (later ones draw on top), <see cref="Apply"/>.
    /// </summary>
    public class IndicatorMesh
    {
        private const float Feather = 0.03f;
        private const float MaxArcStep = 20f * Mathf.Deg2Rad;

        // Tiny corners look just as round with fewer points.
        private const float SmallRadius = 0.12f;
        private const float MaxArcStepSmall = 36f * Mathf.Deg2Rad;

        private readonly GameObject _gameObject;
        private readonly Mesh _mesh;
        private readonly bool _linear;

        private readonly List<Vector3> _vertices = new();
        private readonly List<Color> _colors = new();
        private readonly List<int> _triangles = new();
        private readonly List<Vector2> _rim = new();        // rounded shape: rim directions
        private readonly List<Vector2> _rimAnchor = new();  // rounded shape: corner each direction belongs to
        private readonly Vector2[] _pair = new Vector2[2];
        private readonly Vector2[] _single = new Vector2[1];

        public Transform Transform => _gameObject.transform;

        /// <param name="parent">Null draws in world space, unaffected by the weapon's own rotation.</param>
        public IndicatorMesh(string name, Transform parent, Material material, string sortingLayer, int sortingOrder)
        {
            _gameObject = new GameObject(name);
            _gameObject.transform.SetParent(parent, false);
            _mesh = new Mesh { name = name };
            _mesh.MarkDynamic();
            _gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;

            var renderer = _gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingLayerName = sortingLayer;
            renderer.sortingOrder = sortingOrder;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            _linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        }

        public void SetVisible(bool visible)
        {
            if (_gameObject != null)
                _gameObject.SetActive(visible);
        }

        public void Destroy()
        {
            if (_gameObject != null) Object.Destroy(_gameObject);
            if (_mesh != null) Object.Destroy(_mesh);
        }

        public void Clear()
        {
            _vertices.Clear();
            _colors.Clear();
            _triangles.Clear();
        }

        public void Apply()
        {
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles, 0);
        }

#region Shapes

        public void Disc(Vector2 center, float radius, Color color)
        {
            _single[0] = center;
            Rounded(_single, radius, color);
        }

        public void Capsule(Vector2 from, Vector2 to, float width, Color color)
        {
            if ((to - from).sqrMagnitude < 0.000001f)
            {
                Disc(from, width * 0.5f, color);
                return;
            }
            _pair[0] = from;
            _pair[1] = to;
            Rounded(_pair, width * 0.5f, color);
        }

        /// <summary>
        /// Fills a convex shape grown outward by <paramref name="radius"/>, which rounds its corners.
        /// Corners go counter-clockwise: one is a disc, two a capsule, three a rounded triangle.
        /// </summary>
        public void Rounded(IReadOnlyList<Vector2> corners, float radius, Color color)
        {
            color = ToVertexColor(color);
            float maxStep = radius < SmallRadius ? MaxArcStepSmall : MaxArcStep;
            _rim.Clear();
            _rimAnchor.Clear();
            int count = corners.Count;
            Vector2 middle = Vector2.zero;

            for (int i = 0; i < count; i++)
            {
                Vector2 corner = corners[i];
                middle += corner / count;

                float start = 0f;
                float sweep = Mathf.PI * 2f;
                if (count > 1)
                {
                    Vector2 before = corner - corners[(i + count - 1) % count];
                    Vector2 after = corners[(i + 1) % count] - corner;
                    // The outward normal of a counter-clockwise edge is the edge turned -90 degrees.
                    start = Mathf.Atan2(-before.x, before.y);
                    sweep = Mathf.Repeat(Mathf.Atan2(-after.x, after.y) - start, Mathf.PI * 2f);
                }

                int steps = Mathf.Max(1, Mathf.CeilToInt(sweep / maxStep));
                int last = count > 1 ? steps : steps - 1;   // a full circle must not repeat its first point
                for (int s = 0; s <= last; s++)
                {
                    _rim.Add(Polar(start + sweep * s / steps));
                    _rimAnchor.Add(corner);
                }
            }

            float inner = Mathf.Max(0f, radius - Feather * 0.5f);
            float outer = radius + Feather * 0.5f;
            Color clear = Transparent(color);

            int center = AddVertex(middle, color);
            int rimCount = _rim.Count;
            for (int i = 0; i < rimCount; i++)
            {
                AddVertex(_rimAnchor[i] + _rim[i] * inner, color);
                AddVertex(_rimAnchor[i] + _rim[i] * outer, clear);
            }
            for (int i = 0; i < rimCount; i++)
            {
                int a = center + 1 + i * 2;
                int b = center + 1 + (i + 1) % rimCount * 2;
                AddTriangle(center, a, b);
                AddQuad(a, a + 1, b + 1, b);
            }
        }

        /// <summary>A solid curved stroke with rounded ends. Angles are in radians, counter-clockwise.</summary>
        public void Arc(Vector2 center, float radius, float fromAngle, float toAngle, float width, Color color)
        {
            color = ToVertexColor(color);
            float half = width * 0.5f;
            ArcBand(center, radius, fromAngle, toAngle, half, color);
            HalfDisc(center + Polar(fromAngle) * radius, fromAngle + Mathf.PI, half, color);
            HalfDisc(center + Polar(toAngle) * radius, toAngle, half, color);
        }

        /// <summary>A solid circular stroke, with no visible seam.</summary>
        public void Ring(Vector2 center, float radius, float width, Color color)
        {
            ArcBand(center, radius, 0f, Mathf.PI * 2f, width * 0.5f, ToVertexColor(color));
        }

        private void ArcBand(Vector2 center, float radius, float fromAngle, float toAngle, float half, Color color)
        {
            int steps = ArcSteps(radius, toAngle - fromAngle);
            Color clear = Transparent(color);
            int first = _vertices.Count;

            for (int i = 0; i <= steps; i++)
            {
                Vector2 dir = Polar(Mathf.Lerp(fromAngle, toAngle, (float)i / steps));
                AddVertex(center + dir * (radius - half - Feather * 0.5f), clear);
                AddVertex(center + dir * (radius - half + Feather * 0.5f), color);
                AddVertex(center + dir * (radius + half - Feather * 0.5f), color);
                AddVertex(center + dir * (radius + half + Feather * 0.5f), clear);
            }
            for (int i = 0; i < steps; i++)
            {
                int a = first + i * 4;
                for (int band = 0; band < 3; band++)
                    AddQuad(a + band, a + band + 1, a + band + 5, a + band + 4);
            }
        }

        /// <summary>A flat ring slice that blends from an inner to an outer colour.</summary>
        public void Sector(Vector2 center, float innerRadius, float outerRadius, float fromAngle, float toAngle,
                           Color innerColor, Color outerColor)
        {
            innerColor = ToVertexColor(innerColor);
            outerColor = ToVertexColor(outerColor);
            int steps = ArcSteps(outerRadius, toAngle - fromAngle);
            int first = _vertices.Count;
            for (int i = 0; i <= steps; i++)
            {
                Vector2 dir = Polar(Mathf.Lerp(fromAngle, toAngle, (float)i / steps));
                AddVertex(center + dir * innerRadius, innerColor);
                AddVertex(center + dir * outerRadius, outerColor);
            }
            for (int i = 0; i < steps; i++)
            {
                int a = first + i * 2;
                AddQuad(a, a + 1, a + 3, a + 2);
            }
        }

#endregion

#region Outlined shapes

        public void OutlinedCapsule(Vector2 from, Vector2 to, float width, Color color, float outline, Color ink)
        {
            Capsule(from, to, width + outline * 2f, ink);
            Capsule(from, to, width, color);
        }

        /// <summary>Evenly spaced dashes along a line. <paramref name="offset"/> scrolls them forward.</summary>
        public void DashedLine(Vector2 from, Vector2 to, float width, float dash, float gap, float offset,
                               Color color, float outline, Color ink)
        {
            float length = Vector2.Distance(from, to);
            if (length < 0.001f)
                return;
            Vector2 dir = (to - from) / length;
            float period = dash + gap;
            for (float s = Mathf.Repeat(offset, period) - period; s < length; s += period)
            {
                float a = Mathf.Max(0f, s);
                float b = Mathf.Min(length, s + dash);
                if (b > a)
                    OutlinedCapsule(from + dir * a, from + dir * b, width, color, outline, ink);
            }
        }

        /// <summary>
        /// Evenly spaced dashes around a circle. The dash count is rounded to fit, so they always meet
        /// up; <paramref name="dashFraction"/> is how much of each step is dash.
        /// </summary>
        public void DashedCircle(Vector2 center, float radius, float width, float spacing, float dashFraction,
                                 float startAngle, Color color, float outline, Color ink)
        {
            int count = Mathf.Max(6, Mathf.RoundToInt(Mathf.PI * 2f * radius / Mathf.Max(0.05f, spacing)));
            float step = Mathf.PI * 2f / count;
            for (int i = 0; i < count; i++)
            {
                float a = startAngle + i * step;
                OutlinedCapsule(center + Polar(a) * radius, center + Polar(a + step * dashFraction) * radius,
                                width, color, outline, ink);
            }
        }

#endregion

        public static Vector2 Polar(float angle) => new(Mathf.Cos(angle), Mathf.Sin(angle));

        private void HalfDisc(Vector2 center, float edgeAngle, float radius, Color color)
        {
            Color clear = Transparent(color);
            const int steps = 9;
            int middle = AddVertex(center, color);
            for (int i = 0; i <= steps; i++)
            {
                Vector2 dir = Polar(edgeAngle + Mathf.PI * i / steps);
                AddVertex(center + dir * (radius - Feather * 0.5f), color);
                AddVertex(center + dir * (radius + Feather * 0.5f), clear);
            }
            for (int i = 0; i < steps; i++)
            {
                int a = middle + 1 + i * 2;
                AddTriangle(middle, a, a + 2);
                AddQuad(a, a + 1, a + 3, a + 2);
            }
        }

        private static int ArcSteps(float radius, float sweep) =>
            Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(sweep) * radius / 0.25f), 2, 128);

        private static Color Transparent(Color color) => new(color.r, color.g, color.b, 0f);

        /// <summary>
        /// Unlike a SpriteRenderer's colour, raw vertex colours are not converted for linear projects.
        /// Done once per shape, since the conversion is too slow to repeat for every vertex.
        /// </summary>
        private Color ToVertexColor(Color color) => _linear ? color.linear : color;

        private int AddVertex(Vector2 position, Color color)
        {
            _vertices.Add(position);
            _colors.Add(color);
            return _vertices.Count - 1;
        }

        private void AddTriangle(int a, int b, int c)
        {
            _triangles.Add(a);
            _triangles.Add(b);
            _triangles.Add(c);
        }

        private void AddQuad(int a, int b, int c, int d)
        {
            AddTriangle(a, b, c);
            AddTriangle(a, c, d);
        }
    }
}
