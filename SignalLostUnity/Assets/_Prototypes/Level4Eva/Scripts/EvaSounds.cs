// 关卡 3 的占位音效（docs/关卡设计.md 3.6），运行时合成，不需要音频文件：
//   推进器喷气（循环，音量跟推进指令）、结构摩擦（循环，音量跟没撑住的反作用）、
//   弹簧回弹、锁定咔嗒、链路接通。撞击、抓握、上电嗡鸣沿用关卡 2 的 ShaftSounds。

using UnityEngine;

namespace SignalLost.Prototypes.Level4Eva
{
    public sealed class EvaSounds : MonoBehaviour
    {
        private const int Rate = 22050;

        [SerializeField, Range(0f, 1f)] private float volume = 0.6f;

        private AudioSource hiss, grind, shots;
        private AudioClip hissClip, grindClip, boingClip, lockClip, chimeClip;
        private float hissLevel, grindLevel;

        private void Awake()
        {
            var random = new System.Random(404);
            hissClip = Make("EVA thruster hiss", 2f, t => Noise(random) * (0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 3f * t)), 0.55f, lowPass: 0.35f);
            var low = 0f;
            grindClip = Make("EVA structure grind", 2f, t =>
            {
                low = low * 0.92f + Noise(random) * 0.08f;
                var chatter = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(2f * Mathf.PI * 11f * t));
                return (low * 3.2f + Mathf.Sin(2f * Mathf.PI * 52f * t) * 0.25f) * chatter;
            }, 0.7f);
            boingClip = Make("EVA spring", 0.5f, t =>
            {
                var f = Mathf.Lerp(420f, 170f, t / 0.5f) * (1f + 0.08f * Mathf.Sin(2f * Mathf.PI * 18f * t));
                return Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 7f);
            }, 0.8f);
            lockClip = Make("EVA lock", 0.16f, t =>
            {
                var click = t < 0.012f ? Noise(random) * (1f - t / 0.012f) : 0f;
                return click + Mathf.Sin(2f * Mathf.PI * 1750f * t) * Mathf.Exp(-t * 38f) * 0.6f;
            }, 0.8f);
            chimeClip = Make("EVA link chime", 1.2f, t =>
            {
                var sum = 0f;
                var notes = new[] { 523.25f, 659.25f, 783.99f, 1046.5f };
                for (var i = 0; i < notes.Length; i++)
                {
                    var start = i * 0.16f;
                    if (t < start) continue;
                    var local = t - start;
                    sum += Mathf.Sin(2f * Mathf.PI * notes[i] * local) * Mathf.Exp(-local * 3.5f) * 0.3f;
                }
                return sum;
            }, 0.9f);

            hiss = Loop(hissClip);
            grind = Loop(grindClip);
            shots = gameObject.AddComponent<AudioSource>();
            shots.playOnAwake = false;
            shots.spatialBlend = 0f;
        }

        private void OnDestroy()
        {
            foreach (var clip in new[] { hissClip, grindClip, boingClip, lockClip, chimeClip })
                if (clip != null) Destroy(clip);
        }

        /// <summary>每帧设置两个循环音的强度（0–1），内部平滑</summary>
        public void SetLoops(float thrust, float strain)
        {
            var dt = Time.unscaledDeltaTime;
            hissLevel = Mathf.MoveTowards(hissLevel, Mathf.Clamp01(thrust), dt * 4f);
            grindLevel = Mathf.MoveTowards(grindLevel, Mathf.Clamp01(strain), dt * 5f);
            if (hiss != null) hiss.volume = volume * 0.35f * hissLevel;
            if (grind != null) grind.volume = volume * 0.5f * grindLevel;
        }

        public void Boing() => Play(boingClip, 0.8f);
        public void Lock() => Play(lockClip, 0.8f);
        public void Chime() => Play(chimeClip, 0.9f);

        private void Play(AudioClip clip, float gain)
        {
            if (shots != null && clip != null) shots.PlayOneShot(clip, volume * gain);
        }

        private AudioSource Loop(AudioClip clip)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.Play();
            return source;
        }

        private static float Noise(System.Random random) => (float)random.NextDouble() * 2f - 1f;

        private static AudioClip Make(string name, float seconds, System.Func<float, float> wave, float gain, float lowPass = 1f)
        {
            var n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            var filtered = 0f;
            for (var i = 0; i < n; i++)
            {
                var v = wave((float)i / Rate);
                filtered += (v - filtered) * lowPass;
                data[i] = Mathf.Clamp(filtered * gain, -1f, 1f);
            }
            // 首尾 5ms 淡入淡出，避免循环接缝和爆音
            var fade = Mathf.Min(n / 4, Rate / 200);
            for (var i = 0; i < fade; i++)
            {
                var k = (float)i / fade;
                data[i] *= k;
                data[n - 1 - i] *= k;
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
