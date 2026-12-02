using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SignalLost.Prototypes.Level1Maintenance.Editor
{
    /// <summary>L1-only highlight headroom; shared Corridor assets stay unchanged.</summary>
    public static class MaintenanceLighting
    {
        public const string ProfilePath = MaintenanceBuilder.Root + "/MaintenanceVolume.asset";
        private const string Corridor = "Assets/_Prototypes/Corridor/";

        public static void Apply(Scene scene, MaintenanceLevel level)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                AssetDatabase.CopyAsset(Corridor + "CorridorVolume.asset", ProfilePath);
                profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            }
            if (!profile.TryGet<Bloom>(out var bloom)) bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(.15f);
            bloom.threshold.Override(1.2f);
            bloom.scatter.Override(.5f);
            bloom.clamp.Override(4f);
            if (!profile.TryGet<ColorAdjustments>(out var color)) color = profile.Add<ColorAdjustments>(true);
            color.contrast.Override(6f);
            // Keep midtones and the neutral white palette; reduce the sources
            // rather than compensating with a dark exposure over the whole frame.
            color.postExposure.Override(0f);
            foreach (var component in profile.components) EditorUtility.SetDirty(component);
            EditorUtility.SetDirty(profile);
            foreach (var volume in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Volume>(true)))
                if (volume.name == "Corridor_Volume") volume.sharedProfile = profile;

            var lamps = new Dictionary<string, Material>();
            foreach (var pair in new[] { ("M_Emissive_White",1.8f), ("M_Emissive_Cove",2.2f), ("M_Emissive_Hall",1.8f) })
            {
                var source = AssetDatabase.LoadAssetAtPath<Material>(Corridor + "Materials/" + pair.Item1 + ".mat");
                var path = MaintenanceBuilder.Root + "/Materials/" + pair.Item1 + "_L1.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(source) { name = pair.Item1 + "_L1" };
                    AssetDatabase.CreateAsset(material,path);
                }
                var emission = source.GetColor("_EmissionColor");
                var peak = Mathf.Max(.001f,emission.maxColorComponent);
                material.SetColor("_EmissionColor",emission * (pair.Item2 / peak));
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                EditorUtility.SetDirty(material);
                lamps[pair.Item1] = material;
                lamps[material.name] = material;
            }
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    var changed = false;
                    for (var i=0;i<materials.Length;i++)
                        if (materials[i] != null && lamps.TryGetValue(materials[i].name,out var local))
                        { materials[i]=local; changed=true; }
                    if (changed) renderer.sharedMaterials=materials;
                }
                foreach (var light in root.GetComponentsInChildren<Light>(true))
                    if (light.name.StartsWith("Light_SM_Ceiling_")) light.intensity=8.5f;
            }
            foreach (var light in level.workLights) light.intensity=MaintenanceLevel.WorkLightIdleIntensity;
        }
    }
}
