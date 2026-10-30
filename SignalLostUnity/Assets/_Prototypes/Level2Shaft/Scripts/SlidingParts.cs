// 平台上散落的小零件：跟着竖井的重力方向滑动，让玩家一倾斜手机就看到重力变了（docs/关卡设计.md 2.3 步骤 1）。
// 零件用 Unity 物理（子物体上的 Rigidbody），关掉自带重力，按电缆的重力方向施加加速度。
// 大小另取：电缆为了凑摆动周期，重力约 25g，零件按这个算会直接飞出去，所以只借方向。

using UnityEngine;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class SlidingParts : MonoBehaviour
    {
        [SerializeField] private CablePendulum pendulum;
        [Tooltip("作用在零件上的重力大小（米/秒²）")]
        [SerializeField, Min(0f)] private float gravity = 9.81f;

        /// <summary>零件的平均滑动速度（米/秒），用来调摩擦声的音量</summary>
        public float SlideSpeed { get; private set; }

        private Rigidbody[] bodies;
        private Pose[] initial;

        private void Awake()
        {
            bodies = GetComponentsInChildren<Rigidbody>();
            initial = new Pose[bodies.Length];
            for (var i = 0; i < bodies.Length; i++)
            {
                bodies[i].useGravity = false;
                initial[i] = new Pose(bodies[i].position, bodies[i].rotation);
            }
        }

        public void ResetParts()
        {
            if (bodies == null) return;
            for (var i = 0; i < bodies.Length; i++)
            {
                bodies[i].position = initial[i].position;
                bodies[i].rotation = initial[i].rotation;
                bodies[i].transform.SetPositionAndRotation(initial[i].position, initial[i].rotation);
                bodies[i].linearVelocity = Vector3.zero;
                bodies[i].angularVelocity = Vector3.zero;
            }
        }

        private void FixedUpdate()
        {
            if (pendulum == null || bodies == null) return;
            var g = pendulum.Gravity.normalized * gravity;
            var speed = 0f;
            foreach (var body in bodies)
            {
                body.AddForce(g, ForceMode.Acceleration);
                var v = body.linearVelocity;
                speed += new Vector2(v.x, v.z).magnitude;
            }
            SlideSpeed = bodies.Length > 0 ? speed / bodies.Length : 0f;
        }
    }
}
