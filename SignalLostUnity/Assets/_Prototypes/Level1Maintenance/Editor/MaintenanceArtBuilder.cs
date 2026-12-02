using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using SignalLost.Core.Art;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level1Maintenance.Editor
{
    public static class MaintenanceArtBuilder
    {
        public const string ArmRoot = "Assets/_Core/Art/FirstPersonArm";
        public const string PrefabPath = ArmRoot + "/FirstPersonManipulator.prefab";
        private const string Root = MaintenanceBuilder.Root;
        private const string Visuals = "P1 Visuals";
        private const string Shared = "Assets/_Prototypes/Corridor/Materials/";
        private sealed class Instance { public string mesh, group, role; public float[] position; }
        private sealed class Layout { public int version; public string units; public Instance[] instances; public Arm arm; }
        private sealed class Arm { public float[] anchor, wrist; }

        [MenuItem("SignalLost/第一关/P1-1 升级精模")]
        public static void Upgrade()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before upgrading art.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(MaintenanceBuilder.ScenePath);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        public static void Apply(Scene scene)
        {
            var layout = JsonConvert.DeserializeObject<Layout>(File.ReadAllText(Root + "/Meshes/maintenance_layout.json"));
            if (layout?.version != 1 || layout.units != "metres" || layout.instances == null || layout.arm == null)
                throw new InvalidDataException("Export the P1-1 maintenance kit using build_maintenance.py first.");
            var kit = new Dictionary<string, MeshRenderer>();
            foreach (var path in new[] {Root + "/Meshes/SM_MaintenanceKit.fbx", ArmRoot + "/Meshes/SM_FirstPersonArm.fbx"})
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) throw new FileNotFoundException("Missing art kit", path);
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.importAnimation = importer.importCameras = importer.importLights = false;
                importer.importNormals = ModelImporterNormals.Import;
                importer.bakeAxisConversion = false;
                importer.SaveAndReimport();
                foreach (var r in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshRenderer>())
                    kit.Add(r.GetComponent<MeshFilter>().sharedMesh.name, r);
            }
            var materials = Materials();
            foreach (var item in layout.instances)
            {
                if (!kit.ContainsKey(item.mesh)) throw new InvalidDataException("Missing module " + item.mesh);
                foreach (var m in kit[item.mesh].sharedMaterials)
                    if (m == null || !materials.ContainsKey(m.name)) throw new InvalidDataException("Unmapped material on " + item.mesh);
            }
            var level = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MaintenanceLevel>()).Single();
            var station = level.station;
            var gripperPosition = station.InverseTransformPoint(level.gripper.position);
            var gripperRotation = Quaternion.Inverse(station.rotation) * level.gripper.rotation;
            // Preserve physics and all gameplay pivots. Hide only superseded surfaces.
            foreach (var r in station.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.GetComponent<TextMesh>() != null || r.transform.IsChildOf(level.socketGhost)) continue;
                r.enabled = false;
            }
            foreach (var t in station.GetComponentsInChildren<Transform>(true).Where(t => t.name == Visuals).ToArray())
                Object.DestroyImmediate(t.gameObject);
            var oldArm = station.Find("FirstPersonManipulator");
            var hadOldArm = oldArm != null;
            if (oldArm != null) Object.DestroyImmediate(oldArm.gameObject);

            var groups = new Dictionary<string, Transform>
            {
                ["Station"] = Group(station), ["Cover"] = Group(level.coverHinge)
            };
            for (var i = 0; i < 4; i++) groups["Module"+i] = Group(level.modules[i].transform);
            for (var i = 0; i < 3; i++)
            {
                groups["Slot"+i] = Group(level.slots[i]);
                groups["Bolt"+i] = Group(level.bolts[i].transform);
            }
            var armObject = new GameObject("FirstPersonManipulator", typeof(FirstPersonArmVisual));
            armObject.transform.SetParent(station, false);
            var arm = armObject.GetComponent<FirstPersonArmVisual>();
            arm.anchor = V(layout.arm.anchor); arm.wristOffset = V(layout.arm.wrist);
            foreach (var name in new[] {"Gripper", "LeftFinger", "RightFinger", "Base", "Elbow", "UpperLink", "Forearm"})
                groups[name] = new GameObject(name).transform;
            groups["Gripper"].SetParent(armObject.transform, false);
            groups["Gripper"].SetLocalPositionAndRotation(gripperPosition, gripperRotation);
            foreach (var name in new[] {"LeftFinger", "RightFinger"}) groups[name].SetParent(groups["Gripper"], false);
            groups["LeftFinger"].localPosition = new Vector3(-.14f,0,.1f);
            groups["RightFinger"].localPosition = new Vector3(.14f,0,.1f);
            foreach (var name in new[] {"Base", "Elbow", "UpperLink", "Forearm"}) groups[name].SetParent(armObject.transform, false);
            // The old target is removed only after its pose has been copied.
            if (!hadOldArm) Object.DestroyImmediate(level.gripper.gameObject);
            arm.target = level.gripper = groups["Gripper"];
            arm.leftFinger = level.leftFinger = groups["LeftFinger"];
            arm.rightFinger = level.rightFinger = groups["RightFinger"];
            arm.baseJoint = groups["Base"]; arm.elbow = groups["Elbow"];
            arm.upperLink = groups["UpperLink"]; arm.forearm = groups["Forearm"];

            var renderers = new Dictionary<string,List<(Renderer renderer,string role)>>();
            foreach (var item in layout.instances)
            {
                var source = kit[item.mesh];
                var go = new GameObject(item.mesh, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(groups[item.group], false);
                go.transform.localPosition = V(item.position);
                go.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials.Select(m => materials[m.name]).ToArray();
                if (!renderers.ContainsKey(item.group)) renderers[item.group] = new();
                renderers[item.group].Add((renderer,item.role));
                if (item.group == "Station" || item.group.StartsWith("Slot"))
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }
            for (var i = 0; i < 4; i++) Bind(level.modules[i], renderers["Module"+i]);
            for (var i = 0; i < 3; i++) Bind(level.bolts[i], renderers["Bolt"+i]);
            arm.RefreshPose();
            // Prefab is a complete independent rig with internal references only.
            PrefabUtility.SaveAsPrefabAsset(armObject, PrefabPath);
            MaintenanceLighting.Apply(scene, level);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[L1 Art] Blender precision kit + shared first-person manipulator applied.");
        }

        private static void Bind(MaintenancePart part, List<(Renderer renderer,string role)> renderers)
        {
            part.gripRenderers = renderers.Where(r => r.role == "grip").Select(r => r.renderer).ToArray();
            part.highlightRenderers = renderers.Where(r => r.role == "body").Select(r => r.renderer).ToArray();
            part.lamps = renderers.Where(r => r.role == "lamp").Select(r => r.renderer).ToArray();
            EditorUtility.SetDirty(part);
        }
        private static Transform Group(Transform parent)
        {
            var root = new GameObject(Visuals).transform;
            root.SetParent(parent,false);
            return root;
        }
        private static Vector3 V(float[] v) => new(v[0],v[1],v[2]);
        private static Dictionary<string, Material> Materials()
        {
            var result = new Dictionary<string, Material>();
            foreach (var n in new[] {"M_WarmWhite_Matte","M_LightGray_Matte","M_Silver_Brushed","M_SafetyOrange","M_Emissive_Cyan"})
                result[n] = AssetDatabase.LoadAssetAtPath<Material>(Shared+n+".mat") ?? throw new FileNotFoundException(n);
            result["M_Status"] = AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/M_Status.mat") ?? throw new FileNotFoundException("M_Status");
            var path = ArmRoot+"/M_Maintenance_Recess.mat";
            var recess = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (recess == null)
            {
                recess = new Material(result["M_LightGray_Matte"]) { name = "M_Maintenance_Recess" };
                ColorUtility.TryParseHtmlString("#343F44",out var color);
                recess.SetColor("_BaseColor",color);
                recess.SetFloat("_Metallic",.15f); recess.SetFloat("_Smoothness",.35f);
                AssetDatabase.CreateAsset(recess,path);
            }
            result["M_Maintenance_Recess"] = recess;
            return result;
        }
    }
}
