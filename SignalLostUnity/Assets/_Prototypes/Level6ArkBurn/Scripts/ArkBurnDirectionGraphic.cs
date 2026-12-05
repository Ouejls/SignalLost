using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    /// <summary>A directional chevron; its pivot follows the actual target bearing.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ArkBurnDirectionGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            foreach (var p in new[] { new Vector2(-19, -7), new Vector2(0, 17), new Vector2(19, -7),
                         new Vector2(19, -22), new Vector2(0, 2), new Vector2(-19, -22) })
                vh.AddVert(p, color, Vector2.zero);
            vh.AddTriangle(0, 1, 4); vh.AddTriangle(0, 4, 5);
            vh.AddTriangle(1, 2, 3); vh.AddTriangle(1, 3, 4);
        }
    }
}
