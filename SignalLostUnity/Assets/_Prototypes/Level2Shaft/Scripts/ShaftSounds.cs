using SignalLost.Core.Audio;
using UnityEngine;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class ShaftSounds : MonoBehaviour
    {
        private const int Rate = 44100;

        [SerializeField, Range(0f, 1f)] private float volume = 0.7f;

        private AudioClip clank;
        private AudioClip clack;
        private AudioClip creak;
        private AudioClip hum;
        private AudioSource[] pool;
        private int next;

        private void Awake()
        {
            if (StationAudio.SupportsRoom(gameObject.scene.name)) return;
            clank = Make("clank", 0.7f, SynthClank);
            clack = Make("clack", 0.35f, SynthClack);
            creak = Make("creak", 0.45f, SynthCreak);
            hum = Make("hum", 3.2f, SynthHum);
            pool = new AudioSource[8];
            for (var i = 0; i < pool.Length; i++) pool[i] = NewSource();
        }

        public void Hit(StationCue cue, float strength, float pan = 0f, float cooldown = .065f)
        {
            float force = Mathf.Clamp01(strength);
            StationAudio.Play(cue, volume * Mathf.Lerp(.23f, 1f, force), pan, Mathf.Lerp(.94f, 1.08f, force),
                cooldown: cooldown);
        }
        // Other scenes may still use the serialized procedural sounds.
        public void Clank(float strength)
        {
            if (pool == null) Hit(StationCue.Wall, strength);
            else Play(clank, Mathf.Lerp(0.25f, 1f, strength), Random.Range(0.85f, 1.15f));
        }

        public void Clack(float strength)
        {
            if (pool == null) Hit(StationCue.Grip, strength);
            else Play(clack, strength, 1f);
        }

        public void Creak(float strength)
        {
            if (pool == null) Hit(StationCue.Tension, strength, cooldown: .14f);
            else Play(creak, Mathf.Lerp(0.15f, 0.5f, strength), Random.Range(0.9f, 1.1f));
        }

        public void Hum()
        {
            if (pool == null) StationAudio.Play(StationCue.Power, volume * .82f, priority: 2);
            else Play(hum, 0.9f, 1f);
        }

        private void Play(AudioClip clip, float gain, float pitch)
        {
            var source = pool[next];
            next = (next + 1) % pool.Length;
            source.pitch = pitch;
            source.PlayOneShot(clip, gain * volume);
        }

        private AudioSource NewSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }

        private static AudioClip Make(string name, float seconds, System.Func<float, float> f)
        {
            var n = Mathf.RoundToInt(seconds * Rate);
            var data = new float[n];
            var peak = 1e-4f;
            for (var i = 0; i < n; i++)
            {
                data[i] = f((float)i / Rate);
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (var i = 0; i < n; i++) data[i] *= 0.9f / peak;
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ---------------------------------------------------------------------
        // 合成（t 为秒）
        // ---------------------------------------------------------------------

        private static float Noise(float t)
        {
            // 由时间算出的确定性白噪声，循环素材首尾一致
            var x = Mathf.Sin(t * 12.9898f * Rate) * 43758.5453f;
            return (x - Mathf.Floor(x)) * 2f - 1f;
        }

        private static float Sine(float hz, float t) => Mathf.Sin(2f * Mathf.PI * hz * t);

        /// <summary>金属撞击：几组不成谐波的衰减正弦 + 一小段噪声</summary>
        private static float SynthClank(float t) =>
            Sine(410f, t) * Mathf.Exp(-t * 9f)
            + 0.6f * Sine(1130f, t) * Mathf.Exp(-t * 14f)
            + 0.35f * Sine(2310f, t) * Mathf.Exp(-t * 22f)
            + 0.2f * Sine(3570f, t) * Mathf.Exp(-t * 30f)
            + 0.8f * Noise(t) * Mathf.Exp(-t * 90f);

        /// <summary>磁吸咔嗒：低频一沉 + 两下清脆的咔</summary>
        private static float SynthClack(float t) =>
            Sine(75f, t) * Mathf.Exp(-t * 18f)
            + 0.7f * Noise(t) * Mathf.Exp(-t * 300f)
            + (t > 0.06f ? 0.5f * Noise(t) * Mathf.Exp(-(t - 0.06f) * 350f) + 0.4f * Sine(1800f, t) * Mathf.Exp(-(t - 0.06f) * 60f) : 0f);

        /// <summary>缆线绷紧：低沉的吱嘎</summary>
        private static float SynthCreak(float t)
        {
            var env = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 7f);
            var wobble = 1f + 0.08f * Sine(23f, t);
            return env * (Sine(95f * wobble, t) + 0.5f * Sine(190f * wobble, t) + 0.25f * Noise(t) * (0.5f + 0.5f * Sine(40f, t)));
        }

        /// <summary>上电嗡鸣：频率从 55Hz 爬到 110Hz 的几层谐波，渐强后渐弱</summary>
        private static float SynthHum(float t)
        {
            var freq = 55f * Mathf.Pow(2f, Mathf.Clamp01(t / 2.2f));
            // 频率变化时按相位积分，避免爆音：∫55·2^(t/2.2) dt
            var phase = t < 2.2f ? 55f * 2.2f / Mathf.Log(2f) * (Mathf.Pow(2f, t / 2.2f) - 1f) : 55f * 2.2f / Mathf.Log(2f) + 110f * (t - 2.2f);
            var env = Mathf.Clamp01(t / 0.4f) * Mathf.Clamp01((3.2f - t) / 0.9f);
            var tremolo = 0.85f + 0.15f * Sine(6f, t);
            var p = 2f * Mathf.PI * phase;
            return env * tremolo * (Mathf.Sin(p) + 0.5f * Mathf.Sin(2f * p) + 0.3f * Mathf.Sin(3f * p) + 0.15f * Mathf.Sin(5f * p) + 0.05f * freq / 110f * Noise(t));
        }

        /// <summary>金属摩擦（循环）：起伏的噪声加一点高频啸叫</summary>
        private static float SynthScrape(float t) =>
            (0.6f + 0.4f * Sine(3f, t)) * Noise(t) * 0.5f + 0.12f * Sine(2900f + 120f * Sine(2f, t), t);
    }
}
