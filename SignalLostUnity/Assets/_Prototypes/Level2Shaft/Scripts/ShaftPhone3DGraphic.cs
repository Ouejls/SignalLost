using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level2Shaft
{
    /// <summary>
    /// Analytic 3D perspective smartphone mesh rendered inside uGUI MaskableGraphic.
    /// Uses a 44-degree over-the-shoulder viewpoint, backface culling, chassis depth sorting,
    /// and ordered front-screen layering so 3D spatial tilt is unmistakable without clipping.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ShaftPhone3DGraphic : MaskableGraphic
    {
        public enum MotionKind
        {
            Pitch,
            Roll,
            Circle,
        }

        public MotionKind VisualMode { get; set; } = MotionKind.Pitch;
        public float PitchDeg { get; set; }
        public float RollDeg { get; set; }
        public float CircleAngleRad { get; set; }
        public float WaveSign { get; set; } = 1f;

        private const float HalfW = 1.00f;
        private const float HalfD = 0.50f;
        private const float HalfH = 0.085f;
        private const float CornerR = 0.13f;
        private const float RefPlaneY = -0.62f;

        // ~44 deg downward angle so even +24 deg forward pitch keeps the screen clearly visible
        private static readonly Vector3 CamPos = new(0f, 3.05f, -3.15f);
        private static readonly Vector3 LookTarget = new(0f, -0.10f, 0f);
        private static readonly Vector3 LightDir = new Vector3(-0.38f, 0.84f, -0.39f).normalized;

        private static readonly Color BodyTop = new(0.32f, 0.86f, 0.96f, 1f);
        private static readonly Color BodySide = new(0.20f, 0.62f, 0.72f, 1f);
        private static readonly Color BodyBack = new(0.16f, 0.22f, 0.26f, 1f);
        private static readonly Color BezelColor = new(0.05f, 0.08f, 0.10f, 1f);
        private static readonly Color ScreenColor = new(0.07f, 0.21f, 0.25f, 1f);
        private static readonly Color GlintColor = new(0.45f, 0.92f, 1f, 0.24f);
        private static readonly Color ButtonColor = new(0.60f, 0.96f, 1f, 1f);
        private static readonly Color RefCyan = new(0.45f, 0.92f, 1f, 0.36f);
        private static readonly Color RefCross = new(0.45f, 0.92f, 1f, 0.18f);
        private static readonly Color ShadowColor = new(0.01f, 0.02f, 0.03f, 0.45f);
        private static readonly Color ArrowActive = new(1f, 0.75f, 0.30f, 0.96f);
        private static readonly Color ArrowMuted = new(1f, 0.75f, 0.30f, 0.42f);

        private struct Tri3D
        {
            public Vector2 A, B, C;
            public Color Color;
            public float SortDepth;
        }

        private readonly List<Tri3D> chassisTris = new(256);
        private readonly List<Vector2> perimeter = new(24);
        private Vector3 camFwd, camRight, camUp;
        private Vector2 projCenter;
        private float projScale;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = rectTransform.rect;
            if (rect.width < 8f || rect.height < 8f) return;

            SetupCamera(rect);
            BuildPerimeter();

            var rot = ComputeRotation();

            // 1. Horizontal neutral reference ring & dynamic projected drop shadow
            DrawReferencePlane(vh, rot);

            // 2. Back-side motion arrows (behind the phone)
            DrawBackArrows(vh);

            // 3. Solid 3D rounded phone chassis (backface culled & sorted by view-space depth)
            chassisTris.Clear();
            AddChassisGeometry(rot);
            chassisTris.Sort((a, b) => b.SortDepth.CompareTo(a.SortDepth));
            EmitTris(vh, chassisTris);

            // 4. Coplanar front/rear face details drawn strictly on top of visible face
            DrawSurfaceDetails(vh, rot);

            // 5. Front-side / orbital motion arrows (in front of the phone)
            DrawFrontArrows(vh);
        }

        private Quaternion ComputeRotation()
        {
            if (VisualMode == MotionKind.Circle)
            {
                var tilt = Mathf.Sqrt(PitchDeg * PitchDeg + RollDeg * RollDeg);
                if (tilt < 0.01f) return Quaternion.identity;
                var axis = new Vector3(Mathf.Sin(CircleAngleRad), 0f, -Mathf.Cos(CircleAngleRad)).normalized;
                return Quaternion.AngleAxis(tilt, axis);
            }
            return Quaternion.Euler(PitchDeg, 0f, -RollDeg);
        }

        private void SetupCamera(Rect rect)
        {
            camFwd = (LookTarget - CamPos).normalized;
            camRight = Vector3.Cross(Vector3.up, camFwd).normalized;
            camUp = Vector3.Cross(camFwd, camRight).normalized;
            projCenter = rect.center;
            var fovScale = 1f / Mathf.Tan(32f * 0.5f * Mathf.Deg2Rad);
            projScale = Mathf.Min(rect.width * 0.74f, rect.height * 1.06f) * 0.5f * fovScale;
        }

        private void BuildPerimeter()
        {
            perimeter.Clear();
            const int arcSegs = 4;
            var cx = HalfW - CornerR;
            var cz = HalfD - CornerR;
            var centers = new[]
            {
                new Vector2(cx, cz),
                new Vector2(-cx, cz),
                new Vector2(-cx, -cz),
                new Vector2(cx, -cz),
            };
            for (var c = 0; c < 4; c++)
            {
                var startA = c * Mathf.PI * 0.5f;
                for (var i = 0; i <= arcSegs; i++)
                {
                    var a = startA + i * (Mathf.PI * 0.5f) / arcSegs;
                    perimeter.Add(centers[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * CornerR);
                }
            }
        }

        private void DrawReferencePlane(VertexHelper vh, Quaternion rot)
        {
            const int segs = 48;
            const float ringR = 1.24f;
            for (var i = 0; i < segs; i++)
            {
                var a0 = i * Mathf.PI * 2f / segs;
                var a1 = (i + 1) * Mathf.PI * 2f / segs;
                AddWorldLine(vh,
                    new Vector3(Mathf.Cos(a0) * ringR, RefPlaneY, Mathf.Sin(a0) * ringR),
                    new Vector3(Mathf.Cos(a1) * ringR, RefPlaneY, Mathf.Sin(a1) * ringR),
                    2f, RefCyan);
            }
            AddWorldLine(vh, new Vector3(-ringR, RefPlaneY, 0f), new Vector3(ringR, RefPlaneY, 0f), 1.5f, RefCross);
            AddWorldLine(vh, new Vector3(0f, RefPlaneY, -ringR), new Vector3(0f, RefPlaneY, ringR), 1.5f, RefCross);

            var cShadow = Project(new Vector3(0f, RefPlaneY + 0.002f, 0f), out _);
            var start = vh.currentVertCount;
            vh.AddVert(cShadow, ShadowColor, Vector2.zero);
            for (var i = 0; i < perimeter.Count; i++)
            {
                var local = rot * new Vector3(perimeter[i].x * 1.04f, 0f, perimeter[i].y * 1.04f);
                vh.AddVert(Project(new Vector3(local.x, RefPlaneY + 0.002f, local.z), out _), ShadowColor, Vector2.zero);
            }
            for (var i = 0; i < perimeter.Count; i++)
            {
                var next = (i + 1) % perimeter.Count;
                vh.AddTriangle(start, start + 1 + next, start + 1 + i);
            }
        }

        private void AddChassisGeometry(Quaternion rot)
        {
            for (var i = 0; i < perimeter.Count; i++)
            {
                var p0 = perimeter[i];
                var p1 = perimeter[(i + 1) % perimeter.Count];
                AddChassisQuad(rot,
                    new Vector3(p0.x, HalfH, p0.y),
                    new Vector3(p0.x, -HalfH, p0.y),
                    new Vector3(p1.x, -HalfH, p1.y),
                    new Vector3(p1.x, HalfH, p1.y),
                    BodySide);
            }

            var topCenter = new Vector3(0f, HalfH, 0f);
            var botCenter = new Vector3(0f, -HalfH, 0f);
            for (var i = 0; i < perimeter.Count; i++)
            {
                var p0 = perimeter[i];
                var p1 = perimeter[(i + 1) % perimeter.Count];
                AddChassisTri(rot, topCenter, new Vector3(p1.x, HalfH, p1.y), new Vector3(p0.x, HalfH, p0.y), BodyTop);
                AddChassisTri(rot, botCenter, new Vector3(p0.x, -HalfH, p0.y), new Vector3(p1.x, -HalfH, p1.y), BodyBack);
            }

            // Hardware side buttons on +Z top frame
            AddBoxButton(rot, new Vector3(0.42f, 0f, HalfD + 0.016f), new Vector3(0.20f, 0.040f, 0.032f), ButtonColor);
            AddBoxButton(rot, new Vector3(-0.30f, 0f, HalfD + 0.016f), new Vector3(0.26f, 0.040f, 0.032f), ButtonColor);
        }

        private void DrawSurfaceDetails(VertexHelper vh, Quaternion rot)
        {
            var topNormal = rot * Vector3.up;
            var frontFacing = Vector3.Dot(topNormal, CamPos) > 0f;
            if (frontFacing)
            {
                var lit = 0.56f + 0.44f * Mathf.Clamp01(Vector3.Dot(topNormal, LightDir));
                var y = HalfH + 0.001f;

                // Bezel
                EmitLocalQuad(vh, rot, y, -0.92f, 0.92f, -0.44f, 0.44f, Shade(BezelColor, lit));
                // Screen glass
                const float scrLeft = -0.78f, scrRight = 0.86f, scrBack = -0.395f, scrFront = 0.395f;
                EmitLocalQuad(vh, rot, y, scrLeft, scrRight, scrBack, scrFront, Shade(ScreenColor, lit));

                // Tilted glass reflection band
                var glintShift = Mathf.Clamp(RollDeg * 0.005f + PitchDeg * 0.004f, -0.18f, 0.18f);
                EmitWorldQuadDirect(vh,
                    rot * new Vector3(-0.22f + glintShift, y, scrBack + 0.03f),
                    rot * new Vector3(0.08f + glintShift, y, scrBack + 0.03f),
                    rot * new Vector3(0.38f + glintShift, y, scrFront - 0.03f),
                    rot * new Vector3(0.08f + glintShift, y, scrFront - 0.03f),
                    GlintColor);

                // Left bezel earpiece & camera lens (top of handset on -X)
                EmitLocalQuad(vh, rot, y, -0.88f, -0.84f, -0.12f, 0.12f, new Color(0.35f, 0.48f, 0.52f, 1f));
                EmitLocalQuad(vh, rot, y, -0.88f, -0.835f, 0.19f, 0.235f, new Color(0.28f, 0.78f, 0.88f, 1f));

                // Minimal terminal HUD cues on the 3D screen + white Home indicator bar
                EmitLocalQuad(vh, rot, y, -0.66f, 0.74f, 0.24f, 0.295f, new Color(0.45f, 0.92f, 1f, 0.45f));
                EmitLocalQuad(vh, rot, y, -0.05f, 0.13f, -0.02f, 0.02f, new Color(0.45f, 0.92f, 1f, 0.62f));
                EmitLocalQuad(vh, rot, y, 0.02f, 0.06f, -0.09f, 0.09f, new Color(0.45f, 0.92f, 1f, 0.62f));
                EmitLocalQuad(vh, rot, y, -0.20f, 0.28f, -0.345f, -0.305f, new Color(0.95f, 0.97f, 1f, 0.94f));
            }
            else
            {
                var lit = 0.56f + 0.44f * Mathf.Clamp01(Vector3.Dot(-topNormal, LightDir));
                var y = -HalfH - 0.001f;
                EmitLocalQuad(vh, rot, y, -0.82f, -0.44f, 0.12f, 0.38f, Shade(new Color(0.08f, 0.11f, 0.13f, 1f), lit));
                EmitLocalQuad(vh, rot, y, -0.76f, -0.64f, 0.18f, 0.30f, new Color(0.28f, 0.72f, 0.84f, 1f));
                EmitLocalQuad(vh, rot, y, -0.58f, -0.48f, 0.18f, 0.30f, new Color(0.28f, 0.72f, 0.84f, 1f));
            }
        }

        private void DrawBackArrows(VertexHelper vh)
        {
            if (VisualMode == MotionKind.Pitch)
            {
                var forwardActive = WaveSign >= 0f;
                EmitVertical3DArrow(vh, new Vector3(0f, 0.08f, 0.96f), down: forwardActive,
                    forwardActive ? ArrowActive : ArrowMuted);
            }
            else if (VisualMode == MotionKind.Circle)
            {
                DrawCircleArrows(vh, backHalf: true);
            }
        }

        private void DrawFrontArrows(VertexHelper vh)
        {
            if (VisualMode == MotionKind.Pitch)
            {
                var forwardActive = WaveSign >= 0f;
                EmitVertical3DArrow(vh, new Vector3(0f, 0.06f, -0.94f), down: !forwardActive,
                    !forwardActive ? ArrowActive : ArrowMuted);
            }
            else if (VisualMode == MotionKind.Roll)
            {
                var rightActive = WaveSign >= 0f;
                EmitVertical3DArrow(vh, new Vector3(1.26f, 0.04f, 0f), down: rightActive,
                    rightActive ? ArrowActive : ArrowMuted);
                EmitVertical3DArrow(vh, new Vector3(-1.26f, 0.04f, 0f), down: !rightActive,
                    !rightActive ? ArrowActive : ArrowMuted);
            }
            else
            {
                DrawCircleArrows(vh, backHalf: false);
            }
        }

        private void DrawCircleArrows(VertexHelper vh, bool backHalf)
        {
            const float r = 1.30f;
            const float y = -0.34f;
            const int arcs = 3;
            for (var k = 0; k < arcs; k++)
            {
                var a0 = CircleAngleRad + k * (Mathf.PI * 2f / arcs) - 0.35f;
                var a1 = a0 + 1.35f;
                var mid = Mathf.Sin((a0 + a1) * 0.5f);
                if ((mid > 0f) != backHalf) continue;
                EmitOrbitalArrow3D(vh, r, y, a0, a1, k == 0 ? ArrowActive : ArrowMuted);
            }
        }

        private void EmitVertical3DArrow(VertexHelper vh, Vector3 origin, bool down, Color col)
        {
            var dir = down ? -1f : 1f;
            var tipY = origin.y + dir * 0.36f;
            var baseY = origin.y - dir * 0.24f;
            var headBaseY = origin.y + dir * 0.14f;
            const float halfShaft = 0.050f;
            const float halfHead = 0.135f;

            EmitWorldQuadDirect(vh,
                new Vector3(origin.x - halfShaft, baseY, origin.z),
                new Vector3(origin.x + halfShaft, baseY, origin.z),
                new Vector3(origin.x + halfShaft, headBaseY, origin.z),
                new Vector3(origin.x - halfShaft, headBaseY, origin.z), col);

            var idx = vh.currentVertCount;
            vh.AddVert(Project(new Vector3(origin.x - halfHead, headBaseY, origin.z), out _), col, Vector2.zero);
            vh.AddVert(Project(new Vector3(origin.x + halfHead, headBaseY, origin.z), out _), col, Vector2.zero);
            vh.AddVert(Project(new Vector3(origin.x, tipY, origin.z), out _), col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
        }

        private void EmitOrbitalArrow3D(VertexHelper vh, float radius, float y, float a0, float a1, Color col)
        {
            const int segs = 12;
            const float halfW = 0.055f;
            for (var i = 0; i < segs; i++)
            {
                var t0 = Mathf.Lerp(a0, a1, (float)i / segs);
                var t1 = Mathf.Lerp(a0, a1, (float)(i + 1) / segs);
                var rIn = radius - halfW;
                var rOut = radius + halfW;
                EmitWorldQuadDirect(vh,
                    new Vector3(Mathf.Cos(t0) * rIn, y, Mathf.Sin(t0) * rIn),
                    new Vector3(Mathf.Cos(t0) * rOut, y, Mathf.Sin(t0) * rOut),
                    new Vector3(Mathf.Cos(t1) * rOut, y, Mathf.Sin(t1) * rOut),
                    new Vector3(Mathf.Cos(t1) * rIn, y, Mathf.Sin(t1) * rIn), col);
            }

            var radDir = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            var tanDir = new Vector3(-Mathf.Sin(a1), 0f, Mathf.Cos(a1));
            var idx = vh.currentVertCount;
            vh.AddVert(Project(radDir * radius + tanDir * 0.22f + Vector3.up * y, out _), col, Vector2.zero);
            vh.AddVert(Project(radDir * (radius + 0.14f) - tanDir * 0.02f + Vector3.up * y, out _), col, Vector2.zero);
            vh.AddVert(Project(radDir * (radius - 0.14f) - tanDir * 0.02f + Vector3.up * y, out _), col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
        }

        private void AddBoxButton(Quaternion rot, Vector3 c, Vector3 size, Color col)
        {
            var hx = size.x * 0.5f;
            var hy = size.y * 0.5f;
            var hz = size.z * 0.5f;
            var p000 = c + new Vector3(-hx, -hy, -hz);
            var p100 = c + new Vector3(hx, -hy, -hz);
            var p110 = c + new Vector3(hx, hy, -hz);
            var p010 = c + new Vector3(-hx, hy, -hz);
            var p001 = c + new Vector3(-hx, -hy, hz);
            var p101 = c + new Vector3(hx, -hy, hz);
            var p111 = c + new Vector3(hx, hy, hz);
            var p011 = c + new Vector3(-hx, hy, hz);
            AddChassisQuad(rot, p011, p001, p101, p111, col);
            AddChassisQuad(rot, p010, p011, p111, p110, col);
            AddChassisQuad(rot, p001, p000, p100, p101, col);
            AddChassisQuad(rot, p010, p000, p001, p011, col);
            AddChassisQuad(rot, p111, p101, p100, p110, col);
        }

        private void AddChassisQuad(Quaternion rot, Vector3 la, Vector3 lb, Vector3 lc, Vector3 ld, Color baseColor)
        {
            AddChassisTri(rot, la, lb, lc, baseColor);
            AddChassisTri(rot, la, lc, ld, baseColor);
        }

        private void AddChassisTri(Quaternion rot, Vector3 la, Vector3 lb, Vector3 lc, Color baseColor)
        {
            var wa = rot * la;
            var wb = rot * lb;
            var wc = rot * lc;

            var normal = Vector3.Cross(wb - wa, wc - wa);
            if (normal.sqrMagnitude < 1e-10f) return;
            normal.Normalize();

            var centroid = (wa + wb + wc) / 3f;
            if (Vector3.Dot(normal, CamPos - centroid) <= 0f) return;

            var lit = 0.56f + 0.44f * Mathf.Clamp01(Vector3.Dot(normal, LightDir));
            var sa = Project(wa, out var za);
            var sb = Project(wb, out var zb);
            var sc = Project(wc, out var zc);
            chassisTris.Add(new Tri3D
            {
                A = sa,
                B = sb,
                C = sc,
                Color = Shade(baseColor, lit),
                SortDepth = (za + zb + zc) / 3f,
            });
        }

        private void EmitLocalQuad(VertexHelper vh, Quaternion rot, float y, float x0, float x1, float z0, float z1, Color col)
        {
            EmitWorldQuadDirect(vh,
                rot * new Vector3(x0, y, z0),
                rot * new Vector3(x0, y, z1),
                rot * new Vector3(x1, y, z1),
                rot * new Vector3(x1, y, z0),
                col);
        }

        private void EmitWorldQuadDirect(VertexHelper vh, Vector3 wa, Vector3 wb, Vector3 wc, Vector3 wd, Color col)
        {
            var idx = vh.currentVertCount;
            vh.AddVert(Project(wa, out _), col, Vector2.zero);
            vh.AddVert(Project(wb, out _), col, Vector2.zero);
            vh.AddVert(Project(wc, out _), col, Vector2.zero);
            vh.AddVert(Project(wd, out _), col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }

        private static void EmitTris(VertexHelper vh, List<Tri3D> list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var t = list[i];
                var idx = vh.currentVertCount;
                vh.AddVert(t.A, t.Color, Vector2.zero);
                vh.AddVert(t.B, t.Color, Vector2.zero);
                vh.AddVert(t.C, t.Color, Vector2.zero);
                vh.AddTriangle(idx, idx + 1, idx + 2);
            }
        }

        private Vector2 Project(Vector3 world, out float depth)
        {
            var rel = world - CamPos;
            depth = Mathf.Max(0.2f, Vector3.Dot(rel, camFwd));
            var vx = Vector3.Dot(rel, camRight);
            var vy = Vector3.Dot(rel, camUp);
            return projCenter + new Vector2(vx / depth, vy / depth) * projScale;
        }

        private void AddWorldLine(VertexHelper vh, Vector3 wa, Vector3 wb, float width, Color col)
        {
            var a = Project(wa, out _);
            var b = Project(wb, out _);
            var d = b - a;
            if (d.sqrMagnitude < 1e-4f) return;
            var n = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
            var idx = vh.currentVertCount;
            vh.AddVert(a + n, col, Vector2.zero);
            vh.AddVert(a - n, col, Vector2.zero);
            vh.AddVert(b - n, col, Vector2.zero);
            vh.AddVert(b + n, col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }

        private static Color Shade(Color c, float lit) => new(c.r * lit, c.g * lit, c.b * lit, c.a);
    }
}
