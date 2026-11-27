// 终局关「方舟转向与点火」的程序化重型工业音效引擎：
// 强调极低频（35–90Hz）巨物沉重感：剪力销崩断、真空应力泄压、液压推杆滞后摩擦、60% 机械撞停、80% 喷口偏矩爆响、0.5s 极致静音与主引擎爆发。

using System;
using UnityEngine;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    public sealed class ArkBurnSounds : MonoBehaviour
    {
        private const int Rate = 22050;

        [SerializeField, Range(0f, 1f)] private float volume = 0.78f;

        private AudioSource shots;
        private AudioSource stressLoop;
        private AudioSource resonanceLoop;
        private AudioSource engineLoop;
        private AudioSource hydraulicLoop;

        private AudioClip ratchetClip;
        private AudioClip pinSnapClip;
        private AudioClip jettisonClip;
        private AudioClip stressBlowClip;
        private AudioClip latchClip;
        private AudioClip engageClip;
        private AudioClip hardStopClip;
        private AudioClip recoilShiftClip;
        private AudioClip lockChimeClip;
        private AudioClip warnClip;
        private AudioClip ignitionBlastClip;

        private AudioClip stressClip;
        private AudioClip resonanceClip;
        private AudioClip engineClip;
        private AudioClip hydraulicClip;

        private bool mutedForSilence;
        private float lastWarnAt = -10f;

        private void Awake()
        {
            var rng = new System.Random(6060);

            ratchetClip = Make("ArkHeavyRatchet", 0.11f, t =>
                Mathf.Sin(2f * Mathf.PI * 115f * t) * Mathf.Exp(-t * 36f) * 0.75f
                + Noise(rng) * Mathf.Exp(-t * 75f) * 0.65f
                + Mathf.Sin(2f * Mathf.PI * 920f * t) * Mathf.Exp(-t * 48f) * 0.35f);

            pinSnapClip = Make("ArkPinSnap", 0.65f, t =>
            {
                var crack = t < 0.045f ? Noise(rng) * (1f - t / 0.045f) * 1.1f : 0f;
                var clang = Mathf.Sin(2f * Mathf.PI * 480f * t) * Mathf.Exp(-t * 9f) * 0.55f
                          + Mathf.Sin(2f * Mathf.PI * 1180f * t) * Mathf.Exp(-t * 16f) * 0.35f;
                var recoil = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(95f, 42f, Mathf.Clamp01(t * 3f)) * t) * Mathf.Exp(-t * 5.5f) * 0.9f;
                return crack + clang + recoil;
            });

            jettisonClip = Make("ArkJettison", 1.65f, t =>
            {
                var thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(78f, 28f, Mathf.Clamp01(t * 1.6f)) * t) * Mathf.Exp(-t * 2.4f);
                var bolt = t < 0.12f ? Noise(rng) * Mathf.Exp(-t * 20f) * 0.95f : 0f;
                var groan = Mathf.Sin(2f * Mathf.PI * 145f * t) * Mathf.Exp(-t * 3.1f) * 0.4f;
                return thud + bolt + groan;
            }, lowPass: 0.45f);

            stressBlowClip = Make("ArkStressBlow", 1.35f, t =>
            {
                var pop = Mathf.Sin(2f * Mathf.PI * 64f * t) * Mathf.Exp(-t * 8f) * 0.95f;
                var vent = Noise(rng) * Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 2.2f) * 0.85f;
                return pop + vent;
            }, lowPass: 0.4f);

            latchClip = Make("ArkLatch", 0.34f, t =>
            {
                var low = Mathf.Sin(2f * Mathf.PI * 68f * t) * Mathf.Exp(-t * 14f) * 0.95f;
                var click1 = t < 0.025f ? Noise(rng) * (1f - t / 0.025f) * 0.75f : 0f;
                var click2 = t > 0.08f && t < 0.16f
                    ? Mathf.Sin(2f * Mathf.PI * 980f * (t - 0.08f)) * Mathf.Exp(-(t - 0.08f) * 35f) * 0.55f
                    : 0f;
                return low + click1 + click2;
            });

            engageClip = Make("ArkEngage", 0.22f, t =>
                Mathf.Sin(2f * Mathf.PI * 120f * t) * Mathf.Exp(-t * 24f) * 0.65f
                + Mathf.Sin(2f * Mathf.PI * 1120f * t) * Mathf.Exp(-t * 36f) * 0.5f
                + (t < 0.018f ? Noise(rng) * 0.6f : 0f));

            hardStopClip = Make("ArkHardStop", 0.45f, t =>
            {
                var iron = Mathf.Sin(2f * Mathf.PI * 55f * t) * Mathf.Exp(-t * 11f) * 1.1f;
                var ring = Mathf.Sin(2f * Mathf.PI * 340f * t) * Mathf.Exp(-t * 14f) * 0.5f
                         + Mathf.Sin(2f * Mathf.PI * 760f * t) * Mathf.Exp(-t * 22f) * 0.3f;
                var hit = t < 0.03f ? Noise(rng) * 0.9f : 0f;
                return iron + ring + hit;
            });

            recoilShiftClip = Make("ArkRecoilShift", 0.9f, t =>
            {
                var bang = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 38f, Mathf.Clamp01(t * 4f)) * t) * Mathf.Exp(-t * 4.5f);
                var hiss = Noise(rng) * Mathf.Exp(-t * 3.5f) * 0.75f;
                return bang + hiss;
            }, lowPass: 0.38f);

            lockChimeClip = Make("ArkLockChime", 1.0f, t =>
            {
                var a = Mathf.Sin(2f * Mathf.PI * 196f * t) * Mathf.Exp(-t * 2.2f) * 0.5f;
                var b = Mathf.Sin(2f * Mathf.PI * 293.6f * t) * Mathf.Exp(-t * 2.5f) * 0.38f;
                var c = t > 0.16f ? Mathf.Sin(2f * Mathf.PI * 392f * (t - 0.16f)) * Mathf.Exp(-(t - 0.16f) * 2.8f) * 0.4f : 0f;
                return a + b + c;
            });

            warnClip = Make("ArkWarn", 0.2f, t =>
            {
                var env = Mathf.Clamp01(t / 0.01f) * Mathf.Clamp01((0.2f - t) / 0.03f);
                return env * (Mathf.Sin(2f * Mathf.PI * 560f * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * 280f * t) * 0.4f);
            });

            ignitionBlastClip = Make("ArkIgnitionBlast", 3.8f, t =>
            {
                var attack = Mathf.Clamp01(t / 0.09f);
                var decay = Mathf.Exp(-Mathf.Max(0f, t - 0.5f) * 0.48f);
                var sub = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(54f, 32f, Mathf.Clamp01(t / 2.0f)) * t) * 0.95f;
                var rumble = Mathf.Sin(2f * Mathf.PI * 98f * t) * 0.4f + Noise(rng) * 0.85f;
                return attack * decay * (sub + rumble * 0.75f);
            }, lowPass: 0.26f);

            var lowStress = 0f;
            stressClip = Make("ArkHullStress", 2.4f, t =>
            {
                lowStress = lowStress * 0.95f + Noise(rng) * 0.05f;
                var groan = Mathf.Sin(2f * Mathf.PI * (42f + 7f * Mathf.Sin(2f * Mathf.PI * 0.75f * t)) * t) * 0.55f;
                var creak = Mathf.Sin(2f * Mathf.PI * 162f * t) * Mathf.Pow(Mathf.Abs(Mathf.Sin(2f * Mathf.PI * 2.1f * t)), 3f) * 0.3f;
                return groan + creak + lowStress * 2.8f;
            });

            resonanceClip = Make("ArkResonance", 2.0f, t =>
            {
                var swell = 0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 1.4f * t);
                return swell * (
                    Mathf.Sin(2f * Mathf.PI * 65.4f * t) * 0.55f
                    + Mathf.Sin(2f * Mathf.PI * 98.0f * t) * 0.32f
                    + Mathf.Sin(2f * Mathf.PI * 130.8f * t) * 0.2f);
            });

            var lowEng = 0f;
            engineClip = Make("ArkEngineLoop", 2.4f, t =>
            {
                lowEng = lowEng * 0.89f + Noise(rng) * 0.11f;
                var turbine = Mathf.Sin(2f * Mathf.PI * 52f * t) * 0.55f
                            + Mathf.Sin(2f * Mathf.PI * 104f * t) * 0.3f
                            + Mathf.Sin(2f * Mathf.PI * 208f * t) * 0.14f;
                return turbine * 0.65f + lowEng * 2.9f;
            });

            var lowHyd = 0f;
            hydraulicClip = Make("ArkHydraulic", 1.8f, t =>
            {
                lowHyd = lowHyd * 0.91f + Noise(rng) * 0.09f;
                var gear = Mathf.Sin(2f * Mathf.PI * 86f * t) * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 14f * t));
                return gear * 0.45f + lowHyd * 2.4f;
            });

            shots = CreateSource(false);
            stressLoop = CreateSource(true, stressClip);
            resonanceLoop = CreateSource(true, resonanceClip);
            engineLoop = CreateSource(true, engineClip);
            hydraulicLoop = CreateSource(true, hydraulicClip);
        }

        private void OnDestroy()
        {
            foreach (var c in new[] { ratchetClip, pinSnapClip, jettisonClip, stressBlowClip, latchClip, engageClip, hardStopClip, recoilShiftClip, lockChimeClip, warnClip, ignitionBlastClip, stressClip, resonanceClip, engineClip, hydraulicClip })
                if (c != null) Destroy(c);
        }

        public void CrankTick(float strain01)
        {
            if (mutedForSilence || shots == null) return;
            shots.pitch = Mathf.Lerp(0.72f, 1.18f, Mathf.Clamp01(strain01));
            shots.PlayOneShot(ratchetClip, volume * Mathf.Lerp(0.55f, 0.95f, strain01));
        }

        public void PinSnapBoom() => PlayShot(pinSnapClip, 1.0f, 1f);
        public void JettisonBoom() => PlayShot(jettisonClip, 1.0f, 1f);
        public void StressOverloadBlow() => PlayShot(stressBlowClip, 1.0f, 1f);
        public void LatchClunk() => PlayShot(latchClip, 0.95f, 1f);
        public void EngageClick() => PlayShot(engageClip, 0.95f, 1f);
        public void HardStopClunk() => PlayShot(hardStopClip, 1.0f, 1f);
        public void RecoilShiftBang() => PlayShot(recoilShiftClip, 1.0f, 1f);
        public void LockChime() => PlayShot(lockChimeClip, 0.95f, 1f);

        public void RedlineWarning(float interval = 0.65f)
        {
            if (mutedForSilence || Time.unscaledTime - lastWarnAt < interval) return;
            lastWarnAt = Time.unscaledTime;
            PlayShot(warnClip, 0.6f, 1f);
        }

        public void SetLoops(float stress01, float resonance01, float engine01, float hydraulic01 = 0f)
        {
            if (mutedForSilence) return;
            var dt = Time.unscaledDeltaTime;
            if (stressLoop != null)
            {
                stressLoop.volume = Mathf.MoveTowards(stressLoop.volume, Mathf.Clamp01(stress01) * volume * 0.65f, dt * 3.5f);
                stressLoop.pitch = Mathf.Lerp(0.88f, 1.22f, stress01);
            }
            if (resonanceLoop != null)
            {
                resonanceLoop.volume = Mathf.MoveTowards(resonanceLoop.volume, Mathf.Clamp01(resonance01) * volume * 0.42f, dt * 2.5f);
                resonanceLoop.pitch = Mathf.Lerp(0.95f, 1.12f, resonance01);
            }
            if (engineLoop != null)
            {
                engineLoop.volume = Mathf.MoveTowards(engineLoop.volume, Mathf.Clamp01(engine01) * volume * 0.72f, dt * 3f);
                engineLoop.pitch = Mathf.Lerp(0.72f, 1.48f, engine01);
            }
            if (hydraulicLoop != null)
            {
                hydraulicLoop.volume = Mathf.MoveTowards(hydraulicLoop.volume, Mathf.Clamp01(hydraulic01) * volume * 0.5f, dt * 6f);
                hydraulicLoop.pitch = Mathf.Lerp(0.82f, 1.15f, hydraulic01);
            }
        }

        public void EnterDeadSilence()
        {
            mutedForSilence = true;
            if (stressLoop != null) stressLoop.volume = 0f;
            if (resonanceLoop != null) resonanceLoop.volume = 0f;
            if (engineLoop != null) engineLoop.volume = 0f;
            if (hydraulicLoop != null) hydraulicLoop.volume = 0f;
            if (shots != null) shots.Stop();
        }

        public void IgnitionBlast()
        {
            mutedForSilence = false;
            PlayShot(ignitionBlastClip, 1f, 1f);
        }

        public void RestoreAudio()
        {
            mutedForSilence = false;
            SetLoops(0f, 0f, 0f, 0f);
        }

        private void PlayShot(AudioClip clip, float gain, float pitch)
        {
            if (shots == null || clip == null) return;
            shots.pitch = pitch;
            shots.PlayOneShot(clip, volume * gain);
        }

        private AudioSource CreateSource(bool loop, AudioClip clip = null)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.loop = loop;
            s.clip = clip;
            s.volume = 0f;
            if (loop && clip != null) s.Play();
            return s;
        }

        private static float Noise(System.Random rng) => (float)rng.NextDouble() * 2f - 1f;

        private static AudioClip Make(string name, float seconds, Func<float, float> fn, float lowPass = 1f)
        {
            var n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            var peak = 1e-4f;
            var filtered = 0f;
            for (var i = 0; i < n; i++)
            {
                var v = fn((float)i / Rate);
                filtered += (v - filtered) * lowPass;
                data[i] = filtered;
                peak = Mathf.Max(peak, Mathf.Abs(filtered));
            }
            var fade = Mathf.Min(n / 4, Rate / 200);
            for (var i = 0; i < n; i++)
            {
                data[i] *= 0.9f / peak;
                if (i < fade) data[i] *= (float)i / fade;
                else if (i >= n - fade) data[i] *= (float)(n - 1 - i) / fade;
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
