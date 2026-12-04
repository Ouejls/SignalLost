// 关卡 3 的机器人：3 个自由度（画面平面内的 2 个平移 + 翻滚），自己积分；用物理查询阻挡站体穿透。
//
// 坐标：面板在世界 z = 0 平面上、正面朝 -z；机器人在 z = -distance 处朝 +z 看。面板平面坐标 x 右、y 上
//   （机器人正对面板时看到的方向），工作位置是 (0, 0)、翻滚 0。
// Roll：机器人自己看出去的顺时针翻滚（度）。机器人顺时针翻滚时，画面里的世界逆时针转。
// 机器人画面坐标（local，x 右、y 上）→ 面板平面坐标：Position + RotCW(local, Roll)。
//
// 推进器是速度控制（3.2）：指令 × 最大速度是目标速度，实际速度按时间常数一阶逼近；指令为 0 时自动阻尼停住。
// 推进器全程走 Fly，抓着结构时也一样，不锁任何方向；手的反作用由关卡直接 Displace / RotateAbout。
// 没有吸附和自动回正：机器人只被推进器和反作用移动。

using UnityEngine;

namespace SignalLost.Prototypes.Level4Eva
{
    // 在关卡逻辑（EvaLevel，-30）之后更新摄像机，同一帧里的推进和反作用当帧就能看到
    [DefaultExecutionOrder(20)]
    public sealed class EvaRobot : MonoBehaviour
    {
        [Tooltip("摄像机到面板的距离（米）")]
        [SerializeField] private float distance = 2.8f;

        [Header("自由飞行（4.8）")]
        [Tooltip("平移推进满量程时的速度（米/秒）")]
        public float maxSpeed = 0.45f;
        [Tooltip("翻滚推进满量程时的角速度（度/秒）：上限压低，翻滚只用来慢慢修正姿态，也降低晕动")]
        public float maxRollRate = 15f;
        [Tooltip("速度逼近目标的时间常数（秒），越大越「飘」")]
        public float velocityTau = 0.3f;
        [Tooltip("自由飞行的活动范围（米，相对工作位置），防止飞丢")]
        public Vector2 flightHalfSize = new(2.4f, 2.0f);

        [Header("站体碰撞")]
        public Transform stationCollisionRoot;
        [SerializeField] private float collisionRadius = .35f;

        [Header("晃动")]
        [SerializeField] private float shakeDecay = 4f;

        public float Distance => distance;
        /// <summary>面板平面上的位置（米），工作位置为 (0, 0)</summary>
        public Vector2 Position { get; private set; }
        /// <summary>顺时针翻滚（度，机器人自己看出去），不折回</summary>
        public float Roll { get; private set; }
        /// <summary>机器人画面坐标里的速度（米/秒）</summary>
        public Vector2 Velocity { get; private set; }
        /// <summary>顺时针翻滚角速度（度/秒）</summary>
        public float RollRate { get; private set; }
        /// <summary>翻滚折回到 (−180, 180]</summary>
        public float RollWrapped => Mathf.DeltaAngle(0f, Roll);

        private float shake;
        private Vector2 shakeOffset;
        private float shakeRoll;

        /// <summary>面板平面里的向量顺时针转 deg 度（从机器人这一侧看）</summary>
        public static Vector2 RotCW(Vector2 v, float deg)
        {
            var a = deg * Mathf.Deg2Rad;
            var c = Mathf.Cos(a);
            var s = Mathf.Sin(a);
            return new Vector2(v.x * c + v.y * s, -v.x * s + v.y * c);
        }

        /// <summary>机器人画面坐标 → 面板平面坐标</summary>
        public Vector2 ToWorld(Vector2 local) => Position + RotCW(local, Roll);

        /// <summary>面板平面坐标 → 机器人画面坐标</summary>
        public Vector2 ToLocal(Vector2 world) => RotCW(world - Position, -Roll);

        public void SetPose(Vector2 position, float roll)
        {
            Position = position;
            Roll = roll;
            Velocity = Vector2.zero;
            RollRate = 0f;
            shake = 0f;
            Apply();
        }

        /// <summary>自由飞行一步：平移指令 × 最大速度、翻滚指令 × 最大角速度是目标，实际速度一阶逼近。
        /// pivot 给出时（抓着结构）翻滚绕这一点转，不绕自己的中心。返回这一步平移推进带来的位移（面板平面，不含绕点转的部分）</summary>
        public Vector2 Fly(Vector2 command, float rollCommand, float dt, Vector2? pivot = null, float assistance = 0f)
        {
            if (dt <= 0f) return Vector2.zero;
            var start = Position;
            // Extra braking acts near neutral. Full thrust and commanded top speed stay player-controlled.
            var decay = dt / Mathf.Max(.01f, velocityTau);
            var brake = 1.8f * assistance;
            var linearBlend = 1f - Mathf.Exp(-decay * (1f + brake * (1f - Mathf.Clamp01(command.magnitude))));
            var rollBlend = 1f - Mathf.Exp(-decay * (1f + brake * (1f - Mathf.Clamp01(Mathf.Abs(rollCommand)))));
            Velocity = Vector2.Lerp(Velocity, Vector2.ClampMagnitude(command, 1f) * maxSpeed, linearBlend);
            RollRate = Mathf.Lerp(RollRate, Mathf.Clamp(rollCommand, -1f, 1f) * maxRollRate, rollBlend);
            var next = Position + RotCW(Velocity, Roll) * dt;
            var clamped = new Vector2(Mathf.Clamp(next.x, -flightHalfSize.x, flightHalfSize.x), Mathf.Clamp(next.y, -flightHalfSize.y, flightHalfSize.y));
            if (clamped != next)
            {
                // 撞到活动范围的边：去掉朝外的速度
                var push = RotCW(clamped - next, -Roll);
                var v = Velocity;
                if (Mathf.Abs(push.x) > 1e-6f && Mathf.Sign(push.x) != Mathf.Sign(v.x)) v.x = 0f;
                if (Mathf.Abs(push.y) > 1e-6f && Mathf.Sign(push.y) != Mathf.Sign(v.y)) v.y = 0f;
                Velocity = v;
            }
            MoveTo(clamped);
            var turn = RollRate * dt;
            Roll += turn;
            var moved = Position - start;
            if (pivot.HasValue) MoveTo(pivot.Value + RotCW(Position - pivot.Value, turn));
            return moved;
        }

        /// <summary>被机械臂拽住：把位置挪到 position，去掉还在往外跑的那部分速度</summary>
        public void HoldBack(Vector2 position)
        {
            var start=Position;
            MoveTo(position);
            var correction = RotCW(Position - start, -Roll);
            if (correction.sqrMagnitude < 1e-12f) return;
            var n = correction.normalized;
            var outward = Vector2.Dot(Velocity, n);
            if (outward < 0f) Velocity -= n * outward;
        }

        /// <summary>反作用：在面板平面里平移</summary>
        public void Displace(Vector2 world) => MoveTo(Position + world);

        /// <summary>反作用：绕面板平面上的一点顺时针转 deg 度（位置跟着绕这一点转，那一点在画面里的位置不变）</summary>
        public void RotateAbout(Vector2 pivot, float deg)
        {
            MoveTo(pivot + RotCW(Position - pivot, deg));
            Roll += deg;
        }

        private void MoveTo(Vector2 target)
        {
            if(stationCollisionRoot==null) { Position=target; return; }
            Physics.SyncTransforms();
            var start=Position;
            var point=new Vector3(start.x,start.y,-distance);
            var remaining=new Vector3(target.x-start.x,target.y-start.y,0);
            // Sweep every source of translation, then slide along the contact
            // within the existing two-dimensional flight plane.
            for(var iteration=0;iteration<3&&remaining.sqrMagnitude>1e-10f;iteration++)
            {
                var length=remaining.magnitude;
                var direction=remaining/length;
                RaycastHit? contact=null;
                foreach(var hit in Physics.SphereCastAll(point,collisionRadius,direction,length+.015f,~0,QueryTriggerInteraction.Ignore))
                    if(hit.collider.transform.IsChildOf(stationCollisionRoot)&&(!contact.HasValue||hit.distance<contact.Value.distance))
                        contact=hit;
                if(!contact.HasValue) { point+=remaining; break; }
                var nearest=contact.Value;
                var travelled=Mathf.Clamp(nearest.distance-.015f,0,length);
                point+=direction*travelled;
                remaining-=direction*travelled;
                var normal=new Vector3(nearest.normal.x,nearest.normal.y,0).normalized;
                if(normal.sqrMagnitude<.5f) break;
                var into=Vector3.Dot(remaining,normal);
                if(into<0) remaining-=normal*into;
                else break;
            }
            Position=new Vector2(point.x,point.y);
            var blocked=RotCW(Position-target,-Roll);
            if(blocked.sqrMagnitude>1e-10f)
            {
                var normal=blocked.normalized;
                var into=Vector2.Dot(Velocity,normal);
                if(into<0) Velocity-=normal*into;
            }
        }

        public void Kick(float amount) => shake = Mathf.Max(shake, amount);

        private void Update()
        {
            shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * shakeDecay);
            var t = Time.time * 31f;
            shakeOffset = new Vector2(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f) * (0.08f * shake);
            shakeRoll = (Mathf.PerlinNoise(t, 5.1f) - 0.5f) * 4f * shake;
            Apply();
        }

        private void Apply()
        {
            var p = Position + shakeOffset;
            transform.SetPositionAndRotation(new Vector3(p.x, p.y, -distance), Quaternion.Euler(0f, 0f, -(Roll + shakeRoll)));
        }
    }
}
