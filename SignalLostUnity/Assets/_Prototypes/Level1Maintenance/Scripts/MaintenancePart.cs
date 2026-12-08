using static SignalLost.Core.UI.ExhibitLanguage;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SignalLost.Prototypes.Level1Maintenance
{
    public sealed class MaintenancePart : MonoBehaviour
    {
        public enum PartKind { Bolt, Module, Replacement }
        public PartKind kind;
        public int index;
        public string displayName;
        public string DisplayName => Local(displayName);
        public MaintenanceLevel level;
        public Vector3 homePosition;
        public float initialRoll;
        public Vector2 pickHalfSize = new(0.22f, 0.29f);
        public Renderer[] lamps;
        [Tooltip("对准、抓住及待操作闪烁时重点发光的抓取部位（螺栓头 / 模块把手）；留空时运行时自动按名称收集")]
        public Renderer[] gripRenderers;
        [Tooltip("待操作时随部件一起闪烁高亮的主体网格；留空时运行时自动收集")]
        public Renderer[] highlightRenderers;
        public bool Installed { get; private set; }
        public bool Held { get; private set; }
        public bool ReleasedBolt => kind == PartKind.Bolt && BoltAngle >= level.boltRequiredAngle;
        public float BoltAngle { get; private set; }
        public float Roll { get; private set; }
        public Rigidbody Body { get; private set; }

        private struct SurfaceCache
        {
            public Renderer renderer;
            public int materialIndex;
            public Color baseColor;
            public Color emissionColor;
            public bool hasBaseColor;
            public bool hasEmission;
        }

        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        private SurfaceCache[] gripSurfaces;
        private SurfaceCache[] bodySurfaces;
        private List<Material> runtimeMaterials;
        private MaterialPropertyBlock properties;
        private bool captured;
        private float lastImpact;

        private void Awake()
        {
            properties = new MaterialPropertyBlock();
            Body = GetComponent<Rigidbody>();
            Capture();
        }

        private void OnDestroy()
        {
            if (runtimeMaterials == null) return;
            foreach (var mat in runtimeMaterials)
                if (mat != null) Destroy(mat);
            runtimeMaterials.Clear();
        }

        private void Capture()
        {
            if (captured) return;
            captured = true;
            var gripList = gripRenderers != null && gripRenderers.Length > 0 ? gripRenderers : CollectGripRenderers();
            var bodyList = highlightRenderers != null && highlightRenderers.Length > 0 ? highlightRenderers : CollectBodyRenderers(gripList);
            var clones = new Dictionary<Material, Material>();
            gripSurfaces = BuildSurfaceCache(gripList, clones);
            bodySurfaces = BuildSurfaceCache(bodyList, clones);
        }

        private Renderer[] CollectGripRenderers()
        {
            var excluded = LampSet();
            var targetName = kind == PartKind.Bolt ? "HexHead" : "Grip";
            var matched = new List<Renderer>();
            Renderer firstValid = null;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || excluded.Contains(r) || r.GetComponent<TextMesh>() != null) continue;
                if (firstValid == null) firstValid = r;
                if (string.Equals(r.name, targetName, StringComparison.Ordinal)) matched.Add(r);
            }
            if (matched.Count == 0 && firstValid != null) matched.Add(firstValid);
            return matched.ToArray();
        }

        private Renderer[] CollectBodyRenderers(Renderer[] grips)
        {
            var excluded = LampSet();
            if (grips != null)
                foreach (var r in grips) if (r != null) excluded.Add(r);
            var result = new List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || excluded.Contains(r) || r.GetComponent<TextMesh>() != null) continue;
                result.Add(r);
            }
            return result.ToArray();
        }

        private HashSet<Renderer> LampSet()
        {
            var set = new HashSet<Renderer>();
            if (lamps != null)
                foreach (var r in lamps) if (r != null) set.Add(r);
            return set;
        }

        private SurfaceCache[] BuildSurfaceCache(Renderer[] list, Dictionary<Material, Material> clones)
        {
            if (list == null || list.Length == 0) return Array.Empty<SurfaceCache>();
            var caches = new List<SurfaceCache>(list.Length);
            foreach (var r in list)
            {
                if (r == null) continue;
                var materials = r.sharedMaterials;
                for (var index = 0; index < materials.Length; index++)
                {
                    var mat = EnsureEmissiveMaterial(materials[index], clones);
                    materials[index] = mat;
                    var hasBase = mat != null && mat.HasProperty(BaseColor);
                    var hasEmissive = mat != null && mat.IsKeywordEnabled("_EMISSION") && mat.HasProperty(EmissionColor);
                    caches.Add(new SurfaceCache
                    {
                        renderer = r, materialIndex = index,
                        baseColor = hasBase ? mat.GetColor(BaseColor) : Color.white,
                        emissionColor = hasEmissive ? mat.GetColor(EmissionColor) : Color.black,
                        hasBaseColor = hasBase, hasEmission = hasEmissive,
                    });
                }
                if (Application.isPlaying) r.sharedMaterials = materials;
            }
            return caches.ToArray();
        }

        /// <summary>在不修改共享走廊材质资产的前提下，为缺少 _EMISSION 关键字的部件创建零自发光运行时实例以支持青/橙发光高亮</summary>
        private Material EnsureEmissiveMaterial(Material mat, Dictionary<Material, Material> clones)
        {
            if (!Application.isPlaying || mat == null || !mat.HasProperty(EmissionColor) || mat.IsKeywordEnabled("_EMISSION")) return mat;
            if (!clones.TryGetValue(mat, out var clone))
            {
                clone = new Material(mat) { name = mat.name + " (L1Highlight)" };
                clone.EnableKeyword("_EMISSION");
                clone.SetColor(EmissionColor, Color.black);
                clone.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                clones[mat] = clone;
                runtimeMaterials ??= new List<Material>();
                runtimeMaterials.Add(clone);
            }
            return clone;
        }

        public void ResetPart()
        {
            if (Body == null) Body = GetComponent<Rigidbody>();
            Capture();
            Freeze();
            Held = false;
            Installed = kind != PartKind.Replacement;
            BoltAngle = 0;
            Roll = initialRoll;
            transform.localPosition = homePosition;
            transform.localRotation = Quaternion.Euler(0, 0, Roll);
            SyncBody();
            Highlight(Color.black);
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
        public void Highlight(bool enabled) =>
            Highlight(enabled ? MaintenanceHud.Hover * 0.85f : Color.black, enabled ? MaintenanceHud.Hover : Color.black, enabled ? 0.22f : 0f);

        public void Highlight(Color gripEmission) => Highlight(gripEmission, Color.black, 0f);

        /// <summary>设置抓取部位与主体的高亮（移植 L3 视觉语言）：gripEmission 作用于抓取部位，bodyColor/bodyStrength 作用于主体网格</summary>
        public void Highlight(Color gripEmission, Color bodyColor, float bodyStrength)
        {
            Capture();
            properties ??= new MaterialPropertyBlock();
            var gripActive = gripEmission.maxColorComponent > 0.001f;
            if (gripSurfaces != null)
            {
                for (var i = 0; i < gripSurfaces.Length; i++)
                {
                    var s = gripSurfaces[i];
                    if (s.renderer == null) continue;
                    s.renderer.GetPropertyBlock(properties, s.materialIndex);
                    if (s.hasEmission)
                    {
                        properties.SetColor(EmissionColor, gripActive ? s.emissionColor + gripEmission : s.emissionColor);
                    }
                    else if (s.hasBaseColor)
                    {
                        var tint = gripActive ? new Color(Mathf.Clamp01(gripEmission.r), Mathf.Clamp01(gripEmission.g), Mathf.Clamp01(gripEmission.b), 1f) : s.baseColor;
                        properties.SetColor(BaseColor, gripActive ? Color.Lerp(s.baseColor, tint, 0.45f) : s.baseColor);
                    }
                    s.renderer.SetPropertyBlock(properties, s.materialIndex);
                }
            }
            if (bodySurfaces == null) return;
            var active = bodyStrength > 0.001f;
            var strength = Mathf.Clamp01(bodyStrength);
            for (var i = 0; i < bodySurfaces.Length; i++)
            {
                var s = bodySurfaces[i];
                if (s.renderer == null) continue;
                s.renderer.GetPropertyBlock(properties, s.materialIndex);
                if (s.hasEmission)
                {
                    properties.SetColor(EmissionColor, active ? s.emissionColor + bodyColor * (0.55f * strength) : s.emissionColor);
                    if (s.hasBaseColor) properties.SetColor(BaseColor, active ? Color.Lerp(s.baseColor, bodyColor, 0.25f * strength) : s.baseColor);
                }
                else if (s.hasBaseColor)
                {
                    properties.SetColor(BaseColor, active ? Color.Lerp(s.baseColor, bodyColor, 0.45f * strength) : s.baseColor);
                }
                s.renderer.SetPropertyBlock(properties, s.materialIndex);
            }
        }

        /// <summary>待操作目标闪烁时同步闪烁模块状态灯；flash <= 0 时恢复默认暗灯</summary>
        public void SetLampFlash(float flash, Color? promptColor = null)
        {
            if (lamps == null || lamps.Length == 0) return;
            if (flash <= 0.001f)
            {
                SetLamp(MaintenanceHud.Muted, 0.15f);
                return;
            }
            var t = Mathf.Clamp01(flash);
            var baseCol = promptColor ?? MaintenanceHud.Cyan;
            SetLamp(baseCol, Mathf.Lerp(0.3f, 1.1f, t));
        }

        public void SetLamp(Color color, float emission = 1.1f)
        {
            if (lamps == null) return;
            properties ??= new MaterialPropertyBlock();
            foreach (var lamp in lamps)
            {
                if (lamp == null) continue;
                lamp.GetPropertyBlock(properties);
                properties.SetColor(BaseColor, color);
                properties.SetColor(EmissionColor, color * emission);
                lamp.SetPropertyBlock(properties);
            }
        }
        private void OnCollisionEnter(Collision collision)
        {
            if (level == null || Time.unscaledTime - lastImpact < 0.25f || collision.relativeVelocity.magnitude < 0.5f) return;
            lastImpact = Time.unscaledTime;
            level.PlayImpact(Mathf.Clamp01(collision.relativeVelocity.magnitude / 5f), kind == PartKind.Bolt);
        }
    }
}
