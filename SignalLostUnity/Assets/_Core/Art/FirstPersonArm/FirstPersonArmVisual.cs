using UnityEngine;

namespace SignalLost.Core.Art
{
    /// <summary>Presentation only. The target remains owned by the level's input/interaction code.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class FirstPersonArmVisual : MonoBehaviour
    {
        public Transform target, leftFinger, rightFinger;
        public Transform baseJoint, upperLink, forearm, elbow;
        public Vector3 anchor = new(1.45f, .30f, -2.45f);
        public Vector3 wristOffset = new(0, 0, -.39f);

        private void LateUpdate() => RefreshPose();

        public void RefreshPose()
        {
            if (target == null || baseJoint == null || upperLink == null || forearm == null || elbow == null) return;
            var start = transform.TransformPoint(anchor);
            var end = target.TransformPoint(wristOffset);
            // The two linear actuators telescope; the elbow stays below the
            // working line, leaving cartridge labels and the reticle visible.
            var bend = Vector3.Lerp(start, end, .50f) + transform.TransformVector(new Vector3(.30f, -.28f, 0));
            baseJoint.position = start;
            elbow.position = bend;
            Aim(upperLink, start, bend);
            Aim(forearm, bend, end);
            baseJoint.rotation = upperLink.rotation;
            elbow.rotation = forearm.rotation;
        }

        private void Aim(Transform link, Vector3 a, Vector3 b)
        {
            var delta = b - a;
            if (delta.sqrMagnitude < .000001f) return;
            link.SetPositionAndRotation(a, Quaternion.LookRotation(delta, transform.up));
            var scale = link.localScale;
            scale.z = delta.magnitude / Mathf.Max(.0001f, transform.lossyScale.z);
            link.localScale = scale;
        }
    }
}
