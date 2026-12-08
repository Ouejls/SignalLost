// 竖井灯光：断电时只有橙色应急灯；恢复供电时灯带自下而上逐层亮起，照明灯跟着各自的高度亮起，
// 环境光变亮，应急灯熄灭。

using SignalLost.Core.Audio;
using UnityEngine;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class ShaftLights : MonoBehaviour
    {
        [Tooltip("灯带，按从下到上的顺序")]
        [SerializeField] private Renderer[] rings;
        [Tooltip("照明灯：按高度跟着灯带亮起")]
        [SerializeField] private Light[] lamps;
        [Tooltip("应急灯：恢复供电后熄灭")]
        [SerializeField] private Light[] emergency;
        [SerializeField] private Color offColor = new(0.08f, 0.1f, 0.12f);
        [SerializeField] private Color onColor = new(0.85f, 0.95f, 1f);
        [SerializeField, Min(0f)] private float lampIntensity = 60f;
        [Tooltip("环境光：断电时、恢复供电后")]
        [SerializeField] private Color ambientOff = new(0.12f, 0.13f, 0.16f);
        [SerializeField] private Color ambientOn = new(0.3f, 0.32f, 0.36f);
        [Tooltip("相邻两层亮起的间隔（秒）")]
        [SerializeField, Min(0.01f)] private float interval = 0.35f;
        [Tooltip("每层从暗到亮用多久（秒）")]
        [SerializeField, Min(0.01f)] private float fade = 0.5f;

        public bool Finished { get; private set; } = true;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock block;
        private float[] emergencyIntensity;
        private float elapsed;
        private bool powering;
        private int lastRelayBank;

        private void Awake()
        {
            emergencyIntensity = new float[emergency.Length];
            for (var i = 0; i < emergency.Length; i++) emergencyIntensity[i] = emergency[i] != null ? emergency[i].intensity : 0f;
        }

        public void ResetLights()
        {
            powering = false;
            Finished = true;
            Apply(-1f);
        }

        public void PowerUp()
        {
            powering = true;
            lastRelayBank = -1;
            Finished = false;
            elapsed = 0f;
        }

        private void Update()
        {
            if (!powering) return;
            elapsed += Time.deltaTime;
            Apply(elapsed);
            if (rings.Length > 0)
            {
                int layer = Mathf.Clamp(Mathf.FloorToInt(elapsed / interval), 0, rings.Length - 1);
                int bank = layer * 3 / rings.Length;
                if (bank != lastRelayBank)
                {
                    lastRelayBank = bank;
                    StationAudio.Play(StationCue.BusRelay, .42f, (bank - 1) * .29f, .79f + .16f * bank);
                }
            }
            if (elapsed >= Duration)
            {
                powering = false;
                Finished = true;
            }
        }

        private float Duration => (rings.Length > 0 ? rings.Length - 1 : 0) * interval + fade;

        /// <summary>t &lt; 0：全部断电</summary>
        private void Apply(float t)
        {
            block ??= new MaterialPropertyBlock();
            for (var i = 0; i < rings.Length; i++)
            {
                if (rings[i] == null) continue;
                var k = t < 0f ? 0f : Mathf.Clamp01((t - i * interval) / fade);
                // 亮起时先闪一下再稳定，像灯管启动
                var flicker = k > 0f && k < 1f && Mathf.Repeat(t * 23f + i, 1f) < 0.3f ? 0.4f : 1f;
                block.SetColor(BaseColor, Color.Lerp(offColor, onColor, k * flicker));
                block.SetColor(EmissionColor, onColor.linear * (3.2f * k * flicker));
                rings[i].SetPropertyBlock(block);
            }
            if (rings.Length == 0) return;
            var bottom = rings[0].transform.position.y;
            var top = rings[^1].transform.position.y;
            foreach (var lamp in lamps)
            {
                if (lamp == null) continue;
                var layer = Mathf.InverseLerp(bottom, top, lamp.transform.position.y) * (rings.Length - 1);
                lamp.intensity = t < 0f ? 0f : Mathf.Clamp01((t - layer * interval) / fade) * lampIntensity;
                lamp.enabled = lamp.intensity > 0f;
            }
            var progress = t < 0f ? 0f : Mathf.Clamp01(t / Duration);
            RenderSettings.ambientLight = Color.Lerp(ambientOff, ambientOn, progress);
            for (var i = 0; i < emergency.Length; i++)
                if (emergency[i] != null) emergency[i].intensity = emergencyIntensity[i] * (1f - progress);
        }
    }
}
