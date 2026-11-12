// 关卡 4 的机器人：3 个自由度（画面平面内的 2 个平移 + 翻滚），自己积分，不用物理引擎（docs/关卡设计.md 4.9）。
//
// 坐标：面板在世界 z = 0 平面上、正面朝 -z；机器人在 z = -distance 处朝 +z 看。面板平面坐标 x 右、y 上
//   （机器人正对面板时看到的方向），工作位置是 (0, 0)、翻滚 0。
// Roll：机器人自己看出去的顺时针翻滚（度）。机器人顺时针翻滚时，画面里的世界逆时针转。
// 机器人画面坐标（local，x 右、y 上）→ 面板平面坐标：Position + RotCW(local, Roll)。
//
// 推进器是速度控制（4.2）：指令 × 最大速度是目标速度，实际速度按时间常数一阶逼近；指令为 0 时自动阻尼停住。
// 抓着结构时不走 Fly：关卡用 Steer 只更新速度，再按结构的约束换成位移（Displace / RotateAbout），被挡住的分量清零。
// MoveTo：对位吸附用的缓动。松手后不再自动回正：机器人留在被推开的位置，玩家自己飞回来。

using System;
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
        public bool Moving => moveT < 1f;
        /// <summary>翻滚折回到 (−180, 180]</summary>
        public float RollWrapped => Mathf.DeltaAngle(0f, Roll);

        /// <summary>MoveTo 的缓动结束</summary>
        public event Action Arrived;

        private Vector2 moveFromPos, moveToPos;
        private float moveFromRoll, moveToRoll, moveDuration;
        private float moveT = 1f;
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
            moveT = 1f;
            shake = 0f;
            Apply();
        }

        /// <summary>速度清零（机械臂抓住结构时，机器人被结构撑住）</summary>
        public void Halt()
        {
            Velocity = Vector2.zero;
            RollRate = 0f;
        }

        /// <summary>只让速度向推进指令逼近、不移动（抓着结构时用：位移由关卡按约束算）</summary>
        public void Steer(Vector2 command, float rollCommand, float dt)
        {
            if (dt <= 0f) return;
            var blend = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, velocityTau));
            Velocity = Vector2.Lerp(Velocity, Vector2.ClampMagnitude(command, 1f) * maxSpeed, blend);
            RollRate = Mathf.Lerp(RollRate, Mathf.Clamp(rollCommand, -1f, 1f) * maxRollRate, blend);
        }

        /// <summary>按结构的约束改写实际速度（机器人画面坐标；被挡住的分量清零）</summary>
        public void SetVelocity(Vector2 velocity, float rollRate)
        {
            Velocity = velocity;
            RollRate = rollRate;
        }

        /// <summary>自由飞行一步：translate / roll 为 false 的轴不推进，速度照样阻尼到 0</summary>
        public void Fly(Vector2 command, float rollCommand, bool translate, bool roll, float dt)
        {
            if (Moving || dt <= 0f) return;
            var blend = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, velocityTau));
            Velocity = Vector2.Lerp(Velocity, translate ? Vector2.ClampMagnitude(command, 1f) * maxSpeed : Vector2.zero, blend);
            RollRate = Mathf.Lerp(RollRate, roll ? Mathf.Clamp(rollCommand, -1f, 1f) * maxRollRate : 0f, blend);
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
            Position = clamped;
            Roll += RollRate * dt;
        }

        /// <summary>反作用：在面板平面里平移</summary>
        public void Displace(Vector2 world) => Position += world;

        /// <summary>反作用：绕面板平面上的一点顺时针转 deg 度（位置跟着绕这一点转）</summary>
        public void RotateAbout(Vector2 pivot, float deg)
        {
            Position = pivot + RotCW(Position - pivot, deg);
            Roll += deg;
        }

        /// <summary>只改翻滚，不动位置</summary>
        public void AddRoll(float deg) => Roll += deg;

        /// <summary>缓动到指定位姿；翻滚走最短方向</summary>
        public void MoveTo(Vector2 position, float roll, float duration)
        {
            moveFromPos = Position;
            moveFromRoll = Roll;
            moveToPos = position;
            moveToRoll = Roll + Mathf.DeltaAngle(Roll, roll);
            moveDuration = Mathf.Max(0.01f, duration);
            moveT = 0f;
            Velocity = Vector2.zero;
            RollRate = 0f;
        }

        public void Kick(float amount) => shake = Mathf.Max(shake, amount);

        private void Update()
        {
            if (moveT < 1f)
            {
                moveT = Mathf.Min(1f, moveT + Time.deltaTime / moveDuration);
                var s = moveT * moveT * (3f - 2f * moveT);
                Position = Vector2.Lerp(moveFromPos, moveToPos, s);
                Roll = Mathf.Lerp(moveFromRoll, moveToRoll, s);
                if (moveT >= 1f)
                {
                    Roll = Mathf.DeltaAngle(0f, Roll);
                    Arrived?.Invoke();
                }
            }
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
