// 关卡 4 的姿态球（docs/关卡设计.md 4.6）：显示机器人当前的翻滚和平移偏移；抓着结构时显示抓取点，外圈是机械臂可达范围。
// 球上叠一个手机：实线框是手机现在的姿态，半透明的虚像是「把手机摆成这样」。虚像在全游戏里只有这一个含义：
// 步骤 1 引导倾斜和转动方向，30 秒提示时做补偿示范。
//
// 画法：球的上方是机器人自己的「上」。世界的上方（指针）和地平线随机器人翻滚反向转，所以机器人顺时针翻滚时
// 指针逆时针偏。偏移点（画面方向）：抓着结构时是抓取点相对机器人的位置（碰到外圈就脱手），否则是工作位置。
// 外圈虚线圆是机械臂可达范围（抓着结构时高亮）。翻滚不设上限，只有机器人自己 0° 的刻度。
// 手机：倾斜按 x 右、y 前（前倾画在上方）平移，绕屏幕转动按顺时针旋转；手机顶端在左（App 横屏顶端朝左）。

using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level4Eva
{
    public sealed class EvaAttitudeBall : MaskableGraphic
    {
        public float robotRoll;
        public Vector2 offsetView;
        public float reach = 0.45f;
        public bool limitsActive;
        public Vector2 phoneTilt;
        public float phoneSpin;
        public bool phoneVisible = true;
        public bool ghostVisible;
        public Vector2 ghostTilt;
        public float ghostSpin;
        public Color ghostColor = EvaPalette.Info;
        public Color phoneColor = EvaPalette.White;
        [Tooltip("手机倾斜多少度时画到球的边上")]
        public float tiltScale = 30f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * 0.5f - 6f;
            var c = rectTransform.rect.center;
            var line = new Color(color.r, color.g, color.b, 0.85f);
            var faint = new Color(color.r, color.g, color.b, 0.28f);

            Ring(vh, c, r, 2.5f, line, 72);
            // 机械臂可达范围：抓着结构时（抓取点碰到它就脱手）高亮
            DashedRing(vh, c, r * 0.78f, limitsActive ? 2f : 1.5f, limitsActive ? EvaPalette.Warn : faint, 36);

            // 机器人自己的 0°（固定在球上）
            Tick(vh, c, r, 0f, 14f, 3f, line);

            // 世界的「上」和地平线：随机器人翻滚反向转（机器人顺时针翻，它们逆时针转）
            var up = Rot(new Vector2(0f, 1f), robotRoll);
            var right = Rot(new Vector2(1f, 0f), robotRoll);
            var horizon = line;
            Segment(vh, c - right * (r * 0.92f), c - right * (r * 0.32f), 2.5f, horizon);
            Segment(vh, c + right * (r * 0.32f), c + right * (r * 0.92f), 2.5f, horizon);
            var tip = c + up * (r - 3f);
            Triangle(vh, tip, tip - up * 16f + right * 8f, tip - up * 16f - right * 8f, horizon);

            // 工作位置相对机器人的偏移
            var dot = c + Vector2.ClampMagnitude(offsetView / Mathf.Max(0.01f, reach), 1.25f) * (r * 0.78f);
            Disc(vh, dot, 5f, EvaPalette.Good, 14);
            Segment(vh, c + new Vector2(-6f, 0f), c + new Vector2(6f, 0f), 1.5f, faint);
            Segment(vh, c + new Vector2(0f, -6f), c + new Vector2(0f, 6f), 1.5f, faint);

            if (ghostVisible) Phone(vh, c, r, ghostTilt, ghostSpin, new Color(ghostColor.r, ghostColor.g, ghostColor.b, 0.35f), true);
            if (phoneVisible) Phone(vh, c, r, phoneTilt, phoneSpin, phoneColor, false);
        }

        private void Phone(VertexHelper vh, Vector2 c, float r, Vector2 tilt, float spinCW, Color col, bool filled)
        {
            var center = c + Vector2.ClampMagnitude(tilt / Mathf.Max(1f, tiltScale), 1f) * (r * 0.55f);
            var w = r * 0.46f;
            var h = r * 0.24f;
            // 倾斜的那一边稍微变窄，看起来像手机朝那边倒
            var lean = Vector2.ClampMagnitude(tilt / Mathf.Max(1f, tiltScale), 1f);
            var corners = new[]
            {
                new Vector2(-w, -h) * (1f - 0.12f * Mathf.Max(0f, -lean.x)) * (1f - 0.12f * Mathf.Max(0f, -lean.y)),
                new Vector2(-w, h) * (1f - 0.12f * Mathf.Max(0f, -lean.x)) * (1f - 0.12f * Mathf.Max(0f, lean.y)),
                new Vector2(w, h) * (1f - 0.12f * Mathf.Max(0f, lean.x)) * (1f - 0.12f * Mathf.Max(0f, lean.y)),
                new Vector2(w, -h) * (1f - 0.12f * Mathf.Max(0f, lean.x)) * (1f - 0.12f * Mathf.Max(0f, -lean.y)),
            };
            for (var i = 0; i < 4; i++) corners[i] = center + Rot(corners[i], -spinCW);
            if (filled) Quad(vh, corners[0], corners[1], corners[2], corners[3], col);
            for (var i = 0; i < 4; i++) Segment(vh, corners[i], corners[(i + 1) % 4], filled ? 1.5f : 2.5f, new Color(col.r, col.g, col.b, filled ? 0.9f : col.a));
            // 顶端（左边）的听筒
            var top = center + Rot(new Vector2(-w * 0.82f, 0f), -spinCW);
            Disc(vh, top, 3f, new Color(col.r, col.g, col.b, 0.95f), 10);
        }

        /// <summary>逆时针转 deg 度（UI 坐标 y 向上）</summary>
        private static Vector2 Rot(Vector2 v, float deg)
        {
            var a = deg * Mathf.Deg2Rad;
            var cos = Mathf.Cos(a);
            var sin = Mathf.Sin(a);
            return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
        }

        private static void Tick(VertexHelper vh, Vector2 c, float r, float degCW, float length, float width, Color col)
        {
            var d = Rot(new Vector2(0f, 1f), -degCW);
            Segment(vh, c + d * r, c + d * (r - length), width, col);
        }

        private static void Ring(VertexHelper vh, Vector2 c, float r, float width, Color col, int segments)
        {
            for (var i = 0; i < segments; i++)
            {
                var a = i * Mathf.PI * 2f / segments;
                var b = (i + 1) * Mathf.PI * 2f / segments;
                Segment(vh, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, c + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r, width, col);
            }
        }

        private static void DashedRing(VertexHelper vh, Vector2 c, float r, float width, Color col, int segments)
        {
            for (var i = 0; i < segments; i += 2)
            {
                var a = i * Mathf.PI * 2f / segments;
                var b = (i + 1) * Mathf.PI * 2f / segments;
                Segment(vh, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, c + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r, width, col);
            }
        }

        private static void Disc(VertexHelper vh, Vector2 c, float r, Color col, int segments)
        {
            var start = vh.currentVertCount;
            vh.AddVert(c, col, Vector2.zero);
            for (var i = 0; i <= segments; i++)
            {
                var a = i * Mathf.PI * 2f / segments;
                vh.AddVert(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, col, Vector2.zero);
                if (i > 0) vh.AddTriangle(start, start + i, start + i + 1);
            }
        }

        private static void Segment(VertexHelper vh, Vector2 a, Vector2 b, float width, Color col)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            var n = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
            Quad(vh, a - n, a + n, b + n, b - n, col);
        }

        private static void Triangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color col)
        {
            var i = vh.currentVertCount;
            vh.AddVert(a, col, Vector2.zero);
            vh.AddVert(b, col, Vector2.zero);
            vh.AddVert(c, col, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
        }

        private static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col)
        {
            var i = vh.currentVertCount;
            vh.AddVert(a, col, Vector2.zero);
            vh.AddVert(b, col, Vector2.zero);
            vh.AddVert(c, col, Vector2.zero);
            vh.AddVert(d, col, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
