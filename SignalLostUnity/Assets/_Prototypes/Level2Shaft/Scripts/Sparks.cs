// 撞击火花：在撞击点沿法线方向喷一把小亮点（ParticleSystem.Emit，模块在 Awake 里配置）。

using UnityEngine;

namespace SignalLost.Prototypes.Level2Shaft
{
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class Sparks : MonoBehaviour
    {
        [SerializeField] private Color hot = new(1f, 0.95f, 0.6f);
        [SerializeField] private Color cool = new(1f, 0.45f, 0.1f);

        private ParticleSystem system;

        private void Awake()
        {
            system = GetComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1000;
            main.gravityModifier = 1.5f;
            main.startSpeed = 0f;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        }

        /// <summary>strength 0–1：撞得越狠火花越多、越快</summary>
        public void Burst(Vector3 point, Vector3 normal, float strength)
        {
            var count = Mathf.RoundToInt(Mathf.Lerp(8f, 60f, strength));
            var emit = new ParticleSystem.EmitParams();
            for (var i = 0; i < count; i++)
            {
                var dir = (normal + Random.insideUnitSphere * 0.9f).normalized;
                emit.position = point;
                emit.velocity = dir * Random.Range(3f, 14f) * Mathf.Lerp(0.6f, 1.6f, strength);
                emit.startLifetime = Random.Range(0.25f, 0.7f);
                emit.startSize = Random.Range(0.05f, 0.16f) * Mathf.Lerp(1f, 1.8f, strength);
                emit.startColor = Color.Lerp(hot, cool, Random.value);
                system.Emit(emit, 1);
            }
        }
    }
}
