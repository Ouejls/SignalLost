using UnityEngine;

namespace SignalLost.Prototypes.Level1Maintenance
{
    public sealed class MaintenanceAmbient : MonoBehaviour
    {
        private AudioClip clip;
        private void Awake()
        {
            const int rate = 22050;
            const int duration = 6;
            var data = new float[rate * duration];
            var random = new System.Random(601);
            var low = 0f;
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / rate;
                low = low * 0.985f + ((float)random.NextDouble() * 2 - 1) * 0.015f;
                var envelope = Mathf.Min(1, Mathf.Min(t, duration - t) / 0.015f);
                data[i] = (low * 0.7f + Mathf.Sin(2 * Mathf.PI * 66 * t) * 0.09f + Mathf.Sin(2 * Mathf.PI * 99 * t) * 0.035f) * envelope;
            }
            clip = AudioClip.Create("SL1 ventilation", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip; source.loop = true; source.playOnAwake = false;
            source.spatialBlend = 0; source.volume = 0.14f;
            source.Play();
        }
        private void OnDestroy() { if (clip != null) Destroy(clip); }
    }
}
