// 画面上的电缆：从悬挂点到插头的一条略带下垂的曲线（二次贝塞尔），和物理计算分开（docs/关卡设计.md 2.8）。
// 下垂方向取重力垂直于电缆的分量；电缆松弛时按抛物线弧长补上下垂；插头运动时中段稍微滞后，看起来有重量。

using UnityEngine;

namespace SignalLost.Prototypes.Level2Shaft
{
    [RequireComponent(typeof(LineRenderer))]
    public sealed class CableLine : MonoBehaviour
    {
        [SerializeField] private CablePendulum pendulum;
        [Tooltip("插头上接电缆的点")]
        [SerializeField] private Transform plugAttach;
        [SerializeField, Range(4, 64)] private int segments = 32;
        [Tooltip("电缆和重力垂直时，中点下垂缆长的多少")]
        [SerializeField, Range(0f, 0.2f)] private float sag = 0.04f;
        [Tooltip("中段跟随插头运动的滞后（秒）")]
        [SerializeField, Range(0f, 0.1f)] private float lag = 0.025f;
        [Tooltip("中段跟随的快慢")]
        [SerializeField, Range(1f, 40f)] private float response = 10f;

        private LineRenderer line;
        private Vector3 bow;

        private void Awake()
        {
            line = GetComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = segments + 1;
        }

        private void LateUpdate()
        {
            if (pendulum == null || plugAttach == null) return;
            var a = pendulum.AnchorPosition;
            var b = plugAttach.position;
            var ab = b - a;
            var len = ab.magnitude;
            if (len < 1e-3f) return;
            var dir = ab / len;

            var g = pendulum.Gravity.normalized;
            var gPerp = g - Vector3.Dot(g, dir) * dir;
            var target = gPerp * (sag * pendulum.CableLength);
            // 松弛：弧长 ≈ d + 8s²/(3d)，反推下垂 s。缆长按物理的插头球心算，不按接线点
            var slack = Mathf.Max(0f, pendulum.CableLength - Vector3.Distance(a, pendulum.Position));
            if (slack > 1e-3f)
            {
                var sagDir = gPerp.sqrMagnitude > 1e-4f ? gPerp.normalized : Vector3.ProjectOnPlane(Vector3.down, dir).normalized;
                target += sagDir * Mathf.Sqrt(3f * len * slack / 8f);
            }
            var v = pendulum.Velocity;
            target -= (v - Vector3.Dot(v, dir) * dir) * lag;
            bow = Vector3.Lerp(bow, target, 1f - Mathf.Exp(-response * Time.deltaTime));

            if (line.positionCount != segments + 1) line.positionCount = segments + 1;
            // 控制点放在中点 + 2 × bow，曲线中点正好偏移 bow
            var c = (a + b) * 0.5f + bow * 2f;
            for (var i = 0; i <= segments; i++)
            {
                var t = (float)i / segments;
                var u = 1f - t;
                line.SetPosition(i, u * u * a + 2f * u * t * c + t * t * b);
            }
        }
    }
}
