// 由 Blender 导出的模块 FBX + 摆放清单生成走廊场景。美术改动走 ArtSource/Corridor/export_unity.py，
// 然后重新运行菜单，不要手改场景。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SignalLost.Prototypes.Corridor
{
    public static class CorridorBuilder
    {
        const string Root = "Assets/_Prototypes/Corridor";
        const string ScenePath = Root + "/Corridor.unity";
        const string FbxPath = Root + "/Meshes/SM_CorridorKit.fbx";
        const string LayoutPath = Root + "/Meshes/corridor_layout.json";
        const string AtlasPath = Root + "/Textures/T_Corridor_Atlas.png";
        const string SpacePath = Root + "/Textures/T_Space_Pano.png";
        const string MaterialDir = Root + "/Materials";
        const string VolumePath = Root + "/CorridorVolume.asset";
        const string SkyPath = MaterialDir + "/M_Space_Sky.mat";
        const float SkyRotation = 180f;   // 全景图按 Blender 方向绘制，转到 Unity 里窗外对应的方向

        [Serializable] class Instance
        {
            public string name, mesh, group;
            public float[] position, rotation, scale;
        }
        [Serializable] class Cam
        {
            public string name;
            public float[] position, forward, up;
            public float lens, sensor;
        }
        [Serializable] class Layout { public Instance[] instances; public Cam[] cameras; }

        [MenuItem("SignalLost/走廊/生成场景")]
        public static void Build()
        {
            var materials = BuildMaterials();
            ConfigureImporters();
            var layout = JsonUtility.FromJson<Layout>(AssetDatabase.LoadAssetAtPath<TextAsset>(LayoutPath).text);
            // FBX 里的子网格顺序不等于 Blender 的材质槽顺序，所以按导入结果里的材质名换成场景用的材质
            var kit = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath).GetComponentsInChildren<MeshRenderer>()
                .ToDictionary(r => r.GetComponent<MeshFilter>().sharedMesh.name.Replace("__x", ""));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var groups = new Dictionary<string, Transform>();

            foreach (var inst in layout.instances)
            {
                if (!groups.TryGetValue(inst.group, out var parent))
                {
                    parent = new GameObject(inst.group).transform;
                    groups[inst.group] = parent;
                }
                var go = new GameObject(inst.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(V(inst.position, 0), Quaternion.LookRotation(V(inst.rotation, 3), V(inst.rotation, 0)));
                go.transform.localScale = V(inst.scale, 0);
                go.GetComponent<MeshFilter>().sharedMesh = kit[inst.mesh].GetComponent<MeshFilter>().sharedMesh;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterials = kit[inst.mesh].sharedMaterials.Select(m => materials[m.name]).ToArray();
                if (inst.name.StartsWith("Decal") || inst.name.StartsWith("Screen"))
                {
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    go.transform.position += go.transform.TransformDirection(Vector3.left) * 0.004f;   // 防深度冲突
                }
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            }

            BuildLights(layout);
            BuildEnvironment();
            BuildCamera(layout.cameras.First(c => c.name == "CAM_Hero"));

            EditorSceneManager.SaveScene(scene, ScenePath);
            BakeProbes();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Corridor] 场景已生成：{layout.instances.Length} 个实例，{kit.Count} 个共用网格");
        }

        static Vector3 V(float[] a, int i) => new Vector3(a[i], a[i + 1], a[i + 2]);

        static void ConfigureImporters()
        {
            var model = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
            model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            model.materialLocation = ModelImporterMaterialLocation.InPrefab;
            model.importAnimation = false;
            model.importNormals = ModelImporterNormals.Import;
            model.importCameras = model.importLights = false;
            model.bakeAxisConversion = false;
            model.SaveAndReimport();

            var tex = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
            tex.alphaIsTransparency = true;
            tex.maxTextureSize = 2048;
            tex.SaveAndReimport();

            var space = (TextureImporter)AssetImporter.GetAtPath(SpacePath);
            space.mipmapEnabled = false;
            space.wrapModeU = TextureWrapMode.Repeat;
            space.wrapModeV = TextureWrapMode.Clamp;
            space.maxTextureSize = 4096;
            space.npotScale = TextureImporterNPOTScale.None;
            space.textureCompression = TextureImporterCompression.CompressedHQ;
            space.SaveAndReimport();
        }

        static Dictionary<string, Material> BuildMaterials()
        {
            if (!AssetDatabase.IsValidFolder(MaterialDir))
                AssetDatabase.CreateFolder(Root, "Materials");
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            var d = new Dictionary<string, Material>();

            // 色值与 Visual Design Brief 的色板一致
            Opaque(d, "M_WarmWhite_Matte", "#F0F0E9", 0f, 0.55f);
            Opaque(d, "M_LightGray_Matte", "#D4D7D8", 0f, 0.65f);
            Opaque(d, "M_Silver_Brushed", "#92999D", 0.3f, 0.5f);
            Opaque(d, "M_SafetyOrange", "#E77D35", 0f, 0.55f);
            Emissive(d, "M_Emissive_White", "#FFF8EC", 3.2f);
            Emissive(d, "M_Emissive_Cove", "#FFF8EC", 4f);
            Emissive(d, "M_Emissive_Cyan", "#43BFC8", 1.3f);
            Emissive(d, "M_Emissive_Orange", "#E77D35", 1.2f);
            // 舱外结构：聚光灯照不到的远处也要可见，用少量自发光垫底
            Emissive(d, "M_Ext_White", "#F0F0E9", 0.28f);
            Emissive(d, "M_Ext_Steel", "#92999D", 0.14f);

            var glass = Opaque(d, "M_Glass", "#16262C", 0f, 0.95f);
            Transparent(glass, 0.05f);   // 舷窗是三层玻璃叠加
            glass.SetFloat("_SpecularHighlights", 0f);
            glass.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");

            var decal = Opaque(d, "M_Decal_Atlas", "#FFFFFF", 0f, 0.5f);
            decal.SetTexture("_BaseMap", atlas);
            Transparent(decal, 1f);

            var screen = Opaque(d, "M_Terminal_Screen", "#040808", 0f, 0.85f);
            screen.EnableKeyword("_EMISSION");
            screen.SetTexture("_EmissionMap", atlas);
            screen.SetColor("_EmissionColor", Color.white * 1.3f);
            screen.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            foreach (var m in d.Values)
                EditorUtility.SetDirty(m);
            return d;
        }

        static Material Opaque(Dictionary<string, Material> d, string name, string hex, float metal, float smooth)
        {
            var path = $"{MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            ColorUtility.TryParseHtmlString(hex, out var c);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", metal);
            m.SetFloat("_Smoothness", smooth);
            d[name] = m;
            return m;
        }

        static void Emissive(Dictionary<string, Material> d, string name, string hex, float intensity)
        {
            var m = Opaque(d, name, hex, 0f, 0.5f);
            ColorUtility.TryParseHtmlString(hex, out var c);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c.linear * intensity);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;  // URP 按这个标记决定是否保留 _EMISSION
        }

        static void Transparent(Material m, float alpha)
        {
            var c = m.GetColor("_BaseColor");
            c.a = alpha;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        static void BuildLights(Layout layout)
        {
            var parent = new GameObject("Corridor_Lights").transform;
            var cool = new Color(0.95f, 0.97f, 1f);

            // 顶灯：每个发光天花板模块一盏柔光聚光灯
            foreach (var inst in layout.instances.Where(i => i.mesh == "SM_Ceiling_2x2_Light"))
            {
                var pos = V(inst.position, 0) + new Vector3(0f, 3.45f, -1f);
                var light = Light(parent, $"Light_{inst.name}", LightType.Spot, pos, cool, 11f, 8f);
                light.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                light.spotAngle = 125f;
                light.innerSpotAngle = 35f;
                light.shadows = LightShadows.Soft;
            }

            // 舱外阳光：聚光灯朝远离走廊的方向照，不会漏进走廊
            for (var z = -10; z <= 50; z += 30)
            {
                var sun = Light(parent, $"Sun_{z}", LightType.Spot, new Vector3(-3f, 10f, z), new Color(1f, 0.97f, 0.92f), 320f, 160f);
                sun.transform.rotation = Quaternion.LookRotation(new Vector3(-1f, -0.35f, -0.5f));
                sun.spotAngle = 100f;
                sun.innerSpotAngle = 60f;
                sun.shadows = LightShadows.None;
            }

            // 隐藏灯带：灯离斜面远一些、范围大一些，避免出现一块块光斑
            foreach (var inst in layout.instances.Where(i => i.mesh == "SM_Cornice_2m"))
            {
                var pos = new Vector3(Mathf.Sign(inst.position[0]) * 1.1f, 2.7f, inst.position[2] - Mathf.Sign(inst.position[0]));
                var light = Light(parent, $"Cove_{inst.name}", LightType.Point, pos, cool, 0.3f, 3.2f);
                light.shadows = LightShadows.None;
            }

            // 反射探针：让地面和金属反射出顶灯，这是低环境光下质感的主要来源
            var probes = new GameObject("Corridor_Probes").transform;
            for (var i = 0; i < 4; i++)
            {
                var go = new GameObject($"Probe_{i}");
                go.transform.SetParent(probes, false);
                go.transform.position = new Vector3(0f, 1.7f, -2.5f - i * 5f);
                var probe = go.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Baked;
                probe.boxProjection = true;
                probe.size = new Vector3(4.2f, 3.8f, 6f);
                probe.center = new Vector3(0f, 0.05f, 0f);
                probe.resolution = 256;
                probe.hdr = true;
                probe.blendDistance = 0.5f;
            }
        }

        static void BakeProbes()
        {
            var i = 0;
            foreach (var probe in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.InstanceID))
                Lightmapping.BakeReflectionProbe(probe, $"{Root}/Textures/Reflection_{i++}.exr");
        }

        static Light Light(Transform parent, string name, LightType type, Vector3 pos, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            return l;
        }

        static void BuildEnvironment()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.23f, 0.24f, 0.255f);
            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Panoramic"));
                AssetDatabase.CreateAsset(sky, SkyPath);
            }
            sky.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(SpacePath));
            sky.SetFloat("_Rotation", SkyRotation);
            sky.SetFloat("_Exposure", 1f);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
            RenderSettings.customReflectionTexture = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 1f;

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumePath);
            }
            foreach (var c in profile.components.ToArray())
            {
                profile.Remove(c.GetType());
                UnityEngine.Object.DestroyImmediate(c, true);
            }
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.6f);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);
            var color = profile.Add<ColorAdjustments>(true);
            color.contrast.Override(10f);
            color.colorFilter.Override(new Color(0.98f, 0.99f, 1f));
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.5f);
            foreach (var c in profile.components)
                AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);

            var go = new GameObject("Corridor_Volume");
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.sharedProfile = profile;
        }

        static void BuildCamera(Cam cam)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.SetPositionAndRotation(V(cam.position, 0), Quaternion.LookRotation(V(cam.forward, 0), V(cam.up, 0)));
            var c = go.AddComponent<Camera>();
            c.nearClipPlane = 0.05f;
            c.farClipPlane = 1500f;
            c.usePhysicalProperties = false;
            // Blender 的 sensor 是水平尺寸，16:9 下换算成垂直 FOV
            c.fieldOfView = 2f * Mathf.Rad2Deg * Mathf.Atan(cam.sensor * 9f / 16f / (2f * cam.lens));
            c.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            c.clearFlags = CameraClearFlags.Skybox;
            go.AddComponent<AudioListener>();
            go.AddComponent<CorridorWalker>();
        }
    }
}
