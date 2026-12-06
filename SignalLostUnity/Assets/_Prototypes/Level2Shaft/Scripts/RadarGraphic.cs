// 全息风格的半透明俯视雷达：置于屏幕底部居中挑台区，不遮挡主画面同时可被大屏余光捕捉。
//   插头在水平面上的投影与渐细淡出轨迹；目标纬度参考环（入带绿、超速/过宽橙）；
//   两个插座的方位（当前目标闪烁，接通绿）和开口方向；管道投影；
//   重力方向渐变亮区 + 外缘高光弧段 + 朝外三角；外圈撞击红闪 / 接通绿亮脉冲。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class RadarGraphic : MaskableGraphic
    {
        private const float TrailSeconds = 1.6f;
        private const int CircleSegments = 72;

        private static readonly Color BaseColor = new(0.055f, 0.065f, 0.075f, 0.46f);
        private static readonly Color GlowColor = new(0.18f, 0.85f, 0.98f, 0.62f);
        private static readonly Color LineColor = new(0.45f, 0.92f, 1f, 0.82f);
        private static readonly Color GridColor = new(0.45f, 0.92f, 1f, 0.12f);
        private static readonly Color PipeColor = new(0.62f, 0.75f, 0.82f, 0.78f);
        private static readonly Color PlugColor = new(1f, 0.85f, 0.4f, 1f);
        private static readonly Color HintColor = new(1f, 0.78f, 0.3f, 0.9f);

        /// <summary>转圈提示：绕中心的圆周箭头</summary>
        public bool OrbitHint { get; set; }

        private CablePendulum pendulum;
        private Transform viewer;
        private ShaftLevel level;
        private readonly List<(Vector3 position, float time)> trail = new();
        private Vector2 center;
        private float radius;
        private Color rimColor;
        private float rimStrength;

        public void Setup(CablePendulum source, Transform viewerTransform, ShaftLevel shaftLevel = null)
        {
            pendulum = source;
            viewer = viewerTransform;
            level = shaftLevel;
        }

        public void SetRimFeedback(Color color, float strength)
        {
            rimColor = color;
            rimStrength = Mathf.Clamp01(strength);
            SetVerticesDirty();
        }

        /// <summary>世界坐标 → 雷达本地坐标</summary>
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
            radius = Mathf.Min(rect.width, rect.height) * 0.5f - 8f;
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
            Ring(vh, center, radius * 2f / 3f, 1.2f, GridColor);
            Ring(vh, center, radius / 3f, 1.2f, GridColor);
            Line(vh, center + Vector2.left * radius, center + Vector2.right * radius, 1.2f, GridColor, GridColor);
            Line(vh, center + Vector2.down * radius, center + Vector2.up * radius, 1.2f, GridColor, GridColor);

            // 四方位短刻度 + 顶部 12 点镜头前方指示三角
            for (var i = 0; i < 4; i++)
            {
                var a = i * Mathf.PI * 0.5f;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Line(vh, center + dir * (radius - 7f), center + dir * radius, 2f, LineColor, LineColor);
            }
            var outerColor = rimStrength > 0.01f ? Color.Lerp(LineColor, rimColor, rimStrength) : LineColor;
            var outerWidth = Mathf.Lerp(2.5f, 5f, rimStrength);
            Ring(vh, center, radius, outerWidth, outerColor);

            // 顶部朝前三角标记（上方 = 镜头前方）
            var fwdTip = center + Vector2.up * (radius + 6f);
            Triangle(vh, fwdTip, center + new Vector2(-6.5f, radius - 4f), center + new Vector2(6.5f, radius - 4f), LineColor);

            foreach (var pipe in pendulum.Pipes)
                if (pipe != null) Line(vh, ToLocal(pipe.A), ToLocal(pipe.B), Mathf.Max(5f, pipe.Radius * 2f / pendulum.WallRadius * radius), PipeColor, PipeColor);

            DrawTargetLatitudeRing(vh);

            foreach (var socket in pendulum.Sockets)
                if (socket != null) DrawSocket(vh, socket);

            if (OrbitHint) DrawOrbitHint(vh);
            DrawViewer(vh);
            DrawPlug(vh);
        }

        private void DrawBackground(VertexHelper vh)
        {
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

            if (strength > 0.02f)
            {
                var angle = Mathf.Atan2(dir.y, dir.x);
                var arcColor = Color.Lerp(LineColor, GlowColor, strength);
                arcColor.a = 0.45f + 0.5f * strength;
                const float span = 22f * Mathf.Deg2Rad;
                Arc(vh, center, radius, angle - span, angle + span, 4.5f, arcColor);

                var tip = center + dir * (radius + 5f);
                var side = new Vector2(-dir.y, dir.x);
                Triangle(vh, tip, tip - dir * 18f + side * 10f, tip - dir * 18f - side * 10f, arcColor);
            }
        }

        private void DrawTargetLatitudeRing(VertexHelper vh)
        {
            var target = pendulum.ActiveTarget;
            if (target == null) return;
            var offset = ToLocal(target.CaptureCenter) - center;
            var targetRadius = offset.magnitude;
            if (targetRadius < 4f) return;

            var ringColor = new Color(ShaftHud.Info.r, ShaftHud.Info.g, ShaftHud.Info.b, 0.52f);
            var ringWidth = 2f;
            if (level != null)
            {
                var targetLat = level.TargetLatitude(target);
                var band = level.TargetLatitudeBand(target);
                var angle = pendulum.SwingAngle;
                var inBand = Mathf.Abs(angle - targetLat) <= band;
                if (target.RequireDirection)
                {
                    if (inBand)
                    {
                        ringColor = new Color(ShaftHud.Good.r, ShaftHud.Good.g, ShaftHud.Good.b, 0.92f);
                        ringWidth = 3.2f;
                    }
                    else if (angle > targetLat + level.OrbitWideMargin)
                    {
                        ringColor = new Color(ShaftHud.Warn.r, ShaftHud.Warn.g, ShaftHud.Warn.b, 0.92f);
                        ringWidth = 3.2f;
                    }
                }
                else
                {
                    var speedOk = pendulum.Velocity.magnitude <= target.SpeedLimit;
                    if (inBand && speedOk)
                    {
                        ringColor = new Color(ShaftHud.Good.r, ShaftHud.Good.g, ShaftHud.Good.b, 0.92f);
                        ringWidth = 3.2f;
                    }
                    else if (angle >= targetLat - band && !speedOk)
                    {
                        ringColor = new Color(ShaftHud.Warn.r, ShaftHud.Warn.g, ShaftHud.Warn.b, 0.92f);
                        ringWidth = 3.2f;
                    }
                }
            }
            Ring(vh, center, targetRadius, ringWidth, ringColor);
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
            var insert = new Vector2(Vector3.Dot(socket.InsertDirection, pendulum.ViewRight), Vector3.Dot(socket.InsertDirection, pendulum.ViewForward));
            if (insert.sqrMagnitude > 1e-4f)
            {
                insert.Normalize();
                Line(vh, p, p - insert * 22f, 2.5f, color, new Color(color.r, color.g, color.b, 0f));
                var side = new Vector2(-insert.y, insert.x);
                Quad(vh, p + insert * 2f + side * 8f, p + insert * 2f - side * 8f, p + insert * 14f - side * 8f, p + insert * 14f + side * 8f, color);
            }
            else
            {
                Disc(vh, p, 8f, color);
            }
            if (socket.Current == ShaftSocket.State.Target)
            {
                Ring(vh, p, socket.CaptureRadius / pendulum.WallRadius * radius, 1.5f, new Color(color.r, color.g, color.b, 0.48f));
                var pulse = (Time.unscaledTime * 1.2f) % 1f;
                Ring(vh, p, 10f + pulse * 18f, 2f, new Color(color.r, color.g, color.b, 1f - pulse));
            }
        }

        private void DrawPlug(VertexHelper vh)
        {
            for (var i = 1; i < trail.Count; i++)
            {
                var age0 = Mathf.Clamp01(1f - (Time.time - trail[i - 1].time) / TrailSeconds);
                var age1 = Mathf.Clamp01(1f - (Time.time - trail[i].time) / TrailSeconds);
                var w0 = Mathf.Lerp(1.2f, 3.6f, age0);
                var w1 = Mathf.Lerp(1.2f, 3.6f, age1);
                TaperedLine(vh, ToLocal(trail[i - 1].position), ToLocal(trail[i].position), w0, w1,
                    new Color(PlugColor.r, PlugColor.g, PlugColor.b, age0 * 0.85f),
                    new Color(PlugColor.r, PlugColor.g, PlugColor.b, age1 * 0.85f));
            }
            var p = ToLocal(pendulum.Position);
            Disc(vh, p, 13f, new Color(PlugColor.r, PlugColor.g, PlugColor.b, 0.24f));
            Disc(vh, p, 7.5f, PlugColor);
            Disc(vh, p, 3.8f, Color.white);
        }

        private void DrawViewer(VertexHelper vh)
        {
            if (viewer == null) return;
            var p = ToLocal(viewer.position);
            var c = new Color(0.8f, 0.95f, 1f, 0.9f);
            Triangle(vh, p + Vector2.up * 9f, p + new Vector2(-6.5f, -5.5f), p + new Vector2(6.5f, -5.5f), c);
        }

        private void DrawOrbitHint(VertexHelper vh)
        {
            var target = pendulum.ActiveTarget;
            if (target == null) return;
            var p = ToLocal(target.CaptureCenter) - center;
            var r = p.magnitude;
            if (r < 10f) return;
            var insert = new Vector2(Vector3.Dot(target.InsertDirection, pendulum.ViewRight), Vector3.Dot(target.InsertDirection, pendulum.ViewForward));
            var sign = p.x * insert.y - p.y * insert.x >= 0f ? 1f : -1f;
            var phase = Time.unscaledTime * 1.6f * sign;
            const int arcs = 3;
            for (var k = 0; k < arcs; k++)
            {
                var a0 = phase + k * Mathf.PI * 2f / arcs;
                var a1 = a0 + sign * Mathf.PI * 2f / arcs * 0.7f;
                Arc(vh, center, r, a0, a1, 2.8f, HintColor);
                var tipDir = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                var tangent = new Vector2(-tipDir.y, tipDir.x) * sign;
                var tip = center + tipDir * r + tangent * 9f;
                Triangle(vh, tip, center + tipDir * (r + 7.5f) - tangent * 5f, center + tipDir * (r - 7.5f) - tangent * 5f, HintColor);
            }
        }

        private static void Line(VertexHelper vh, Vector2 a, Vector2 b, float width, Color ca, Color cb) =>
            TaperedLine(vh, a, b, width, width, ca, cb);

        private static void TaperedLine(VertexHelper vh, Vector2 a, Vector2 b, float wa, float wb, Color ca, Color cb)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-4f) return;
            var n = new Vector2(-d.y, d.x).normalized;
            var na = n * (wa * 0.5f);
            var nb = n * (wb * 0.5f);
            var i = vh.currentVertCount;
            vh.AddVert(a + na, ca, Vector2.zero);
            vh.AddVert(a - na, ca, Vector2.zero);
            vh.AddVert(b - nb, cb, Vector2.zero);
            vh.AddVert(b + nb, cb, Vector2.zero);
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
