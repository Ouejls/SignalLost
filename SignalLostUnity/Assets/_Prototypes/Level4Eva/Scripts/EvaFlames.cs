// 关卡 3 的推进器尾焰（docs/关卡设计.md 3.6）：画面边缘的喷射，方向和强度对应当前推进指令，
// 玩家不看姿态球也知道自己在推哪边。喷口在运动方向的反面：往右推进时左边缘喷火。
// 翻滚：顺时针时上边偏左往左喷、下边偏右往右喷（逆时针相反），像机器人背包四角的姿态喷口。

using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level4Eva
{
    public sealed class EvaFlames : MaskableGraphic
    {
        public Vector2 translate;
        public float roll;
        [Tooltip("满量程时火舌伸进画面的长度（像素，参考分辨率）")]
        public float length = 210f;
        public Color core = new(1f, 0.93f, 0.8f, 0.85f);

        private bool wasVisible;

        /// <summary>每帧由 HUD 调用</summary>
        public void Set(Vector2 translateCommand, float rollCommand)
        {
            translate = translateCommand;
            roll = rollCommand;
            var visible = translate.sqrMagnitude > 0.0004f || Mathf.Abs(roll) > 0.02f;
            if (visible || wasVisible) SetVerticesDirty();
            wasVisible = visible;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            var flicker = 0.82f + 0.18f * Mathf.PerlinNoise(Time.unscaledTime * 17f, 0.4f);
            if (translate.x > 0.02f) Plume(vh, new Vector2(r.xMin, r.center.y), Vector2.right, translate.x * flicker, 130f);
            if (translate.x < -0.02f) Plume(vh, new Vector2(r.xMax, r.center.y), Vector2.left, -translate.x * flicker, 130f);
            if (translate.y > 0.02f) Plume(vh, new Vector2(r.center.x, r.yMin), Vector2.up, translate.y * flicker, 160f);
            if (translate.y < -0.02f) Plume(vh, new Vector2(r.center.x, r.yMax), Vector2.down, -translate.y * flicker, 160f);
            var spin = Mathf.Abs(roll) * flicker;
            if (roll > 0.02f)
            {
                Plume(vh, new Vector2(r.xMin + r.width * 0.2f, r.yMax), Vector2.down, spin * 0.7f, 70f);
                Plume(vh, new Vector2(r.xMax - r.width * 0.2f, r.yMin), Vector2.up, spin * 0.7f, 70f);
            }
            else if (roll < -0.02f)
            {
                Plume(vh, new Vector2(r.xMax - r.width * 0.2f, r.yMax), Vector2.down, spin * 0.7f, 70f);
                Plume(vh, new Vector2(r.xMin + r.width * 0.2f, r.yMin), Vector2.up, spin * 0.7f, 70f);
            }
        }

        /// <summary>从边缘点 at 朝画面里（inward）伸出的火舌：外层橙色、内层亮芯</summary>
        private void Plume(VertexHelper vh, Vector2 at, Vector2 inward, float strength, float halfWidth)
        {
            strength = Mathf.Clamp01(strength);
            var tangent = new Vector2(-inward.y, inward.x);
            var len = length * Mathf.Lerp(0.25f, 1f, strength);
            var outer = new Color(color.r, color.g, color.b, color.a * Mathf.Lerp(0.25f, 0.75f, strength));
            var clear = new Color(color.r, color.g, color.b, 0f);
            Fan(vh, at, inward, tangent, halfWidth, len, outer, clear);
            var hot = new Color(core.r, core.g, core.b, core.a * strength);
            Fan(vh, at, inward, tangent, halfWidth * 0.35f, len * 0.55f, hot, new Color(core.r, core.g, core.b, 0f));
        }

        private static void Fan(VertexHelper vh, Vector2 at, Vector2 inward, Vector2 tangent, float halfWidth, float len, Color edge, Color tip)
        {
            var i = vh.currentVertCount;
            vh.AddVert(at - tangent * halfWidth, edge, Vector2.zero);
            vh.AddVert(at + tangent * halfWidth, edge, Vector2.zero);
            vh.AddVert(at + inward * len, tip, Vector2.zero);
            vh.AddVert(at, edge, Vector2.zero);
            vh.AddTriangle(i, i + 3, i + 2);
            vh.AddTriangle(i + 3, i + 1, i + 2);
        }
    }
}
