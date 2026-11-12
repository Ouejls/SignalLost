// 关卡 4 的两种线框图形：画面中央的对位框（四个角标），以及机械爪的准星。

using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level4Eva
{
    public sealed class EvaFrameGraphic : MaskableGraphic
    {
        public enum Shape { Brackets, Reticle }

        public Shape shape = Shape.Brackets;
        public float thickness = 3f;
        [Tooltip("角标的长度占边长的比例")]
        public float corner = 0.28f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            if (shape == Shape.Brackets)
            {
                var lx = r.width * corner;
                var ly = r.height * corner;
                foreach (var sx in new[] { -1f, 1f })
                foreach (var sy in new[] { -1f, 1f })
                {
                    var p = new Vector2(sx > 0 ? r.xMax : r.xMin, sy > 0 ? r.yMax : r.yMin);
                    Bar(vh, p, p + new Vector2(-sx * lx, 0f));
                    Bar(vh, p, p + new Vector2(0f, -sy * ly));
                }
                // 中心十字
                var c = r.center;
                Bar(vh, c + new Vector2(-10f, 0f), c + new Vector2(10f, 0f));
                Bar(vh, c + new Vector2(0f, -10f), c + new Vector2(0f, 10f));
            }
            else
            {
                var c = r.center;
                var outer = Mathf.Min(r.width, r.height) * 0.5f;
                for (var i = 0; i < 4; i++)
                {
                    var a = i * Mathf.PI * 0.5f;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    Bar(vh, c + d * (outer * 0.45f), c + d * outer);
                }
            }
        }

        private void Bar(VertexHelper vh, Vector2 a, Vector2 b)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            var n = new Vector2(-d.y, d.x).normalized * (thickness * 0.5f);
            var i = vh.currentVertCount;
            vh.AddVert(a - n, color, Vector2.zero);
            vh.AddVert(a + n, color, Vector2.zero);
            vh.AddVert(b + n, color, Vector2.zero);
            vh.AddVert(b - n, color, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
