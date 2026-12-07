using static SignalLost.Core.UI.ExhibitLanguage;
// 竖井墙上的插座：捕获区判定 + 外壳碰撞体 + 指示灯（依据 docs/关卡设计.md 2.4）。
//
// 物体放在插座口的中心，本地 +z 是插入方向（指向插座里面）。
//   捕获区：插座口外 captureOffset 处的球（插头球心停在这里时正好贴着插座口）
//   正面插座：进入捕获区且速度低于上限即锁住（摆到最高点时速度最小）
//   侧向插座：另外要求速度方向与插入方向的夹角小于 maxAngle（圆锥摆的速度不会降到零）
//   外壳：从插座口往里的一个盒子，没被捕获的插头撞上来会被弹开（由 CablePendulum 处理）

using UnityEngine;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class ShaftSocket : MonoBehaviour
    {
        public enum State
        {
            Idle,
            Target,
            Locked,
        }

        [SerializeField] private string displayName = "插座";

        [Header("捕获判定")]
        [Tooltip("捕获区半径（米）")]
        [SerializeField, Min(0.1f)] private float captureRadius = 1.5f;
        [Tooltip("捕获区中心在插座口外多远（米），一般等于插头半径")]
        [SerializeField, Min(0f)] private float captureOffset = 0.6f;
        [Tooltip("捕获速度上限（米/秒）")]
        [SerializeField, Min(0f)] private float speedLimit = 18f;
        [Tooltip("是否要求速度方向接近插入方向（侧向插座）")]
        [SerializeField] private bool requireDirection;
        [Tooltip("速度方向与插入方向的最大夹角（度）")]
        [SerializeField, Range(0f, 90f)] private float maxAngle = 30f;
        [Tooltip("锁住后插头插进去多深（米）")]
        [SerializeField] private float dockDepth = 0.15f;

        [Header("外壳碰撞")]
        [Tooltip("外壳尺寸：宽、高、深（深度沿插入方向，从插座口算起）")]
        [SerializeField] private Vector3 housingSize = new(2.4f, 2.4f, 1.6f);

        [Header("指示灯")]
        [SerializeField] private Renderer[] indicators;
        [SerializeField] private Light statusLamp;
        [SerializeField] private Color idleColor = new(0.16f, 0.2f, 0.24f);
        [SerializeField] private Color targetColor = new(1f, 0.66f, 0.18f);
        [SerializeField] private Color lockedColor = new(0.3f, 1f, 0.5f);
        [SerializeField] private Color rejectColor = new(1f, 0.25f, 0.2f);

        public string DisplayName => Local(displayName);
        public State Current { get; private set; } = State.Idle;
        public Vector3 InsertDirection => transform.forward;
        public Vector3 CaptureCenter => transform.position - transform.forward * captureOffset;
        public Vector3 DockPosition => transform.position + transform.forward * dockDepth;
        public float CaptureRadius => captureRadius;
        public float SpeedLimit => speedLimit;
        public bool RequireDirection => requireDirection;

        private MaterialPropertyBlock block;
        private float rejectUntil;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        public enum Verdict
        {
            Outside,
            Captured,
            TooFast,
            WrongAngle,
        }

        /// <summary>插头（球心 p、速度 v）此刻能否被捕获</summary>
        public Verdict Judge(Vector3 p, Vector3 v)
        {
            if ((p - CaptureCenter).sqrMagnitude > captureRadius * captureRadius) return Verdict.Outside;
            var speed = v.magnitude;
            if (speed > speedLimit) return Verdict.TooFast;
            if (requireDirection && (speed < 0.5f || Vector3.Angle(v, InsertDirection) > maxAngle)) return Verdict.WrongAngle;
            return Verdict.Captured;
        }

        /// <summary>外壳（世界坐标的有向盒子）：中心、朝向、半尺寸</summary>
        public void Housing(out Vector3 center, out Quaternion rotation, out Vector3 halfExtents)
        {
            rotation = transform.rotation;
            center = transform.position + transform.forward * (housingSize.z * 0.5f);
            halfExtents = housingSize * 0.5f;
        }

        public void SetState(State state)
        {
            Current = state;
            Refresh();
        }

        /// <summary>插头被弹开时短暂闪红</summary>
        public void FlashReject() => rejectUntil = Time.time + 0.35f;

        private void OnEnable() => Refresh();

        private void Update()
        {
            if (Current == State.Target || Time.time < rejectUntil + 0.1f) Refresh();
        }

        private void Refresh() => RefreshAt(Time.time);

        // Discrete aviation-style caution pulse: a real dark interval makes the
        // active socket readable across the shaft. Success remains steady cyan.
        private void RefreshAt(float clock)
        {
            if (indicators == null || indicators.Length == 0) return;
            var pulse=Mathf.Repeat(clock*1.15f,1f)<.52f ? 1f : .025f;
            var color = Current switch
            {
                State.Target => Color.Lerp(idleColor, targetColor, pulse),
                State.Locked => lockedColor,
                _ => idleColor,
            };
            if (clock < rejectUntil) color = rejectColor;
            block ??= new MaterialPropertyBlock();
            block.SetColor(BaseColor, color);
            var emission=Current==State.Idle ? .08f : 1.8f;
            block.SetColor(EmissionColor, color.linear * emission);
            if(statusLamp!=null)
            {
                statusLamp.color=color;
                statusLamp.intensity=Current switch { State.Target=>pulse*4f, State.Locked=>1.2f, _=>0f };
            }
            foreach (var r in indicators)
                if (r != null) r.SetPropertyBlock(block);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.7f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(CaptureCenter, captureRadius);
            Gizmos.DrawRay(transform.position, transform.forward * 2f);
            Housing(out var c, out var r, out var h);
            Gizmos.matrix = Matrix4x4.TRS(c, r, Vector3.one);
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.5f);
            Gizmos.DrawWireCube(Vector3.zero, h * 2f);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
