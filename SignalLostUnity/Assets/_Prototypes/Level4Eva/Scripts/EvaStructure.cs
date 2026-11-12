// 关卡 4 的可操作结构（docs/关卡设计.md 4.3）：轻 / 重 / 弹性 × 滑动 / 旋转。
//
// 结构只管自己的进度和外观。手的动作怎么换成进度、机器人怎么被推开，由 EvaLevel 的补偿模型决定。
// 进度：滑动是沿导轨走过的米数，旋转是朝工作方向转过的度数；都在 0..travel 之间，反方向会退回去（棘轮结构不退）。
// 滑动导轨可以是圆弧：起点方向 axis，走完 travel 一共拐 arcAngle 度（0 是直线），滑块跟着切线转。
// moving 的父物体要和面板平面对齐（世界 x 右、y 上），滑动改 localPosition（弯导轨再加 localRotation），旋转改 localRotation。

using UnityEngine;

namespace SignalLost.Prototypes.Level4Eva
{
    public sealed class EvaStructure : MonoBehaviour
    {
        public enum Weight { Light, Heavy, Elastic }
        public enum Kind { Slide, Rotate }

        public string displayName = "结构";
        public Weight weight;
        public Kind kind;
        [Tooltip("滑动：起点处的前进方向（面板平面，单位向量）")]
        public Vector2 axis = Vector2.left;
        [Tooltip("滑动：行程（米）；旋转：需要转的角度（度）")]
        public float travel = 0.3f;
        [Tooltip("滑动：导轨走完全程一共拐的角度（度，圆弧）；0 是直线，正值往右（顺时针）拐，负值往左拐")]
        public float arcAngle;
        [Tooltip("旋转：顺时针是工作方向（否则是逆时针）")]
        public bool clockwise = true;
        [Tooltip("棘轮：只能朝工作方向走，往回打滑（快拆旋钮：拧到一半手腕往回转、手还没张开时，旋钮不会跟着倒回去）")]
        public bool ratchet;
        [Tooltip("抓取点相对 moving 中心的偏移（面板平面，米）")]
        public Vector2 gripOffset;
        [Tooltip("机械爪离抓取点多近算对准（米）")]
        public float pickRadius = 0.13f;
        [Tooltip("对准、抓住时机械爪原点放在哪个 z（面板 z = 0，负值朝向机器人；爪尖比原点再往前约 0.11 米）")]
        public float frontZ = -0.12f;
        [Tooltip("滑动到底 / 弹性终点区的宽度（米）；旋转到位的容差（度）")]
        public float endZone = 0.01f;
        public Transform moving;
        [Tooltip("对准、抓住时发光提示的部件（材质要开自发光）")]
        public Renderer[] gripRenderers;
        [Tooltip("完成后变绿的指示灯（材质要开自发光）")]
        public Renderer[] statusRenderers;
        [Tooltip("可选：随进度依次点亮的指示灯，每走完 1/n 亮一盏（转一整圈的锁定环用；材质要开自发光）")]
        public Renderer[] progressRenderers;
        [Tooltip("可选：开局歪着、随进度摆正的部件（卡歪的模块）")]
        public Transform tilted;
        public float tiltAngle;

        public float Progress { get; private set; }
        public bool Done { get; private set; }
        public bool Springing { get; private set; }
        public float Fraction => travel <= 0f ? 1f : Mathf.Clamp01(Progress / travel);
        public bool AtEnd => Progress >= travel - endZone;
        /// <summary>工作方向：顺时针旋转为 +1，逆时针旋转为 −1；滑动为 +1</summary>
        public float WorkSign => kind == Kind.Rotate && !clockwise ? -1f : 1f;
        /// <summary>当前转角（度，顺时针为正）</summary>
        public float AngleCW => kind == Kind.Rotate ? Progress * WorkSign : 0f;
        /// <summary>旋转中心 / 滑块中心（面板平面）</summary>
        public Vector2 Pivot => moving.position;
        public Vector2 GripPoint => Pivot + EvaRobot.RotCW(gripOffset, kind == Kind.Rotate ? AngleCW : TurnAt(Progress));
        /// <summary>滑动：当前进度处的前进方向（面板平面单位向量，弯导轨上随进度转）；旋转为 0</summary>
        public Vector2 SlideDirection => kind == Kind.Slide ? EvaRobot.RotCW(axis.normalized, TurnAt(Progress)) : Vector2.zero;
        public bool IsHeavy => weight != Weight.Light;

        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private Vector3 homeLocal;
        private Quaternion homeRotation;
        private bool captured;
        private float springFrom, springT = 1f, springDuration;
        private MaterialPropertyBlock block;
        private int litLamps = -1;

        private void Awake() => Capture();

        private void Capture()
        {
            if (captured || moving == null) return;
            homeLocal = moving.localPosition;
            homeRotation = moving.localRotation;
            captured = true;
        }

        public void ResetStructure()
        {
            Capture();
            Progress = 0f;
            Done = false;
            Springing = false;
            springT = 1f;
            Apply();
            SetStatus(EvaPalette.Lamp);
            Highlight(Color.black);
        }

        /// <summary>改变进度（会被限制在 0..travel），返回实际改变量</summary>
        public float Advance(float delta)
        {
            if (Done || Springing || (ratchet && delta < 0f)) return 0f;
            var before = Progress;
            Progress = Mathf.Clamp(Progress + delta, 0f, travel);
            Apply();
            return Progress - before;
        }

        /// <summary>到位锁定</summary>
        public void Complete()
        {
            Progress = travel;
            Done = true;
            Springing = false;
            springT = 1f;
            Apply();
            SetStatus(EvaPalette.Good);
        }

        /// <summary>弹性结构弹回起点</summary>
        public void SpringBack(float duration)
        {
            if (Done || Progress <= 0f) return;
            springFrom = Progress;
            springDuration = Mathf.Max(0.01f, duration);
            springT = 0f;
            Springing = true;
        }

        public void Highlight(Color emission)
        {
            if (gripRenderers == null) return;
            block ??= new MaterialPropertyBlock();
            foreach (var r in gripRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(EmissionColor, emission);
                r.SetPropertyBlock(block);
            }
        }

        private void UpdateProgressLamps()
        {
            if (progressRenderers == null || progressRenderers.Length == 0) return;
            var lit = Mathf.FloorToInt(Fraction * progressRenderers.Length + 1e-3f);
            if (lit == litLamps) return;
            litLamps = lit;
            block ??= new MaterialPropertyBlock();
            for (var i = 0; i < progressRenderers.Length; i++)
            {
                var r = progressRenderers[i];
                if (r == null) continue;
                var on = i < lit;
                r.GetPropertyBlock(block);
                block.SetColor(BaseColor, on ? EvaPalette.Info : new Color(0.22f, 0.27f, 0.29f));
                block.SetColor(EmissionColor, on ? EvaPalette.Info * 1.6f : Color.black);
                r.SetPropertyBlock(block);
            }
        }

        private void SetStatus(Color color)
        {
            if (statusRenderers == null) return;
            block ??= new MaterialPropertyBlock();
            foreach (var r in statusRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(BaseColor, color);
                block.SetColor(EmissionColor, color * 1.4f);
                r.SetPropertyBlock(block);
            }
        }

        private void Update()
        {
            if (!Springing) return;
            springT = Mathf.Min(1f, springT + Time.deltaTime / springDuration);
            // 先快后慢，最后有一点回弹
            var s = 1f - Mathf.Pow(1f - springT, 3f);
            Progress = Mathf.Max(0f, springFrom * (1f - s) + Mathf.Sin(springT * Mathf.PI) * 0.06f * springFrom * (1f - springT));
            if (springT >= 1f)
            {
                Progress = 0f;
                Springing = false;
            }
            Apply();
        }

        /// <summary>弯导轨走到进度 p 时已经拐过的角度（度，顺时针为正）</summary>
        private float TurnAt(float p) => kind != Kind.Slide || travel <= 0f ? 0f : arcAngle * Mathf.Clamp(p, 0f, travel) / travel;

        /// <summary>滑块沿导轨走 p 米后相对起点的位移（面板平面）：圆弧上前进分量 R·sinθ、侧向分量 R·(1−cosθ)</summary>
        private Vector2 PathOffset(float p)
        {
            var a = axis.normalized;
            var theta = TurnAt(p) * Mathf.Deg2Rad;
            if (Mathf.Abs(theta) < 1e-4f) return a * p;
            var radius = p / theta; // 带符号：右拐为正、左拐为负，侧向分量的方向跟着变
            return a * (radius * Mathf.Sin(theta)) + EvaRobot.RotCW(a, 90f) * (radius * (1f - Mathf.Cos(theta)));
        }

        private void Apply()
        {
            if (moving == null) return;
            if (kind == Kind.Slide)
            {
                moving.localPosition = homeLocal + (Vector3)PathOffset(Progress);
                moving.localRotation = homeRotation * Quaternion.Euler(0f, 0f, -TurnAt(Progress));
            }
            else moving.localRotation = homeRotation * Quaternion.Euler(0f, 0f, -AngleCW);
            UpdateProgressLamps();
            if (tilted != null) tilted.localRotation = Quaternion.Euler(0f, 0f, tiltAngle * (1f - Fraction));
        }
    }
}
