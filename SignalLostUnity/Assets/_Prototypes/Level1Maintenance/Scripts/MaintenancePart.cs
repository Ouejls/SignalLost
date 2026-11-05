using UnityEngine;

namespace SignalLost.Prototypes.Level1Maintenance
{
    public sealed class MaintenancePart : MonoBehaviour
    {
        public enum PartKind { Bolt, Module, Replacement }
        public PartKind kind;
        public int index;
        public string displayName;
        public MaintenanceLevel level;
        public Vector3 homePosition;
        public float initialRoll;
        public Vector2 pickHalfSize = new(0.22f, 0.29f);
        public Renderer[] lamps;
        public bool Installed { get; private set; }
        public bool Held { get; private set; }
        public bool ReleasedBolt => kind == PartKind.Bolt && BoltAngle >= level.boltRequiredAngle;
        public float BoltAngle { get; private set; }
        public float Roll { get; private set; }
        public Rigidbody Body { get; private set; }
        private Renderer[] surfaces;
        private Color[] baseColors;
        private MaterialPropertyBlock properties;
        private bool highlighted;
        private float lastImpact;

        private void Awake()
        {
            properties = new MaterialPropertyBlock();
            Body = GetComponent<Rigidbody>();
            surfaces = GetComponentsInChildren<Renderer>();
            baseColors = new Color[surfaces.Length];
            for (var i = 0; i < surfaces.Length; i++)
                baseColors[i] = surfaces[i].sharedMaterial != null && surfaces[i].sharedMaterial.HasProperty("_BaseColor")
                    ? surfaces[i].sharedMaterial.GetColor("_BaseColor") : Color.white;
        }
        public void ResetPart()
        {
            if (Body == null) Body = GetComponent<Rigidbody>();
            Freeze();
            Held = false;
            Installed = kind != PartKind.Replacement;
            BoltAngle = 0;
            Roll = initialRoll;
            transform.localPosition = homePosition;
            transform.localRotation = Quaternion.Euler(0, 0, Roll);
            SyncBody();
            Highlight(false);
            SetLamp(MaintenanceHud.Muted, 0.15f);
        }
        private void Freeze()
        {
            if (Body == null) return;
            if (!Body.isKinematic) { Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero; }
            Body.isKinematic = true;
            Body.useGravity = false;
            Body.interpolation = RigidbodyInterpolation.None;
        }
        private void SyncBody()
        {
            if (Body == null) return;
            Body.position = transform.position;
            Body.rotation = transform.rotation;
        }
        public void Pick()
        {
            Freeze();
            Held = true;
            if (kind != PartKind.Bolt) Installed = false;
            Roll = Mathf.DeltaAngle(0, transform.localEulerAngles.z);
        }
        public void TurnBolt(float counterClockwiseDegrees)
        {
            BoltAngle = Mathf.Clamp(BoltAngle + Mathf.Max(0, counterClockwiseDegrees), 0, level.boltRequiredAngle);
            transform.localRotation = Quaternion.Euler(0, 0, BoltAngle);
            transform.localPosition = homePosition + Vector3.back * (0.10f * BoltAngle / level.boltRequiredAngle);
            SyncBody();
        }
        public void MoveHeld(Vector3 position, float roll)
        {
            Roll = Mathf.DeltaAngle(0, roll);
            transform.localPosition = Vector3.Lerp(transform.localPosition, position, 1 - Mathf.Exp(-Time.deltaTime / 0.045f));
            transform.localRotation = Quaternion.Euler(0, 0, Roll);
            SyncBody();
        }
        public void Place(Transform slot)
        {
            Freeze();
            Held = false;
            Installed = true;
            Roll = 0;
            transform.SetPositionAndRotation(slot.position, slot.rotation);
            SyncBody();
        }
        public void Release(bool eject = false)
        {
            Held = false;
            if (kind == PartKind.Bolt && !ReleasedBolt) return;
            Installed = false;
            if (Body == null) return;
            Body.isKinematic = false;
            Body.useGravity = true;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.linearVelocity = eject ? level.station.TransformDirection(new Vector3(0, 0.3f, -0.2f)) : Vector3.zero;
            Body.angularVelocity = Vector3.zero;
        }
        public void RecoverToBench()
        {
            Freeze();
            Held = Installed = false;
            Roll = 0;
            transform.localPosition = new Vector3(-1.35f + index * 0.83f, 1.10f, -0.85f);
            transform.localRotation = Quaternion.identity;
            SyncBody();
            Body.isKinematic = false;
            Body.useGravity = true;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
        }
        public void Highlight(bool enabled)
        {
            if (highlighted == enabled || surfaces == null) return;
            highlighted = enabled;
            for (var i = 0; i < surfaces.Length; i++)
            {
                if (lamps != null && System.Array.IndexOf(lamps, surfaces[i]) >= 0) continue;
                surfaces[i].GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", enabled ? Color.Lerp(baseColors[i], MaintenanceHud.Cyan, 0.22f) : baseColors[i]);
                surfaces[i].SetPropertyBlock(properties);
            }
        }
        public void SetLamp(Color color, float emission = 1.1f)
        {
            if (lamps == null) return;
            foreach (var lamp in lamps)
            {
                if (lamp == null) continue;
                lamp.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", color);
                properties.SetColor("_EmissionColor", color * emission);
                lamp.SetPropertyBlock(properties);
            }
        }
        private void OnCollisionEnter(Collision collision)
        {
            if (level == null || Time.unscaledTime - lastImpact < 0.25f || collision.relativeVelocity.magnitude < 0.5f) return;
            lastImpact = Time.unscaledTime;
            level.PlayImpact(Mathf.Clamp01(collision.relativeVelocity.magnitude / 5f));
        }
    }
}
