using SignalLost.Core.Audio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SignalLost.Prototypes.Corridor
{
    /// <summary>看场景用的第一人称漫游：WASD 移动，按住右键转视角，范围限制在走廊内。</summary>
    public class CorridorWalker : MonoBehaviour
    {
        public float speed = 3f;
        public float lookSpeed = 0.15f;
        public Vector3 boundsMin = new Vector3(-1.6f, 1.6f, -19.5f);
        public Vector3 boundsMax = new Vector3(1.6f, 1.6f, -0.5f);

        float yaw, pitch;
        float distanceSinceStep;
        bool rightStep;

        void Start()
        {
            var e = transform.eulerAngles;
            yaw = e.y;
            pitch = e.x > 180f ? e.x - 360f : e.x;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var d = mouse.delta.ReadValue() * lookSpeed;
                yaw += d.x;
                pitch = Mathf.Clamp(pitch - d.y, -80f, 80f);
                transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            }
            if (keyboard == null) return;

            var input = Vector2.zero;
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;

            var flat = Quaternion.Euler(0f, yaw, 0f);
            var p = transform.position + flat * new Vector3(input.x, 0f, input.y) * (speed * Time.deltaTime);
            p.x = Mathf.Clamp(p.x, boundsMin.x, boundsMax.x);
            p.y = Mathf.Clamp(p.y, boundsMin.y, boundsMax.y);
            p.z = Mathf.Clamp(p.z, boundsMin.z, boundsMax.z);
            distanceSinceStep += Vector3.Distance(transform.position, p);
            transform.position = p;
            const float stepLength = 1.12f;
            if (distanceSinceStep >= stepLength)
            {
                distanceSinceStep %= stepLength;
                rightStep = !rightStep;
                StationAudio.Play(StationCue.GrateStep, .44f, rightStep ? .16f : -.16f, rightStep ? .97f : 1.03f);
            }
        }
    }
}
