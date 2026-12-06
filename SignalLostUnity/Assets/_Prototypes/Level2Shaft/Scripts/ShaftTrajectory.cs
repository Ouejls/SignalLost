using UnityEngine;
using UnityEngine.Rendering;

namespace SignalLost.Prototypes.Level2Shaft
{
    /// <summary>Drawn on the cable's actual sphere. The guide has no colliders or influence on the plug.</summary>
    public sealed class ShaftTrajectory : MonoBehaviour
    {
        private const int Segments = 72;
        private LineRenderer path;
        private float opacity;

        private void Awake() => EnsurePath();

        private void EnsurePath()
        {
            if (path != null) return;
            path = gameObject.GetComponent<LineRenderer>();
            if (path == null) path = gameObject.AddComponent<LineRenderer>();
            path.useWorldSpace = true;
            path.widthMultiplier = .15f;
            path.shadowCastingMode = ShadowCastingMode.Off;
            path.receiveShadows = false;
            path.enabled = false;
        }

        public void SetMaterial(Material material)
        {
            EnsurePath();
            path.sharedMaterial = material;
        }

        public void ResetPath(ShaftLevel.Step step, CablePendulum cable, ShaftSocket target)
        {
            EnsurePath();
            opacity = 0f;
            path.enabled = false;
            if (target == null) return;
            bool orbit = step == ShaftLevel.Step.Circle;
            Vector3 anchor = cable.AnchorPosition;
            var down = target.CaptureCenter - anchor;
            float angle = Vector3.Angle(Vector3.down, down) * Mathf.Deg2Rad;
            var direction = Vector3.ProjectOnPlane(down, Vector3.up).normalized;
            var tangent = Vector3.Cross(Vector3.up, direction);
            if (Vector3.Dot(tangent, target.InsertDirection) < 0f) tangent = -tangent;
            path.loop = orbit;
            path.positionCount = orbit ? Segments : Segments + 1;
            for (int i = 0; i < path.positionCount; i++)
            {
                float t = (float)i / Segments;
                float theta = orbit ? 2f * Mathf.PI * t : Mathf.Lerp(-angle, angle, t);
                Vector3 radial = orbit ? direction * Mathf.Cos(theta) + tangent * Mathf.Sin(theta) : direction;
                float tilt = orbit ? angle : theta;
                path.SetPosition(i, anchor + cable.CableLength * (Vector3.down * Mathf.Cos(tilt) + radial * Mathf.Sin(tilt)));
            }
        }

        public void Show(bool visible, float dt)
        {
            if (!visible)
            {
                opacity = 0f;
                path.enabled = false;
                return;
            }
            opacity = Mathf.MoveTowards(opacity, .58f, dt * .48f);
            path.startColor = path.endColor = new Color(.4f, .95f, 1f, opacity);
            path.enabled = opacity > 0f;
        }
    }
}
