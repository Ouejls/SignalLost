// 关卡 3 的 HUD 和指示灯颜色：沿用关卡 1、2 的状态色（ShaftHud），保持各关一致。

using SignalLost.Prototypes.Level2Shaft;
using UnityEngine;

namespace SignalLost.Prototypes.Level4Eva
{
    public static class EvaPalette
    {
        public static readonly Color Info = ShaftHud.Info;
        public static readonly Color Good = ShaftHud.Good;
        public static readonly Color Warn = ShaftHud.Warn;
        public static readonly Color Bad = ShaftHud.Bad;
        public static readonly Color Muted = new(0.61f, 0.73f, 0.77f);
        public static readonly Color White = new(0.94f, 0.94f, 0.91f);
        public static readonly Color Panel = new(0.02f, 0.08f, 0.10f, 0.88f);
        /// <summary>结构上未完成的指示灯</summary>
        public static readonly Color Lamp = new(0.91f, 0.49f, 0.21f);
        /// <summary>步骤 2–7 待操作结构的闪烁高亮色</summary>
        public static readonly Color Prompt = Info;
        /// <summary>机械爪对准时结构发的光</summary>
        public static readonly Color Hover = new(0.16f, 0.62f, 0.7f);
        /// <summary>抓住时结构发的光</summary>
        public static readonly Color Grip = new(0.95f, 0.55f, 0.18f);
    }
}
