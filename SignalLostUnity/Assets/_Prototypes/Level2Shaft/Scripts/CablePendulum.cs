// 关卡 2 的主供电缆：球面摆（依据 docs/关卡设计.md 2.2、2.4、2.8）。
//
// 不用 joint 链：插头是一个质点，自己积分速度和位置，再把位置约束回缆长。电缆只能拉不能推，
// 插头撞到东西弹向悬挂点时电缆松弛、自由飞行，重新绷紧时去掉向外的速度。
// 每帧按固定子步长积分（默认 400Hz）：插头最快约 100 m/s，每步不到 0.25 m，穿不过管道和插座外壳。
// 重力方向由 ShaftTilt 的偏转决定（以主画面镜头的水平朝向为参照），大小按目标周期反推：g = 4π²L / T²。
// 直线摆、圆锥摆、共振都是同一个方程自然产生的，这里没有区分它们的逻辑。

using System;
using System.Collections.Generic;
using UnityEngine;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class CablePendulum : MonoBehaviour
    {
        public enum Mode
        {
            /// <summary>自由摆动</summary>
            Free,
            /// <summary>被插座吸住、正在插进去</summary>
            Docking,
            /// <summary>插在插座里</summary>
            Locked,
            /// <summary>从插座弹出、回到中央</summary>
            Returning,
        }

        /// <summary>一次撞击。Obstacle 为 null 表示竖井墙壁，否则是 ShaftPipe 或 ShaftSocket</summary>
        public struct Hit
        {
            public Vector3 Point;
            public Vector3 Normal;
            /// <summary>撞击时的法向速度（米/秒）</summary>
            public float Speed;
            public Component Obstacle;
        }

        [Header("场景引用")]
        [Tooltip("悬挂点（舱顶中央），竖井的轴线也穿过它")]
        [SerializeField] private Transform anchor;
        [Tooltip("插头模型：原点在碰撞球心，本地 +y 指向电缆")]
        [SerializeField] private Transform plug;
        [Tooltip("主画面镜头：倾斜方向以它的水平朝向为参照")]
        [SerializeField] private Transform viewReference;
        [SerializeField] private ShaftTilt tilt;
        [SerializeField] private ShaftPipe[] pipes = Array.Empty<ShaftPipe>();
        [SerializeField] private ShaftSocket[] sockets = Array.Empty<ShaftSocket>();

        [Header("电缆")]
        [Tooltip("缆长（米）")]
        [SerializeField, Min(1f)] private float cableLength = 20f;
        [Tooltip("目标摆动周期（秒），用来反推重力大小")]
        [SerializeField, Min(0.3f)] private float targetPeriod = 1.8f;
        [Tooltip("阻尼（1/秒）：太小会停不下来，太大泵不起来")]
        [SerializeField, Min(0f)] private float damping = 0.8f;
        [Tooltip("插头碰撞球半径（米）")]
        [SerializeField, Min(0.05f)] private float plugRadius = 0.6f;

        [Header("碰撞")]
        [Tooltip("竖井内壁半径（米），轴线穿过悬挂点")]
        [SerializeField, Min(1f)] private float wallRadius = 19.5f;
        [SerializeField, Range(0f, 1f)] private float wallBounce = 0.4f;
        [SerializeField, Range(0f, 1f)] private float housingBounce = 0.5f;
        [Tooltip("滑动摩擦：每次碰撞按法向冲量削减切向速度")]
        [SerializeField, Range(0f, 1f)] private float friction = 0.2f;
        [Tooltip("法向速度超过它（米/秒）才算一次撞击事件（火花、声音）")]
        [SerializeField, Min(0f)] private float reportSpeed = 4f;
        [Tooltip("撞上插座外壳后多久之内不能捕获（秒），避免弹开的同时又被吸住")]
        [SerializeField, Min(0f)] private float captureCooldown = 0.35f;

        [Header("积分与动画")]
        [SerializeField, Range(60, 2000)] private int substepsPerSecond = 400;
        [Tooltip("插头升高超过这么多（米）再回落，算一次「摆到最高点」")]
        [SerializeField, Min(0.05f)] private float peakRise = 1f;
        [SerializeField, Min(0.01f)] private float dockDuration = 0.18f;

        public event Action<Hit> Bounced;
        public event Action<ShaftSocket> Captured;
        /// <summary>进入当前目标插座的捕获区但没被捕获（太快或角度不对）；每次进入只报一次</summary>
        public event Action<ShaftSocket, ShaftSocket.Verdict> Rejected;
        /// <summary>摆到最高点；参数为这次摆动升高了多少米</summary>
        public event Action<float> SwingPeak;

        public Mode Current { get; private set; }
        public Vector3 Position => position;
        public Vector3 Velocity => velocity;
        /// <summary>当前重力（世界坐标，含大小）</summary>
        public Vector3 Gravity { get; private set; } = Vector3.down;
        public float GravityMagnitude => 4f * Mathf.PI * Mathf.PI * cableLength / (targetPeriod * targetPeriod);
        public float CableLength => cableLength;
        public float TargetPeriod => targetPeriod;
        public float WallRadius => wallRadius;
        public float PlugRadius => plugRadius;
        public Vector3 AnchorPosition => anchor.position;
        public Vector3 RestPosition => anchor.position + Vector3.down * cableLength;
        public IReadOnlyList<ShaftPipe> Pipes => pipes;
        public IReadOnlyList<ShaftSocket> Sockets => sockets;
        public ShaftTilt Tilt => tilt;
        /// <summary>只有这个插座会捕获插头，其他插座只是障碍物</summary>
        public ShaftSocket ActiveTarget { get; set; }
        public ShaftSocket LockedSocket { get; private set; }
        /// <summary>插头偏离竖直向下的角度（度）</summary>
        public float SwingAngle => Vector3.Angle(position - anchor.position, Vector3.down);
        /// <summary>主画面镜头的水平前方、右方（雷达和倾斜方向都以它为参照）</summary>
        public Vector3 ViewForward
        {
            get
            {
                var f = viewReference != null ? Vector3.ProjectOnPlane(viewReference.forward, Vector3.up) : Vector3.forward;
                return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            }
        }
        public Vector3 ViewRight => Vector3.Cross(Vector3.up, ViewForward);

        private Vector3 position;
        private Vector3 velocity;
        private float accumulator;
        private float simTime;
        private float noCaptureUntil;
        private bool rejectedInside;
        private bool rising;
        private float peakY;
        private float troughY;
        private float animT;
        private Vector3 animFrom;
        private Quaternion animFromRotation;
        private float returnDuration;

        private void Awake() => ResetToRest();

        /// <summary>插头回到悬挂点正下方、静止（重置关卡时用）</summary>
        public void ResetToRest()
        {
            Current = Mode.Free;
            LockedSocket = null;
            position = RestPosition;
            velocity = Vector3.zero;
            accumulator = 0f;
            noCaptureUntil = 0f;
            rejectedInside = false;
            rising = false;
            peakY = troughY = position.y;
            ApplyPlugTransform(1f);
        }

        /// <summary>直接把插头送进插座（工作人员跳过步骤时用）</summary>
        public void ForceCapture(ShaftSocket socket)
        {
            if (socket == null || Current == Mode.Docking || Current == Mode.Locked) return;
            BeginDock(socket);
        }

        /// <summary>插头从插座弹出，用 duration 秒回到中央，然后恢复自由摆动</summary>
        public void Eject(float duration)
        {
            if (Current != Mode.Locked && Current != Mode.Docking) return;
            Current = Mode.Returning;
            LockedSocket = null;
            animT = 0f;
            animFrom = position;
            animFromRotation = plug != null ? plug.rotation : Quaternion.identity;
            returnDuration = Mathf.Max(0.1f, duration);
            velocity = Vector3.zero;
        }

        private void Update()
        {
            UpdateGravity();
            var dt = Time.deltaTime;
            switch (Current)
            {
                case Mode.Free:
                    var h = 1f / substepsPerSecond;
                    // 卡顿时最多补 0.1 秒，避免一次算太多步
                    accumulator = Mathf.Min(accumulator + dt, 0.1f);
                    while (accumulator >= h && Current == Mode.Free)
                    {
                        accumulator -= h;
                        Step(h);
                    }
                    ApplyPlugTransform(1f - Mathf.Exp(-20f * dt));
                    break;
                case Mode.Docking:
                    animT = Mathf.Min(1f, animT + dt / dockDuration);
                    position = Vector3.Lerp(animFrom, LockedSocket.DockPosition, Smooth(animT));
                    if (plug != null)
                        plug.SetPositionAndRotation(position, Quaternion.Slerp(animFromRotation, DockRotation(LockedSocket), Smooth(animT)));
                    if (animT >= 1f) Current = Mode.Locked;
                    break;
                case Mode.Locked:
                    break;
                case Mode.Returning:
                    animT = Mathf.Min(1f, animT + dt / returnDuration);
                    var s = Smooth(animT);
                    var from = animFrom - anchor.position;
                    var dir = Vector3.Slerp(from.normalized, Vector3.down, s);
                    position = anchor.position + dir * Mathf.Lerp(from.magnitude, cableLength, s);
                    if (plug != null)
                        plug.SetPositionAndRotation(position, Quaternion.Slerp(animFromRotation, HangRotation(), s));
                    if (animT >= 1f)
                    {
                        Current = Mode.Free;
                        velocity = Vector3.zero;
                        accumulator = 0f;
                        rising = false;
                        peakY = troughY = position.y;
                    }
                    break;
            }
        }

        private void UpdateGravity()
        {
            var d = tilt != null ? tilt.Deflection : Vector2.zero;
            var angle = d.magnitude * Mathf.Deg2Rad;
            var dir = Vector3.down;
            if (angle > 1e-5f)
            {
                var horizontal = (ViewRight * d.x + ViewForward * d.y) / d.magnitude;
                dir = Vector3.down * Mathf.Cos(angle) + horizontal * Mathf.Sin(angle);
            }
            Gravity = dir * GravityMagnitude;
        }

        private void Step(float h)
        {
            simTime += h;
            velocity += Gravity * h;
            velocity *= Mathf.Exp(-damping * h);
            position += velocity * h;

            if (ActiveTarget != null && simTime >= noCaptureUntil)
            {
                var verdict = ActiveTarget.Judge(position, velocity);
                if (verdict == ShaftSocket.Verdict.Captured)
                {
                    BeginDock(ActiveTarget);
                    return;
                }
                if (verdict == ShaftSocket.Verdict.Outside) rejectedInside = false;
                else if (!rejectedInside)
                {
                    rejectedInside = true;
                    Rejected?.Invoke(ActiveTarget, verdict);
                }
            }

            CollideWall();
            foreach (var pipe in pipes)
                if (pipe != null) CollidePipe(pipe);
            foreach (var socket in sockets)
                if (socket != null) CollideHousing(socket);
            Constrain();
            TrackPeak();
        }

        private void CollideWall()
        {
            var rel = position - anchor.position;
            rel.y = 0f;
            var r = rel.magnitude;
            var limit = wallRadius - plugRadius;
            if (r <= limit || r < 1e-5f) return;
            Resolve(-rel / r, r - limit, wallBounce, null);
        }

        private void CollidePipe(ShaftPipe pipe)
        {
            var d = position - pipe.ClosestOnAxis(position);
            var dist = d.magnitude;
            var min = pipe.Radius + plugRadius;
            if (dist >= min) return;
            var n = dist > 1e-5f ? d / dist : (velocity.sqrMagnitude > 1e-6f ? -velocity.normalized : Vector3.up);
            Resolve(n, min - dist, pipe.Bounce, pipe);
        }

        private void CollideHousing(ShaftSocket socket)
        {
            socket.Housing(out var center, out var rotation, out var half);
            var local = Quaternion.Inverse(rotation) * (position - center);
            var clamped = new Vector3(
                Mathf.Clamp(local.x, -half.x, half.x),
                Mathf.Clamp(local.y, -half.y, half.y),
                Mathf.Clamp(local.z, -half.z, half.z));
            Vector3 normal;
            float depth;
            if (clamped != local)
            {
                var diff = local - clamped;
                var dist = diff.magnitude;
                if (dist >= plugRadius) return;
                normal = rotation * (diff / dist);
                depth = plugRadius - dist;
            }
            else
            {
                // 球心已经在盒子里：从穿透最浅的那个面推出去
                var gaps = new Vector3(half.x - Mathf.Abs(local.x), half.y - Mathf.Abs(local.y), half.z - Mathf.Abs(local.z));
                var axis = gaps.x < gaps.y ? (gaps.x < gaps.z ? 0 : 2) : (gaps.y < gaps.z ? 1 : 2);
                var n = Vector3.zero;
                n[axis] = local[axis] >= 0f ? 1f : -1f;
                normal = rotation * n;
                depth = gaps[axis] + plugRadius;
            }
            var impact = Resolve(normal, depth, housingBounce, socket);
            if (socket == ActiveTarget) noCaptureUntil = simTime + captureCooldown;
            if (impact >= reportSpeed) socket.FlashReject();
        }

        /// <summary>沿法线 n 推出 depth，法向速度反弹并乘以 bounce，切向按摩擦削减；返回撞击的法向速度</summary>
        private float Resolve(Vector3 n, float depth, float bounce, Component obstacle)
        {
            position += n * depth;
            var vn = Vector3.Dot(velocity, n);
            if (vn >= 0f) return 0f;
            var impact = -vn;
            var tangential = velocity - vn * n;
            var vt = tangential.magnitude;
            if (vt > 1e-5f) tangential *= Mathf.Max(0f, 1f - friction * (1f + bounce) * impact / vt);
            velocity = tangential + n * (impact * bounce);
            if (impact >= reportSpeed)
                Bounced?.Invoke(new Hit { Point = position - n * plugRadius, Normal = n, Speed = impact, Obstacle = obstacle });
            return impact;
        }

        private void Constrain()
        {
            var d = position - anchor.position;
            var len = d.magnitude;
            if (len <= cableLength) return;
            var dir = d / len;
            position = anchor.position + dir * cableLength;
            var vr = Vector3.Dot(velocity, dir);
            if (vr > 0f) velocity -= vr * dir;
        }

        private void TrackPeak()
        {
            var y = position.y;
            if (rising)
            {
                if (y > peakY) peakY = y;
                else if (peakY - y > 0.02f)
                {
                    if (peakY - troughY >= peakRise) SwingPeak?.Invoke(peakY - troughY);
                    rising = false;
                    troughY = y;
                }
            }
            else
            {
                if (y < troughY) troughY = y;
                else if (y - troughY > 0.02f)
                {
                    rising = true;
                    peakY = y;
                }
            }
        }

        private void BeginDock(ShaftSocket socket)
        {
            Current = Mode.Docking;
            LockedSocket = socket;
            animT = 0f;
            animFrom = position;
            animFromRotation = plug != null ? plug.rotation : Quaternion.identity;
            velocity = Vector3.zero;
            rejectedInside = false;
            Debug.Log($"[L2] {socket.DisplayName} 捕获插头");
            Captured?.Invoke(socket);
        }

        private void ApplyPlugTransform(float rotationBlend)
        {
            if (plug == null) return;
            plug.SetPositionAndRotation(position, Quaternion.Slerp(plug.rotation, HangRotation(), rotationBlend));
        }

        /// <summary>自由悬挂时插头顶端朝向悬挂点</summary>
        private Quaternion HangRotation()
        {
            var up = anchor.position - position;
            return up.sqrMagnitude > 1e-6f ? Quaternion.FromToRotation(Vector3.up, up.normalized) : Quaternion.identity;
        }

        /// <summary>插好时插头的插脚（本地 -y）朝向插入方向</summary>
        private static Quaternion DockRotation(ShaftSocket socket) => Quaternion.FromToRotation(Vector3.up, -socket.InsertDirection);

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        private void OnDrawGizmosSelected()
        {
            if (anchor == null) return;
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.25f);
            Gizmos.DrawWireSphere(anchor.position, cableLength);
            Gizmos.color = new Color(1f, 1f, 1f, 0.4f);
            const int n = 64;
            for (var i = 0; i < n; i++)
            {
                var a0 = i * Mathf.PI * 2f / n;
                var a1 = (i + 1) * Mathf.PI * 2f / n;
                var y = anchor.position.y - cableLength;
                Gizmos.DrawLine(
                    new Vector3(anchor.position.x + Mathf.Cos(a0) * wallRadius, y, anchor.position.z + Mathf.Sin(a0) * wallRadius),
                    new Vector3(anchor.position.x + Mathf.Cos(a1) * wallRadius, y, anchor.position.z + Mathf.Sin(a1) * wallRadius));
            }
        }
    }
}
