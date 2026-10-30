// 全息风格的俯视雷达（docs/关卡设计.md 2.5）：补足第一人称难以判断的深度和身后的方位。
//   插头在水平面上的投影和一段淡出的轨迹；两个插座的方位（当前目标闪烁，接通变绿）和开口方向；管道的投影；
//   底色朝重力方向发亮，越亮偏转越大；机器人所在位置；转圈提示时画一圈绕中心的箭头。
// 上方 = 主画面镜头的前方，右方 = 镜头右方，和倾斜手机的方向一致。每帧重建网格（几百个顶点）。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class RadarGraphic : MaskableGraphic
    {
        private const float TrailSeconds = 1.6f;
        private const int CircleSegments = 72;

        private static readonly Color BaseColor = new(0.02f, 0.12f, 0.15f, 0.72f);
        private static readonly Color GlowColor = new(0.1f, 0.75f, 0.95f, 0.85f);
        private static readonly Color LineColor = new(0.35f, 0.9f, 1f, 0.9f);
        private static readonly Color GridColor = new(0.35f, 0.9f, 1f, 0.18f);
        private static readonly Color PipeColor = new(0.55f, 0.7f, 0.8f, 0.75f);
        private static readonly Color PlugColor = new(1f, 0.85f, 0.4f, 1f);
        private static readonly Color HintColor = new(1f, 0.78f, 0.3f, 0.9f);

        /// <summary>转圈提示：绕中心的圆周箭头</summary>
        public bool OrbitHint { get; set; }

        private CablePendulum pendulum;
        private Transform viewer;
        private readonly List<(Vector3 position, float time)> trail = new();
        private Vector2 center;
        private float radius;

        public void Setup(CablePendulum source, Transform viewerTransform)
        {
            pendulum = source;
            viewer = viewerTransform;
        }

        /// <summary>世界坐标 → 雷达本地坐标（RectTransform 的 pivot 在左下角，所以也是子物体锚在左下角时的 anchoredPosition）</summary>
        public Vector2 ToLocal(Vector3 world)
        {
            Layout();
            if (pendulum == null) return center;
            var d = world - pendulum.AnchorPosition;
            var plan = new Vector2(Vector3.Dot(d, pendulum.ViewRight), Vector3.Dot(d, pendulum.ViewForward));
            return center + plan / pendulum.WallRadius * radius;
        }

        private void Layout()
        {
            var rect = rectTransform.rect;
            center = rect.center;
            radius = Mathf.Min(rect.width, rect.height) * 0.5f - 6f;
        }

        private void Update()
        {
            if (pendulum == null) return;
            var now = Time.time;
            trail.Add((pendulum.Position, now));
            while (trail.Count > 0 && now - trail[0].time > TrailSeconds) trail.RemoveAt(0);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Layout();
            if (pendulum == null) return;

            DrawBackground(vh);
            Ring(vh, center, radius, 3f, LineColor);
            Ring(vh, center, radius * 2f / 3f, 1.5f, GridColor);
            Ring(vh, center, radius / 3f, 1.5f, GridColor);
            Line(vh, center + Vector2.left * radius, center + Vector2.right * radius, 1.5f, GridColor, GridColor);
            Line(vh, center + Vector2.down * radius, center + Vector2.up * radius, 1.5f, GridColor, GridColor);

            foreach (var pipe in pendulum.Pipes)
                if (pipe != null) Line(vh, ToLocal(pipe.A), ToLocal(pipe.B), Mathf.Max(6f, pipe.Radius * 2f / pendulum.WallRadius * radius), PipeColor, PipeColor);

            foreach (var socket in pendulum.Sockets)
                if (socket != null) DrawSocket(vh, socket);

            if (OrbitHint) DrawOrbitHint(vh);
            DrawViewer(vh);
            DrawPlug(vh);
        }

        private void DrawBackground(VertexHelper vh)
        {
            // 底色朝重力的水平方向发亮，亮度随偏转角变大
            var g = pendulum.Gravity;
            var gPlan = new Vector2(Vector3.Dot(g, pendulum.ViewRight), Vector3.Dot(g, pendulum.ViewForward));
            var deflection = Mathf.Asin(Mathf.Clamp01(gPlan.magnitude / Mathf.Max(1e-3f, g.magnitude))) * Mathf.Rad2Deg;
            var maxDeflection = pendulum.Tilt != null ? pendulum.Tilt.MaxDeflection : 30f;
            var strength = Mathf.Clamp01(deflection / maxDeflection);
            var dir = gPlan.sqrMagnitude > 1e-6f ? gPlan.normalized : Vector2.zero;

            var start = vh.currentVertCount;
            vh.AddVert(center, BaseColor, Vector2.zero);
            for (var ring = 1; ring <= 2; ring++)
            {
                var r = radius * (ring == 1 ? 0.55f : 1f);
                for (var i = 0; i < CircleSegments; i++)
                {
                    var a = i * Mathf.PI * 2f / CircleSegments;
                    var v = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var w = Mathf.Pow(Mathf.Max(0f, Vector2.Dot(v, dir)), 1.5f) * strength * (ring == 1 ? 0.45f : 1f);
                    vh.AddVert(center + v * r, Color.Lerp(BaseColor, GlowColor, w), Vector2.zero);
                }
            }
            for (var i = 0; i < CircleSegments; i++)
            {
                var j = (i + 1) % CircleSegments;
                var inner0 = start + 1 + i;
                var inner1 = start + 1 + j;
                var outer0 = inner0 + CircleSegments;
                var outer1 = inner1 + CircleSegments;
                vh.AddTriangle(start, inner0, inner1);
                vh.AddTriangle(inner0, outer0, outer1);
                vh.AddTriangle(inner0, outer1, inner1);
            }

            // 边缘的重力指示：一个朝外的三角
            if (strength > 0.02f)
            {
                var tip = center + dir * (radius + 4f);
                var side = new Vector2(-dir.y, dir.x);
                var c = Color.Lerp(GridColor, GlowColor, strength);
                c.a = 0.4f + 0.6f * strength;
                Triangle(vh, tip, tip - dir * 22f + side * 12f, tip - dir * 22f - side * 12f, c);
            }
        }

        private void DrawSocket(VertexHelper vh, ShaftSocket socket)
        {
            var p = ToLocal(socket.CaptureCenter);
            var color = socket.Current switch
            {
                ShaftSocket.State.Target => Color.Lerp(ShaftHud.Warn, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f)),
                ShaftSocket.State.Locked => ShaftHud.Good,
                _ => new Color(0.5f, 0.6f, 0.65f, 0.9f),
            };
            // 开口方向：从插座口往外画一段（插头要从这边进来）
            var insert = new Vector2(Vector3.Dot(socket.InsertDirection, pendulum.ViewRight), Vector3.Dot(socket.InsertDirection, pendulum.ViewForward));
            if (insert.sqrMagnitude > 1e-4f)
            {
                insert.Normalize();
                Line(vh, p, p - insert * 26f, 3f, color, new Color(color.r, color.g, color.b, 0f));
                var side = new Vector2(-insert.y, insert.x);
                Quad(vh, p + insert * 2f + side * 9f, p + insert * 2f - side * 9f, p + insert * 16f - side * 9f, p + insert * 16f + side * 9f, color);
            }
            else
            {
                Disc(vh, p, 9f, color);
            }
            if (socket.Current == ShaftSocket.State.Target)
            {
                // 捕获区的投影：插头轨迹要从这个圈里穿过
                Ring(vh, p, socket.CaptureRadius / pendulum.WallRadius * radius, 1.5f, new Color(color.r, color.g, color.b, 0.45f));
                var pulse = (Time.unscaledTime * 1.2f) % 1f;
                Ring(vh, p, 12f + pulse * 22f, 2f, new Color(color.r, color.g, color.b, 1f - pulse));
            }
        }

        private void DrawPlug(VertexHelper vh)
        {
            for (var i = 1; i < trail.Count; i++)
            {
                var age0 = 1f - (Time.time - trail[i - 1].time) / TrailSeconds;
                var age1 = 1f - (Time.time - trail[i].time) / TrailSeconds;
                Line(vh, ToLocal(trail[i - 1].position), ToLocal(trail[i].position), 3f,
                    new Color(PlugColor.r, PlugColor.g, PlugColor.b, age0 * 0.8f), new Color(PlugColor.r, PlugColor.g, PlugColor.b, age1 * 0.8f));
            }
            var p = ToLocal(pendulum.Position);
            Disc(vh, p, 12f, new Color(PlugColor.r, PlugColor.g, PlugColor.b, 0.25f));
            Disc(vh, p, 7f, PlugColor);
        }

        private void DrawViewer(VertexHelper vh)
        {
            if (viewer == null) return;
            var p = ToLocal(viewer.position);
            var c = new Color(0.8f, 0.95f, 1f, 0.9f);
            Triangle(vh, p + Vector2.up * 11f, p + new Vector2(-8f, -7f), p + new Vector2(8f, -7f), c);
        }

        private void DrawOrbitHint(VertexHelper vh)
        {
            var target = pendulum.ActiveTarget;
            if (target == null) return;
            var p = ToLocal(target.CaptureCenter) - center;
            var r = p.magnitude;
            if (r < 10f) return;
            // 顺着插座开口的方向转：开口方向与半径的叉积为正就是逆时针
            var insert = new Vector2(Vector3.Dot(target.InsertDirection, pendulum.ViewRight), Vector3.Dot(target.InsertDirection, pendulum.ViewForward));
            var sign = p.x * insert.y - p.y * insert.x >= 0f ? 1f : -1f;
            var phase = Time.unscaledTime * 1.6f * sign;
            const int arcs = 3;
            for (var k = 0; k < arcs; k++)
            {
                var a0 = phase + k * Mathf.PI * 2f / arcs;
                var a1 = a0 + sign * Mathf.PI * 2f / arcs * 0.7f;
                Arc(vh, center, r, a0, a1, 3f, HintColor);
                var tipDir = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                var tangent = new Vector2(-tipDir.y, tipDir.x) * sign;
                var tip = center + tipDir * r + tangent * 10f;
                Triangle(vh, tip, center + tipDir * (r + 9f) - tangent * 6f, center + tipDir * (r - 9f) - tangent * 6f, HintColor);
            }
        }

        // ---------------------------------------------------------------------
        // 画图工具
        // ---------------------------------------------------------------------

        private static void Line(VertexHelper vh, Vector2 a, Vector2 b, float width, Color ca, Color cb)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-4f) return;
            var n = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
            var i = vh.currentVertCount;
            vh.AddVert(a + n, ca, Vector2.zero);
            vh.AddVert(a - n, ca, Vector2.zero);
            vh.AddVert(b - n, cb, Vector2.zero);
            vh.AddVert(b + n, cb, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }

        private static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            var i = vh.currentVertCount;
            vh.AddVert(a, color, Vector2.zero);
            vh.AddVert(b, color, Vector2.zero);
            vh.AddVert(c, color, Vector2.zero);
            vh.AddVert(d, color, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }

        private static void Triangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color color)
        {
            var i = vh.currentVertCount;
            vh.AddVert(a, color, Vector2.zero);
            vh.AddVert(b, color, Vector2.zero);
            vh.AddVert(c, color, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
        }

        private static void Disc(VertexHelper vh, Vector2 c, float r, Color color)
        {
            const int n = 20;
            var start = vh.currentVertCount;
            vh.AddVert(c, color, Vector2.zero);
            for (var i = 0; i < n; i++)
            {
                var a = i * Mathf.PI * 2f / n;
                vh.AddVert(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, color, Vector2.zero);
            }
            for (var i = 0; i < n; i++) vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % n);
        }

        private static void Ring(VertexHelper vh, Vector2 c, float r, float width, Color color) =>
            Arc(vh, c, r, 0f, Mathf.PI * 2f, width, color);

        private static void Arc(VertexHelper vh, Vector2 c, float r, float a0, float a1, float width, Color color)
        {
            var n = Mathf.Max(4, Mathf.CeilToInt(Mathf.Abs(a1 - a0) / (Mathf.PI * 2f) * CircleSegments));
            var start = vh.currentVertCount;
            for (var i = 0; i <= n; i++)
            {
                var a = Mathf.Lerp(a0, a1, (float)i / n);
                var v = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                vh.AddVert(c + v * (r - width * 0.5f), color, Vector2.zero);
                vh.AddVert(c + v * (r + width * 0.5f), color, Vector2.zero);
            }
            for (var i = 0; i < n; i++)
            {
                var k = start + i * 2;
                vh.AddTriangle(k, k + 1, k + 3);
                vh.AddTriangle(k, k + 3, k + 2);
            }
        }
    }
}
