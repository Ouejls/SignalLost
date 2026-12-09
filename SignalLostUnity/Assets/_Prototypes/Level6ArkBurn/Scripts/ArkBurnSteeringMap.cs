using SignalLost.Core.UI;
using UnityEngine;
using UnityEngine.UI;
using static SignalLost.Core.UI.ExhibitLanguage;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    /// <summary>Screen-relative yaw and pitch. Velocity and target bearing are independent while coasting or braking.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ArkBurnSteeringMap : MaskableGraphic
    {
        private static readonly Color32 Panel = new(12, 24, 32, 237);
        private static readonly Color32 Grid = new(65, 94, 105, 210);
        private static readonly Color32 Hull = new(212, 233, 234, 255);
        private const float StillSpeed = .15f;
        private Text title, turnLabel, turnValue, targetLabel, targetValue;
        private Vector2 velocity, bearing;
        private bool inWindow;

        public static ArkBurnSteeringMap Create(RectTransform parent)
        {
            var panel = CoreHud.Region(parent, "SteeringMap", new Vector2(.024f, .18f), new Vector2(.202f, .477f));
            var map = panel.gameObject.AddComponent<ArkBurnSteeringMap>();
            map.raycastTarget = false;
            map.title = Caption(panel, "Title", 25, Hull, .075f, .795f, .94f, .976f);
            map.title.fontStyle = FontStyle.Bold;
            map.turnLabel = Caption(panel, "TurnLabel", 21, CoreHud.Cyan, .137f, .137f, .52f, .255f);
            map.turnValue = Caption(panel, "TurnValue", 22, Hull, .51f, .137f, .93f, .255f);
            map.targetLabel = Caption(panel, "TargetLabel", 21, CoreHud.Amber, .137f, .024f, .52f, .142f);
            map.targetValue = Caption(panel, "TargetValue", 22, Hull, .51f, .024f, .93f, .142f);
            map.turnValue.alignment = map.targetValue.alignment = TextAnchor.MiddleRight;
            panel.gameObject.SetActive(false);
            return map;
        }

        private static Text Caption(RectTransform parent, string name, int size, Color tint,
            float left, float bottom, float right, float top)
        {
            var label = CoreHud.Label(parent, name, size, tint, new Vector2(left, bottom), new Vector2(right, top));
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            return label;
        }

        public void Present(Vector2 angularVelocity, Vector2 headingError, float tolerance)
        {
            var aligned = headingError.magnitude <= tolerance;
            if (velocity != angularVelocity || bearing != headingError || inWindow != aligned)
            {
                velocity = angularVelocity;
                bearing = headingError;
                inWindow = aligned;
                SetVerticesDirty();
            }
            title.text = Local("转向示意");
            turnLabel.text = Local("当前转动");
            targetLabel.text = Local("目标方向");
            turnValue.text = velocity.magnitude < StillSpeed ? Local("静止") : Direction(velocity);
            targetValue.text = aligned ? Local("已入窗") : Direction(bearing);
        }

        private static string Direction(Vector2 v)
        {
            int octant = Mathf.RoundToInt(Mathf.Atan2(v.y, v.x) / (Mathf.PI / 4f));
            return ((octant + 8) % 8) switch
            {
                0 => Local("向右"), 1 => Local("右上"), 2 => Local("向上"), 3 => Local("左上"),
                4 => Local("向左"), 5 => Local("左下"), 6 => Local("向下"), _ => Local("右下")
            };
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = GetPixelAdjustedRect();
            if (r.width <= 0 || r.height <= 0) return;
            Vector2 At(float x, float y) => new(r.xMin + r.width * x, r.yMin + r.height * y);
            Quad(mesh, At(0, 0), At(0, 1), At(1, 1), At(1, 0), Panel);
            Line(mesh, At(.07f, .79f), At(.93f, .79f), 1.6f, Grid);
            Line(mesh, At(.07f, .27f), At(.93f, .27f), 1.6f, Grid);

            var center = At(.50f, .53f);
            float radius = Mathf.Min(r.width * .39f, r.height * .232f);
            Line(mesh, center - Vector2.right * radius, center + Vector2.right * radius, 1.3f, Grid);
            Line(mesh, center - Vector2.up * radius, center + Vector2.up * radius, 1.3f, Grid);
            for (int i = -2; i <= 2; i++)
            {
                if (i == 0) continue;
                var horizontal = center + Vector2.right * (i * radius / 2);
                var vertical = center + Vector2.up * (i * radius / 2);
                Line(mesh, horizontal - Vector2.up * 3, horizontal + Vector2.up * 3, 1.5f, Grid);
                Line(mesh, vertical - Vector2.right * 3, vertical + Vector2.right * 3, 1.5f, Grid);
            }

            // A fixed front view of the station is the origin of both instruments.
            float u = radius / 63f;
            Line(mesh, center - Vector2.right * 18 * u, center + Vector2.right * 18 * u, 2.8f * u, Hull);
            for (int side = -1; side <= 1; side += 2)
            {
                var wing = center + Vector2.right * (side * 13f * u);
                Box(mesh, wing + Vector2.up * 4.5f * u, new Vector2(8, 3.5f) * u, Hull);
                Box(mesh, wing - Vector2.up * 4.5f * u, new Vector2(8, 3.5f) * u, Hull);
                Line(mesh, wing - Vector2.up * 8 * u, wing + Vector2.up * 8 * u, 1.5f * u, Panel);
            }
            Box(mesh, center, new Vector2(3.5f, 8) * u, Hull);

            var speed = velocity.magnitude;
            if (speed >= StillSpeed)
            {
                var axis = velocity / speed;
                float length = Mathf.Lerp(.30f, .91f, Mathf.Clamp01(speed / 28f)) * radius;
                Arrow(mesh, center + axis * 6 * u, center + axis * length, 3.4f * u, CoreHud.Cyan);
            }
            // Smooth compression keeps distant targets visible and enlarges the final approach.
            var distance = bearing.magnitude;
            var target = center + bearing.normalized * (radius * .96f * distance / (distance + 12f));
            Diamond(mesh, target, (inWindow ? 10f : 6.7f) * u, CoreHud.Amber);

            var arrowKey = At(.084f, .196f);
            if (speed >= StillSpeed)
            {
                var keyAxis = velocity / speed * 7f;
                Arrow(mesh, arrowKey - keyAxis, arrowKey + keyAxis, 2.3f, CoreHud.Cyan);
            }
            else Box(mesh, arrowKey, Vector2.one * 2f, CoreHud.Cyan);
            Diamond(mesh, At(.084f, .083f), 5.5f, CoreHud.Amber);
        }

        private static void Arrow(VertexHelper mesh, Vector2 start, Vector2 tip, float width, Color32 color)
        {
            var axis = (tip - start).normalized;
            var wing = Vector2.Perpendicular(axis) * width * 1.85f;
            var neck = tip - axis * width * 3.1f;
            Line(mesh, start, neck, width, color);
            int first = mesh.currentVertCount;
            mesh.AddVert(neck + wing, color, Vector2.zero);
            mesh.AddVert(tip, color, Vector2.zero);
            mesh.AddVert(neck - wing, color, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
        }

        private static void Diamond(VertexHelper mesh, Vector2 p, float radius, Color32 color)
        {
            var x = Vector2.right * radius;
            var y = Vector2.up * radius;
            Line(mesh, p + y, p + x, 2.4f, color);
            Line(mesh, p + x, p - y, 2.4f, color);
            Line(mesh, p - y, p - x, 2.4f, color);
            Line(mesh, p - x, p + y, 2.4f, color);
        }

        private static void Box(VertexHelper mesh, Vector2 p, Vector2 half, Color32 color)
        {
            var corner = new Vector2(half.x, -half.y);
            Quad(mesh, p - half, p - corner, p + half, p + corner, color);
        }

        private static void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color32 color)
        {
            var n = Vector2.Perpendicular((b - a).normalized) * (width * .5f);
            Quad(mesh, a - n, a + n, b + n, b - n, color);
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int first = mesh.currentVertCount;
            mesh.AddVert(a, color, Vector2.zero);
            mesh.AddVert(b, color, Vector2.zero);
            mesh.AddVert(c, color, Vector2.zero);
            mesh.AddVert(d, color, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
