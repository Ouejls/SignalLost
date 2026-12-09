using SignalLost.Core.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    /// <summary>The arrow starts at screen center. The diamond sits on the target bearing around it.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ArkBurnDirectionGraphic : MaskableGraphic
    {
        private static readonly Color32 Outline = new(10, 20, 27, 240);
        private static readonly Vector2[] Corners = { Vector2.up, Vector2.right, Vector2.down, Vector2.left };
        private const float BearingRadius = 170f;
        private Vector2 velocity, targetBearing;

        public void Present(Vector2 angularVelocity, Vector2 bearing)
        {
            if (velocity == angularVelocity && targetBearing == bearing) return;
            velocity = angularVelocity;
            targetBearing = bearing;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var center = rectTransform.rect.center;
            float speed = velocity.magnitude;
            if (speed >= .15f)
            {
                var axis = velocity / speed;
                var length = Mathf.Lerp(27f, 72f, Mathf.Clamp01(speed / 28f));
                var tip = center + axis * length;
                Arrow(mesh, center - axis * 1.6f, tip + axis * 2.5f, axis, 4.5f, 11.5f, 18.5f, Outline);
                Arrow(mesh, center, tip, axis, 2.8f, 8.7f, 15f, CoreHud.Cyan);
            }
            if (targetBearing.sqrMagnitude > .0001f)
            {
                var target = center + targetBearing.normalized * BearingRadius;
                Diamond(mesh, target, 19f, 10f, Outline);
                Diamond(mesh, target, 17f, 12f, CoreHud.Amber);
            }
        }

        private static void Arrow(VertexHelper mesh, Vector2 tail, Vector2 tip, Vector2 axis,
            float shaftWidth, float headWidth, float headLength, Color32 tint)
        {
            var side = Vector2.Perpendicular(axis);
            var neck = tip - axis * headLength;
            int first = mesh.currentVertCount;
            mesh.AddVert(tail + side * shaftWidth, tint, Vector2.zero);
            mesh.AddVert(neck + side * shaftWidth, tint, Vector2.zero);
            mesh.AddVert(neck - side * shaftWidth, tint, Vector2.zero);
            mesh.AddVert(tail - side * shaftWidth, tint, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
            mesh.AddVert(neck + side * headWidth, tint, Vector2.zero);
            mesh.AddVert(tip, tint, Vector2.zero);
            mesh.AddVert(neck - side * headWidth, tint, Vector2.zero);
            mesh.AddTriangle(first + 4, first + 5, first + 6);
        }

        private static void Diamond(VertexHelper mesh, Vector2 center, float outer, float inner, Color32 tint)
        {
            int first = mesh.currentVertCount;
            foreach (var corner in Corners)
            {
                mesh.AddVert(center + corner * outer, tint, Vector2.zero);
                mesh.AddVert(center + corner * inner, tint, Vector2.zero);
            }
            for (int i = 0; i < Corners.Length; i++)
            {
                int a = first + 2 * i, b = first + 2 * ((i + 1) % Corners.Length);
                mesh.AddTriangle(a, b, b + 1);
                mesh.AddTriangle(a, b + 1, a + 1);
            }
        }
    }
}
