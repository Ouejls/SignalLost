// 横穿竖井的管道：插头按「球体对胶囊体」和它碰撞（依据 docs/关卡设计.md 2.4）。
// 胶囊体的轴沿物体本地 y 轴，长度 2 × halfLength，以物体位置为中点（和 Unity 的 Cylinder 一致）。

using UnityEngine;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class ShaftPipe : MonoBehaviour
    {
        [SerializeField, Min(0.05f)] private float radius = 0.8f;
        [SerializeField, Min(0.1f)] private float halfLength = 15f;
        [Tooltip("碰撞反弹系数：法向速度反向后乘以它")]
        [SerializeField, Range(0f, 1f)] private float bounce = 0.5f;

        public float Radius => radius;
        public float Bounce => bounce;
        public Vector3 A => transform.position - transform.up * halfLength;
        public Vector3 B => transform.position + transform.up * halfLength;

        /// <summary>点 p 到管道轴线（线段）的最近点</summary>
        public Vector3 ClosestOnAxis(Vector3 p)
        {
            var a = A;
            var ab = B - a;
            var t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
            return a + ab * t;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.6f);
            Gizmos.DrawLine(A, B);
            Gizmos.DrawWireSphere(A, radius);
            Gizmos.DrawWireSphere(B, radius);
        }
    }
}
