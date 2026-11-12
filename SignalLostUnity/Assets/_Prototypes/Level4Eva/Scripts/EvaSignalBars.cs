// 关卡 4 的信号强度条（docs/关卡设计.md 4.6）：贯穿全关，随维修推进逐格恢复。只剩一格时这一格不断闪烁。

using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level4Eva
{
    public sealed class EvaSignalBars : MaskableGraphic
    {
        public int bars = 1;
        public int total = 5;
        public Color empty = new(0.3f, 0.4f, 0.43f, 0.6f);

        private void Update()
        {
            if (bars <= 1) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            var gap = 6f;
            var w = (r.width - gap * (total - 1)) / total;
            var blink = bars <= 1 && Mathf.Repeat(Time.unscaledTime, 0.9f) > 0.55f;
            for (var i = 0; i < total; i++)
            {
                var h = r.height * (0.3f + 0.7f * (i + 1) / total);
                var x = r.xMin + i * (w + gap);
                var lit = i < bars && !(blink && i == 0);
                var col = lit ? (bars <= 1 ? EvaPalette.Bad : bars < total ? EvaPalette.Warn : EvaPalette.Good) : empty;
                var k = vh.currentVertCount;
                vh.AddVert(new Vector2(x, r.yMin), col, Vector2.zero);
                vh.AddVert(new Vector2(x, r.yMin + h), col, Vector2.zero);
                vh.AddVert(new Vector2(x + w, r.yMin + h), col, Vector2.zero);
                vh.AddVert(new Vector2(x + w, r.yMin), col, Vector2.zero);
                vh.AddTriangle(k, k + 1, k + 2);
                vh.AddTriangle(k, k + 2, k + 3);
            }
        }
    }
}
