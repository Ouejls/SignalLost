using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level4Eva
{
    /// <summary>A thick handset projected from 3D around a fixed pivot; shared by guidance and introduction.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class EvaPhoneGraphic : MaskableGraphic
    {
        public Vector2 tilt;
        public float spin;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Draw(vh, rectTransform.rect.center, rectTransform.rect.width * .40f, tilt, spin, color, false);
        }

        // +y is the far edge, +x is the right edge, +z points out of the screen.
        // Positive input means that edge tilts DOWN, away from the viewer.
        public static Quaternion PhysicalPose(Vector2 tilt, float spin) =>
            Quaternion.Euler(-Mathf.Clamp(tilt.y, -40, 40), Mathf.Clamp(tilt.x, -40, 40), 0) *
            Quaternion.AngleAxis(-spin, Vector3.forward);

        public static Vector2 Project(Vector3 point, Vector2 center, float halfWidth, Vector2 tilt, float spin)
        {
            // Neutral input must project to an upright rectangle. Any fixed view
            // rotation would make a calibrated phone appear tilted before input.
            var p = PhysicalPose(tilt, spin) * point;
            return center + new Vector2(p.x, p.y) * (halfWidth * 5f / (5f - p.z));
        }

        public static void Draw(VertexHelper vh, Vector2 center, float halfWidth, Vector2 tilt, float spin, Color tint, bool ghost)
        {
            Vector2 P(float x, float y, float z) => Project(new Vector3(x, y, z), center, halfWidth, tilt, spin);
            var a = P(-1, -.49f, .055f); var b = P(-1, .49f, .055f);
            var c = P(1, .49f, .055f); var d = P(1, -.49f, .055f);
            var back = new[] { P(-1, -.49f, -.055f), P(-1, .49f, -.055f), P(1, .49f, -.055f), P(1, -.49f, -.055f) };
            var front = new[] { a, b, c, d };
            var opacity = tint.a;
            for (var i = 0; i < 4; i++)
            {
                var j = (i + 1) % 4;
                Quad(vh, back[i], back[j], front[j], front[i], new Color(tint.r * .38f, tint.g * .48f, tint.b * .52f, opacity));
            }
            Quad(vh, a, b, c, d, tint);
            var glass = ghost ? new Color(tint.r, tint.g, tint.b, opacity * .45f) : new Color(.025f, .10f, .13f, opacity);
            Quad(vh, P(-.88f, -.39f, .058f), P(-.88f, .39f, .058f), P(.91f, .39f, .058f), P(.91f, -.39f, .058f), glass);
            var detail = ghost ? new Color(tint.r, tint.g, tint.b, .75f) : new Color(.03f, .10f, .12f, opacity);
            Line(vh, P(-.95f, -.13f, .06f), P(-.95f, .13f, .06f), 3, detail);
            Line(vh, P(.82f, -.14f, .06f), P(.82f, .14f, .06f), 3, ghost ? detail : tint);
            // The same model and screen details are used for the translucent target.
            var ink = ghost ? detail : new Color(.40f, .85f, .94f, opacity * .75f);
            Line(vh, P(-.18f, 0, .06f), P(.18f, 0, .06f), 2, ink);
            Line(vh, P(0, -.16f, .06f), P(0, .16f, .06f), 2, ink);
            var edge = new Color(tint.r, tint.g, tint.b, ghost ? .75f : opacity);
            for (var i = 0; i < 4; i++) Line(vh, front[i], front[(i + 1) % 4], ghost ? 3.5f : 2, edge);
        }

        private static void Line(VertexHelper vh, Vector2 a, Vector2 b, float width, Color color)
        {
            var n = new Vector2(-(b - a).y, (b - a).x).normalized * width * .5f;
            Quad(vh, a - n, a + n, b + n, b - n, color);
        }
        private static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            var i = vh.currentVertCount;
            vh.AddVert(a, color, Vector2.zero); vh.AddVert(b, color, Vector2.zero);
            vh.AddVert(c, color, Vector2.zero); vh.AddVert(d, color, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
