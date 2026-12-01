// P1-1: Blender module kit + placement manifest. Physics pivots and tuned gameplay
// data stay in Level2ShaftBuilder / the existing scene; only presentation is replaced.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level2Shaft
{
    public static class ShaftArtBuilder
    {
        private const string Root = "Assets/_Prototypes/Level2Shaft";
        private const string FbxPath = Root + "/Meshes/SM_ShaftKit.fbx";
        private const string LayoutPath = Root + "/Meshes/shaft_layout.json";
        private const string ArtRoot = "L2 · Industrial Shaft";
        private const string SharedMaterials = "Assets/_Prototypes/Corridor/Materials/";

        private sealed class Instance
        {
            public string name, mesh, group;
            public float[] position, scale;
            public float yaw;
        }

        private sealed class Layout
        {
            public int version;
            public float shaftTop;
            public Instance[] instances;
            public GravityCable[] gravityCables;
            public Lens camera;
        }

        private sealed class Lens { public float fov; }

        private sealed class GravityCable
        {
            public float[] anchor;
            public float length, width;
        }

        [MenuItem("SignalLost/关卡 2/P1-1 升级现有场景")]
        public static void Upgrade()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(Level2ShaftBuilder.ScenePath);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        public static void Apply(Scene scene)
        {
            var layout = JsonConvert.DeserializeObject<Layout>(File.ReadAllText(LayoutPath));
            if (layout == null || layout.version != 3 || layout.instances == null || layout.gravityCables?.Length != 4)
                throw new InvalidDataException("Unsupported or missing L2 Blender placement manifest.");
            ConfigureImporter();
            var imported = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (imported == null) throw new FileNotFoundException("Export the Blender shaft kit first.", FbxPath);
            var kit = imported.GetComponentsInChildren<MeshRenderer>()
                .ToDictionary(r => r.GetComponent<MeshFilter>().sharedMesh.name, r => r);
            var materials = BuildMaterials();
            // Fail before changing the scene if any module/material is missing.
            foreach (var name in layout.instances.Select(i=>i.mesh).Concat(new[]{"SM_Shaft_HarnessWeight","SM_Shaft_SocketMount"}).Distinct())
            {
                if (!kit.ContainsKey(name)) throw new InvalidDataException("Missing module: " + name);
                foreach (var material in kit[name].sharedMaterials)
                    if (material == null || !materials.ContainsKey(BaseName(material.name)))
                        throw new InvalidDataException("Missing shared material on " + name);
            }

            GameObject Find(string name) => scene.GetRootGameObjects().Single(g => g.name == name);
            var shaft = Find("Shaft").transform;
            var platform = Find("Platform").transform;
            var plug = Find("Plug").transform;
            var socket1 = Find("Socket 1").transform;
            var socket2 = Find("Socket 2").transform;
            var lights = Find("Lights").GetComponent<ShaftLights>();
            var camera = Find("Robot Camera").GetComponent<Camera>();

            // Position-only correction. Preserve the original -12 degree pitch,
            // pendulum view reference and all phone direction mappings. The
            // user-requested wider lens comes from the Blender manifest.
            camera.transform.position = new Vector3(0f, camera.transform.position.y, camera.transform.position.z);
            camera.fieldOfView=layout.camera.fov;

            foreach (var root in scene.GetRootGameObjects().Where(g => g.name == ArtRoot)) Object.DestroyImmediate(root);
            foreach (var parent in new[] { plug, socket1, socket2 })
            {
                var old = parent.Find("P1 Visuals");
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            var parts = scene.GetRootGameObjects().SingleOrDefault(g=>g.name=="Parts");
            if(parts!=null) Object.DestroyImmediate(parts);
            // Rebuild only the platform footprint. The original full-width
            // invisible colliders must not leave a floor across the new void.
            foreach(var child in platform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            BuildSmallPlatformColliders(platform);
            Disable(shaft.Find("Wall"));
            Disable(shaft.Find("Ribs"));
            Disable(shaft.Find("Catwalk Upper"));
            Disable(shaft.Find("Catwalk Lower"));
            Disable(shaft.Find("Hub"));
            Disable(shaft.Find("Pulley"));
            // The gameplay hoist stays at y=29; only the architectural shell
            // extends upwards. Moving the pendulum anchor would change the game.
            shaft.Find("Ceiling").position = new Vector3(0f,layout.shaftTop+.25f,0f);
            Disable(platform);
            Disable(plug);
            foreach (var socket in new[] { socket1, socket2 })
                foreach (var renderer in socket.GetComponentsInChildren<Renderer>())
                    if (renderer.name != "Bracket") renderer.enabled = false;
            foreach (var renderer in lights.GetComponentsInChildren<Renderer>()) renderer.enabled = false;

            var art = new GameObject(ArtRoot).transform;
            SceneManager.MoveGameObjectToScene(art.gameObject, scene);
            var groups = new Dictionary<string, Transform>();
            foreach (var pair in new[] { ("Plug", plug), ("Socket1", socket1), ("Socket2", socket2) })
            {
                var child = new GameObject("P1 Visuals").transform;
                child.SetParent(pair.Item2, false);
                groups[pair.Item1] = child;
            }
            var tiers = new List<Renderer>();
            var indicators1 = new List<Renderer>();
            var indicators2 = new List<Renderer>();
            foreach (var inst in layout.instances)
            {
                if (!groups.TryGetValue(inst.group, out var parent))
                {
                    parent = new GameObject(inst.group).transform;
                    parent.SetParent(art, false);
                    groups.Add(inst.group, parent);
                }
                var source = kit[inst.mesh];
                var go = new GameObject(inst.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(parent, false);
                go.transform.SetLocalPositionAndRotation(V(inst.position), Quaternion.Euler(0f, inst.yaw, 0f));
                go.transform.localScale = V(inst.scale);
                go.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials.Select(m => materials[BaseName(m.name)]).ToArray();
                renderer.receiveShadows = true;
                var moving = inst.group == "Plug";
                var dynamicLight = inst.group == "LightTiers" || inst.mesh == "SM_Shaft_SocketStatus";
                if (dynamicLight)
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    if (inst.group == "LightTiers") tiers.Add(renderer);
                    else if (inst.group == "Socket1") indicators1.Add(renderer);
                    else if (inst.group == "Socket2") indicators2.Add(renderer);
                }
                // Dynamic property blocks must remain independent from batching.
                if (!moving && !dynamicLight && inst.group != "Glazing" && inst.group != "Space")
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                if (inst.group == "Space") renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            // A visual socket mount bridges the near wall gap, entirely behind
            // the mouth; keep the original analytical housing/capture volumes.
            AddMount(socket1, kit, materials);
            BuildGravityCables(art,layout,kit,materials,Find("Cable").GetComponent<CablePendulum>(),Find("Level").GetComponent<ShaftLevel>());
            // Environment exemplars are entirely visual: only the two original
            // target ShaftSockets participate in the live pendulum simulation.
            SerializedArray(socket1.GetComponent<ShaftSocket>(), "indicators", indicators1.ToArray());
            SerializedArray(socket2.GetComponent<ShaftSocket>(), "indicators", indicators2.ToArray());
            foreach (var socket in new[] {socket1,socket2})
            {
                var status = new GameObject("Local red caution beacon",typeof(Light));
                status.transform.SetParent(socket.Find("P1 Visuals"),false);
                status.transform.localPosition = new Vector3(0f,1.1f,-.35f);
                var lamp=status.GetComponent<Light>();
                lamp.type=LightType.Point;
                lamp.color=new Color(1f,.035f,.025f);
                lamp.range=4f;
                lamp.intensity=0f;
                lamp.shadows=LightShadows.None;
                var data=new SerializedObject(socket.GetComponent<ShaftSocket>());
                data.FindProperty("statusLamp").objectReferenceValue=lamp;
                data.FindProperty("targetColor").colorValue=new Color(1f,.035f,.025f);
                data.FindProperty("idleColor").colorValue=new Color(.09f,.035f,.04f);
                data.FindProperty("lockedColor").colorValue=new Color(.18f,.9f,.75f);
                data.FindProperty("rejectColor").colorValue=new Color(1f,.42f,.05f);
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            tiers.Sort((a,b) => a.transform.position.y.CompareTo(b.transform.position.y));
            SerializedArray(lights, "rings", tiers.ToArray());
            var lightData = new SerializedObject(lights);
            lightData.FindProperty("ambientOff").colorValue = new Color(.055f,.065f,.08f);
            lightData.FindProperty("ambientOn").colorValue = new Color(.20f,.22f,.25f);
            lightData.FindProperty("onColor").colorValue = new Color(.94f,.97f,1f);
            lightData.FindProperty("offColor").colorValue = new Color(.025f,.03f,.035f);
            lightData.FindProperty("interval").floatValue = .16f;
            lightData.ApplyModifiedPropertiesWithoutUndo();

            foreach (var lamp in lights.GetComponentsInChildren<Light>())
            {
                if (lamp.name.StartsWith("Emergency"))
                {
                    lamp.color = new Color(1f,.035f,.025f);
                    lamp.intensity = lamp.name=="Emergency Platform" ? 3f : 6f;
                    lamp.range = 12f;
                }
                if (lamp.type == LightType.Directional)
                {
                    lamp.color = new Color(.8f,.86f,.95f);
                    lamp.intensity=.16f;
                }
            }
            var plugLight=plug.GetComponentInChildren<Light>();
            plugLight.color=new Color(.9f,.95f,1f);
            plugLight.intensity=5f;
            plugLight.range=9f;
            BuildWindowLights(art);
            BuildVolume(art);
            // White surfaces remain white; failure atmosphere comes from light
            // pools and depth fog instead of black/high-metallic base colours.
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.055f,.065f,.08f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = .009f;
            RenderSettings.fogColor = new Color(.008f,.012f,.02f);
            RenderSettings.skybox=null;
            RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture=null;
            RenderSettings.reflectionIntensity=.12f;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor = RenderSettings.fogColor;
            camera.farClipPlane=500f;
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            cameraData.renderPostProcessing = true;

            foreach (var renderer in shaft.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled))
                renderer.sharedMaterial = materials[renderer.name == "Ceiling" ? "M_WarmWhite_Matte" : "M_Shaft_Recess"];
            foreach (var renderer in Find("Pipe").GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterial = materials[renderer.name == "Pipe" ? "M_LightGray_Matte" : "M_Silver_Brushed"];
            foreach (var renderer in socket2.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Bracket"))
                renderer.sharedMaterial = materials["M_Silver_Brushed"];
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[L2 P1-1] {layout.instances.Length} instances, {kit.Count} shared Blender modules. Camera centred at {camera.transform.position}.");
        }

        private static void BuildSmallPlatformColliders(Transform platform)
        {
            void Box(string name,Vector3 centre,Vector3 size)
            {
                var go=new GameObject(name,typeof(BoxCollider));
                go.transform.SetParent(platform,false);
                go.transform.localPosition=centre;
                go.GetComponent<BoxCollider>().size=size;
            }
            Box("Small cantilever deck",new Vector3(0f,-.2f,-14.8f),new Vector3(3.2f,.4f,8f));
            Box("Front toe curb",new Vector3(0f,.12f,-10.8f),new Vector3(3.2f,.24f,.12f));
            Box("Rear toe curb",new Vector3(0f,.12f,-18.8f),new Vector3(3.2f,.24f,.12f));
            foreach(var x in new[]{-1.6f,1.6f})
                Box("Side toe curb",new Vector3(x,.12f,-14.8f),new Vector3(.12f,.24f,8f));
        }

        private static void BuildGravityCables(Transform art, Layout layout,Dictionary<string,MeshRenderer> kit,
            Dictionary<string,Material> materials,CablePendulum pendulum,ShaftLevel level)
        {
            var root=new GameObject("Foreground gravity witnesses",typeof(ShaftGravityCables));
            root.transform.SetParent(art,false);
            var component=root.GetComponent<ShaftGravityCables>();
            var data=new SerializedObject(component);
            data.FindProperty("pendulum").objectReferenceValue=pendulum;
            var strands=data.FindProperty("strands");
            strands.arraySize=layout.gravityCables.Length;
            for(var i=0;i<layout.gravityCables.Length;i++)
            {
                var spec=layout.gravityCables[i];
                var go=new GameObject("Free lead "+i,typeof(LineRenderer));
                go.transform.SetParent(root.transform,false);
                go.transform.position=V(spec.anchor);
                var line=go.GetComponent<LineRenderer>();
                line.sharedMaterial=materials["M_Silver_Brushed"];
                line.widthMultiplier=spec.width;
                line.numCapVertices=4;
                line.numCornerVertices=3;
                line.generateLightingData=true;
                var end=new GameObject("Weighted connector "+i,typeof(MeshFilter),typeof(MeshRenderer));
                end.transform.SetParent(root.transform,false);
                var source=kit["SM_Shaft_HarnessWeight"];
                end.GetComponent<MeshFilter>().sharedMesh=source.GetComponent<MeshFilter>().sharedMesh;
                end.GetComponent<MeshRenderer>().sharedMaterials=source.sharedMaterials.Select(m=>materials[BaseName(m.name)]).ToArray();
                var strand=strands.GetArrayElementAtIndex(i);
                strand.FindPropertyRelative("line").objectReferenceValue=line;
                strand.FindPropertyRelative("weight").objectReferenceValue=end.transform;
                strand.FindPropertyRelative("length").floatValue=spec.length;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            var levelData=new SerializedObject(level);
            levelData.FindProperty("gravityCables").objectReferenceValue=component;
            levelData.ApplyModifiedPropertiesWithoutUndo();
            component.ResetCables();
        }

        private static void BuildWindowLights(Transform art)
        {
            var root=new GameObject("Porthole light pools").transform;
            root.SetParent(art,false);
            foreach(var y in new[]{8.5f,29.5f,50.5f,71.5f,92.5f})
                foreach(var angle in new[]{0f,90f,180f,270f})
                {
                    var a=angle*Mathf.Deg2Rad;
                    var go=new GameObject($"Soft starlight {y} / {angle}",typeof(Light));
                    go.transform.SetParent(root,false);
                    go.transform.position=new Vector3(18f*Mathf.Sin(a),y,18f*Mathf.Cos(a));
                    go.transform.rotation=Quaternion.LookRotation(new Vector3(-Mathf.Sin(a),-.22f,-Mathf.Cos(a)));
                    var light=go.GetComponent<Light>();
                    light.type=LightType.Spot;
                    light.color=new Color(.75f,.85f,1f);
                    light.intensity=8f;
                    light.range=25f;
                    light.spotAngle=100f;
                    light.innerSpotAngle=50f;
                    light.shadows=LightShadows.None;
                }
        }

        private static void BuildVolume(Transform art)
        {
            var path=Root+"/ShaftVolume.asset";
            var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if(profile==null)
            {
                profile=ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile,path);
            }
            if(!profile.TryGet<Bloom>(out var bloom)) { bloom=profile.Add<Bloom>(true); AssetDatabase.AddObjectToAsset(bloom,profile); }
            bloom.threshold.Override(.85f);
            bloom.intensity.Override(.38f);
            bloom.scatter.Override(.55f);
            if(!profile.TryGet<Tonemapping>(out var tone)) { tone=profile.Add<Tonemapping>(true); AssetDatabase.AddObjectToAsset(tone,profile); }
            tone.mode.Override(TonemappingMode.Neutral);
            if(!profile.TryGet<ColorAdjustments>(out var color)) { color=profile.Add<ColorAdjustments>(true); AssetDatabase.AddObjectToAsset(color,profile); }
            color.contrast.Override(12f);
            color.colorFilter.Override(Color.white);
            EditorUtility.SetDirty(profile);
            var go=new GameObject("Shaft low key volume",typeof(Volume));
            go.transform.SetParent(art,false);
            var volume=go.GetComponent<Volume>();
            volume.isGlobal=true;
            volume.sharedProfile=profile;
        }

        private static void AddMount(Transform socket, Dictionary<string, MeshRenderer> kit, Dictionary<string, Material> materials)
        {
            var source = kit["SM_Shaft_SocketMount"];
            var go = new GameObject("Wall mounting cradle", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(socket.Find("P1 Visuals"), false);
            go.transform.localPosition = new Vector3(0f,0f,1.6f);
            go.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            go.GetComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials.Select(m => materials[BaseName(m.name)]).ToArray();
        }

        private static void ConfigureImporter()
        {
            AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceSynchronousImport);
            var model = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
            model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            model.materialLocation = ModelImporterMaterialLocation.InPrefab;
            model.importAnimation = model.importCameras = model.importLights = false;
            model.importNormals = ModelImporterNormals.Import;
            model.bakeAxisConversion = false;
            model.isReadable = false;
            model.SaveAndReimport();
        }

        private static Dictionary<string, Material> BuildMaterials()
        {
            var result = new Dictionary<string, Material>();
            foreach (var name in new[] { "M_WarmWhite_Matte", "M_LightGray_Matte", "M_Silver_Brushed", "M_SafetyOrange", "M_Emissive_Orange", "M_Emissive_Cyan" })
                result[name] = AssetDatabase.LoadAssetAtPath<Material>(SharedMaterials + name + ".mat")
                    ?? throw new FileNotFoundException("Missing Corridor shared material: " + name);
            result["M_Shaft_Recess"] = LocalMaterial("M_Shaft_Recess", "#343F44", .15f, .45f, 0f);
            result["M_Shaft_Status"] = LocalMaterial("M_Shaft_Status", "#FF0906", 0f, .5f, 1.8f);
            result["M_Shaft_Light"] = LocalMaterial("M_Shaft_Light", "#F0F5FF", 0f, .5f, 3.2f);
            result["M_Shaft_SocketRed"] = LocalMaterial("M_Shaft_SocketRed", "#AE2631", .05f, .45f, 0f);
            result["M_Shaft_Exterior"] = LocalMaterial("M_Shaft_Exterior", "#92999D", .3f, .45f, .22f);
            var stars=LocalMaterial("M_Shaft_Stars", "#CBD9ED", 0f,.5f,0f);
            stars.shader=Shader.Find("SignalLost/ShaftSpace");
            stars.SetColor("_BaseColor",new Color(.74f,.83f,1f)*2f);
            EditorUtility.SetDirty(stars);
            result["M_Shaft_Stars"]=stars;
            var glass=LocalMaterial("M_Shaft_Glass","#FFFFFF",0f,.92f,0f);
            var clear=glass.GetColor("_BaseColor"); clear.a=.035f;
            glass.SetColor("_BaseColor",clear);
            glass.SetFloat("_Surface",1f);
            glass.SetFloat("_Blend",0f);
            glass.SetFloat("_BlendModePreserveSpecular",0f);
            glass.SetFloat("_SpecularHighlights",0f);
            glass.SetFloat("_EnvironmentReflections",0f);
            glass.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            glass.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            glass.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            glass.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_ZWrite",0f);
            glass.SetFloat("_Cull",(float)CullMode.Off);
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.SetOverrideTag("RenderType","Transparent");
            glass.renderQueue=(int)RenderQueue.Transparent;
            EditorUtility.SetDirty(glass);
            result["M_Shaft_Glass"]=glass;
            return result;
        }

        private static Material LocalMaterial(string name, string hex, float metal, float smooth, float emission)
        {
            var path = Root + "/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            ColorUtility.TryParseHtmlString(hex, out var color);
            material.SetColor("_BaseColor", color);
            if(material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metal);
            if(material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smooth);
            if (emission > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color.linear * emission);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static string BaseName(string name) => System.Text.RegularExpressions.Regex.Replace(name, @"\.\d{3}$", "");
        private static Vector3 V(float[] v) => new(v[0], v[1], v[2]);
        private static void Disable(Transform root)
        {
            if (root == null) return;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
        }
        private static void SerializedArray(Object target, string field, Object[] values)
        {
            var data = new SerializedObject(target);
            var array = data.FindProperty(field);
            array.arraySize = values.Length;
            for (var i=0; i<values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
