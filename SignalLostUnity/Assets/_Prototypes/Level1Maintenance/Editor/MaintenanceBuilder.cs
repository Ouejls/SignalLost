using System;
using System.Collections.Generic;
using System.Linq;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Corridor;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SignalLost.Prototypes.Level1Maintenance.Editor
{
    public static class MaintenanceBuilder
    {
        public const string Root = "Assets/_Prototypes/Level1Maintenance";
        public const string ScenePath = Root + "/Level1Maintenance.unity";
        private const string Corridor = "Assets/_Prototypes/Corridor";
        private static Material white, gray, steel, orange, cyan, dark, good, labelMaterial;
        private static readonly Dictionary<string, Mesh> meshCache = new();

        [MenuItem("SignalLost/第一关/生成检修舱")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play Mode before rebuilding level 1.");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("Save the active scene before rebuilding level 1.");
            Folder(Root); Folder(Root + "/Meshes"); Folder(Root + "/Materials");
            white = Shared("M_WarmWhite_Matte"); gray = Shared("M_LightGray_Matte"); steel = Shared("M_Silver_Brushed");
            orange = Shared("M_SafetyOrange"); cyan = Shared("M_Emissive_Cyan");
            dark = NewMaterial("M_Recess", new Color(0.075f, 0.105f, 0.12f), false);
            good = NewMaterial("M_Status", new Color(0.38f, 0.9f, 0.6f), true);
            labelMaterial = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/M_WorldLabel.mat");
            if (labelMaterial == null)
            {
                labelMaterial = new Material(Shader.Find("SignalLost/WorldLabel")) { name = "M_WorldLabel" };
                AssetDatabase.CreateAsset(labelMaterial, Root + "/Materials/M_WorldLabel.mat");
            }
            var scene = EditorSceneManager.OpenScene(Corridor + "/Corridor.unity", OpenSceneMode.Single);
            var camera = Camera.main;
            if (camera == null) throw new InvalidOperationException("The corridor template has no main camera.");
            var walker = camera.GetComponent<CorridorWalker>();
            if (walker != null) UnityEngine.Object.DestroyImmediate(walker);

            var station = new GameObject("MaintenanceStation").transform;
            station.SetPositionAndRotation(new Vector3(0, 0, -19.2f), Quaternion.Euler(0, 180, 0));
            var gameplay = new GameObject("Level1_Maintenance", typeof(ArmInputRouter), typeof(MaintenanceLevel), typeof(MaintenanceHud), typeof(ShaftSounds), typeof(MaintenanceAmbient));
            var level = gameplay.GetComponent<MaintenanceLevel>();
            level.station = station; level.viewCamera = camera;
            camera.transform.SetPositionAndRotation(station.TransformPoint(new Vector3(0, 1.82f, -3.6f)), Quaternion.LookRotation(station.TransformDirection(new Vector3(0, -0.015f, 1)), Vector3.up));
            camera.fieldOfView = 45.74733f; camera.nearClipPlane = 0.08f;
            SetSerialized(gameplay.GetComponent<ShaftSounds>(), "volume", 0.55f);

            Box("ServiceBulkhead", station, new Vector3(0, 1.5f, 0.43f), new Vector3(3.98f, 3, 0.18f), gray, 0.08f, true);
            Box("UpperBeam", station, new Vector3(0, 2.87f, 0.25f), new Vector3(3.9f, 0.18f, 0.32f), steel, 0.045f);
            Box("FloorServicePlinth", station, new Vector3(0, 0.16f, 0.12f), new Vector3(3.9f, 0.30f, 0.5f), steel, 0.045f);
            Box("CabinetFrame", station, new Vector3(-0.45f, 1.93f, 0.08f), new Vector3(2.62f, 1.84f, 0.50f), steel, 0.055f, true);
            Box("CabinetRecess", station, new Vector3(-0.45f, 1.93f, -0.19f), new Vector3(2.43f, 1.65f, 0.10f), dark, 0.03f);
            Box("CabinetHeader", station, new Vector3(-0.45f, 2.74f, -0.26f), new Vector3(2.44f, 0.18f, 0.10f), white, 0.02f);
            Label("PWR-01  /  DISTRIBUTION", station, new Vector3(-0.45f, 2.74f, -0.321f), 0.044f, new Color(0.16f, 0.24f, 0.27f));
            Box("Table", station, new Vector3(0, 0.76f, -0.54f), new Vector3(3.78f, 0.14f, 1.55f), gray, 0.045f, true);
            Box("TableFrontRail", station, new Vector3(0, 0.72f, -1.33f), new Vector3(3.78f, 0.18f, 0.07f), steel, 0.02f);
            Box("TableSafetyStripe", station, new Vector3(0, 0.79f, -1.374f), new Vector3(3.62f, 0.035f, 0.014f), orange, 0.006f);
            for (var i = -1; i <= 1; i += 2)
            {
                Box("TableLeg" + i, station, new Vector3(i * 1.52f, 0.37f, -0.55f), new Vector3(0.16f, 0.74f, 0.22f), steel, 0.03f, true);
                Cylinder("SupplyConduit" + i, station, new Vector3(i * 1.84f, 1.55f, 0.08f), 0.065f, 2.65f, steel);
                for (var j = 0; j < 4; j++) Cylinder("ConduitCollar", station, new Vector3(i * 1.84f, 0.5f + j * 0.7f, 0.08f), 0.09f, 0.05f, gray);
            }

            level.slots = new Transform[3];
            level.modules = new MaintenancePart[4];
            var moduleX = new[] { -1.25f, -0.45f, 0.35f };
            for (var i = 0; i < 3; i++)
            {
                var slot = new GameObject("Slot_" + (char)('A' + i)).transform;
                slot.SetParent(station, false); slot.localPosition = new Vector3(moduleX[i], 1.93f, -0.26f);
                Box("SocketBody", slot, new Vector3(0, 0, 0.06f), new Vector3(0.72f, 1.08f, 0.11f), gray, 0.025f);
                Box("SocketDark", slot, new Vector3(0, 0, -0.01f), new Vector3(0.63f, 0.95f, 0.025f), dark, 0.016f);
                Box("AsymmetricKey", slot, new Vector3(-0.25f, 0.36f, -0.035f), new Vector3(0.1f, 0.15f, 0.045f), orange, 0.012f);
                level.slots[i] = slot;
                level.modules[i] = Module(station, level, i, "模块 " + (char)('A' + i), new Vector3(moduleX[i], 1.93f, -0.26f), 0, false);
            }
            for (var i = 0; i < 3; i++) Label(((char)('A' + i)).ToString(), station, new Vector3(moduleX[i], 1.24f, -0.26f), 0.055f, MaintenanceHud.Cyan);
            Box("RackBack", station, new Vector3(1.41f, 1.90f, 0.04f), new Vector3(0.76f, 1.8f, 0.18f), white, 0.045f);
            Box("RackShelf", station, new Vector3(1.41f, 1.35f, -0.16f), new Vector3(0.78f, 0.07f, 0.55f), steel, 0.02f, true);
            Label("SPARE", station, new Vector3(1.41f, 2.65f, -0.07f), 0.048f, new Color(0.18f, 0.27f, 0.29f));
            level.modules[3] = Module(station, level, 3, "备件 B", new Vector3(1.41f, 1.93f, -0.26f), 65f, true);

            var hinge = new GameObject("PanelHinge").transform;
            hinge.SetParent(station, false); hinge.localPosition = new Vector3(-1.70f, 1.93f, -0.52f);
            level.coverHinge = hinge;
            Box("ServiceCover", hinge, new Vector3(1.25f, 0, 0), new Vector3(2.49f, 1.60f, 0.095f), white, 0.045f, true);
            Box("CoverInset", hinge, new Vector3(1.25f, 0.02f, -0.052f), new Vector3(1.94f, 1.10f, 0.016f), gray, 0.035f);
            Box("CoverOrangeStripe", hinge, new Vector3(1.25f, -0.48f, -0.069f), new Vector3(1.89f, 0.045f, 0.016f), orange, 0.005f);
            Label("PWR-01", hinge, new Vector3(1.25f, 0.18f, -0.075f), 0.105f, new Color(0.16f, 0.23f, 0.26f));
            Label("ISOLATE  /  INSPECT  /  RESTORE", hinge, new Vector3(1.25f, -0.13f, -0.075f), 0.032f, new Color(0.22f, 0.31f, 0.33f));
            level.bolts = new MaintenancePart[3];
            var boltPositions = new[] { new Vector3(-1.45f, 2.53f, -0.63f), new Vector3(0.55f, 2.53f, -0.63f), new Vector3(-0.45f, 1.30f, -0.63f) };
            for (var i = 0; i < 3; i++)
            {
                var boltRoot = new GameObject("Bolt_" + (i + 1)).transform;
                boltRoot.SetParent(station, false); boltRoot.localPosition = boltPositions[i];
                var hexHead = HexHead(boltRoot);
                var stem = Cylinder("Thread", boltRoot, new Vector3(0, 0, 0.07f), 0.032f, 0.13f, gray);
                stem.transform.localRotation = Quaternion.Euler(90, 0, 0);
                var driveSlot = Box("DriveSlot", boltRoot, new Vector3(0, 0, -0.035f), new Vector3(0.11f, 0.021f, 0.01f), dark, 0.003f);
                var bolt = boltRoot.gameObject.AddComponent<MaintenancePart>();
                bolt.kind = MaintenancePart.PartKind.Bolt; bolt.index = i; bolt.displayName = "螺栓 " + (i + 1); bolt.level = level;
                bolt.homePosition = boltPositions[i]; bolt.pickHalfSize = new Vector2(0.15f, 0.15f);
                bolt.gripRenderers = new[] { hexHead.GetComponent<Renderer>() };
                bolt.highlightRenderers = new[] { stem.GetComponent<Renderer>(), driveSlot.GetComponent<Renderer>() };
                Body(boltRoot.gameObject, new Vector3(0.18f, 0.18f, 0.18f));
                level.bolts[i] = bolt;
                Label((i + 1).ToString(), hinge, hinge.InverseTransformPoint(station.TransformPoint(boltPositions[i] + new Vector3(0.17f, 0, 0.035f))), 0.035f, new Color(0.22f, 0.31f, 0.33f));
            }

            var ghost = new GameObject("SlotB_AlignmentGhost").transform;
            ghost.SetParent(level.slots[1], false); ghost.localPosition = new Vector3(0, 0, -0.23f);
            Box("Left", ghost, new Vector3(-0.335f, 0, 0), new Vector3(0.016f, 1.01f, 0.012f), cyan, 0.003f);
            Box("Right", ghost, new Vector3(0.335f, 0, 0), new Vector3(0.016f, 1.01f, 0.012f), cyan, 0.003f);
            Box("Top", ghost, new Vector3(0, 0.50f, 0), new Vector3(0.67f, 0.016f, 0.012f), cyan, 0.003f);
            Box("Bottom", ghost, new Vector3(0, -0.50f, 0), new Vector3(0.67f, 0.016f, 0.012f), cyan, 0.003f);
            Box("Key", ghost, new Vector3(-0.25f, 0.36f, -0.01f), new Vector3(0.08f, 0.12f, 0.018f), cyan, 0.006f);
            level.socketGhost = ghost; ghost.gameObject.SetActive(false);

            var claw = new GameObject("RobotEndEffector").transform;
            claw.SetParent(station, false); claw.localPosition = new Vector3(0, 1.8f, -0.8f);
            Box("ClawHousing", claw, new Vector3(0, -0.015f, -0.10f), new Vector3(0.23f, 0.18f, 0.20f), white, 0.04f);
            Box("ClawMotor", claw, new Vector3(0, 0, -0.22f), new Vector3(0.16f, 0.13f, 0.08f), steel, 0.025f);
            Box("ClawStatus", claw, new Vector3(0, 0.045f, -0.207f), new Vector3(0.07f, 0.021f, 0.018f), cyan, 0.004f);
            level.leftFinger = Finger(claw, -1); level.rightFinger = Finger(claw, 1); level.gripper = claw;
            level.workLights = new Light[2];
            for (var i = 0; i < 2; i++)
            {
                var lamp = new GameObject("MaintenanceLight" + i).AddComponent<Light>();
                lamp.transform.SetParent(station, false); lamp.transform.localPosition = new Vector3(i == 0 ? -1.2f : 1.2f, 2.85f, -1.45f);
                lamp.transform.rotation = Quaternion.LookRotation(station.TransformPoint(new Vector3(-0.45f, 1.9f, 0)) - lamp.transform.position);
                lamp.type = LightType.Spot; lamp.range = 6; lamp.spotAngle = 100; lamp.innerSpotAngle = 35;
                lamp.intensity = MaintenanceLevel.WorkLightIdleIntensity; lamp.color = new Color(0.95f, 0.97f, 1f); lamp.shadows = LightShadows.Soft;
                level.workLights[i] = lamp;
            }
            var sparks = new GameObject("ContactSparks").AddComponent<ParticleSystem>();
            sparks.transform.SetParent(station, false);
            var main = sparks.main; main.playOnAwake = false; main.duration = 0.6f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.3f); main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.035f);
            main.startColor = new Color(1f, 0.66f, 0.25f); main.gravityModifier = 0.4f; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = sparks.emission; emission.enabled = false;
            sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial = SharedFromShaft("Sparks");
            level.sparks = sparks;

            var network = new GameObject("SignalLostSession", typeof(Terminal), typeof(TerminalOverlay), typeof(HandTransport));
            SetSerialized(network.GetComponent<Terminal>(), "enableHandEndpoint", true);
            SetSerialized(network.GetComponent<TerminalOverlay>(), "visible", false);
            SetSerialized(network.GetComponent<TerminalOverlay>(), "textColor", new Color(0.75f, 0.9f, 0.95f));
            PlayerSettings.runInBackground = true;
            MaintenanceArtBuilder.Apply(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("[L1] 检修舱已生成；保留走廊材质、灯光与原始场景，第一关已设为构建入口。");
        }
        private static MaintenancePart Module(Transform parent, MaintenanceLevel level, int index, string name, Vector3 position, float roll, bool replacement)
        {
            var root = new GameObject(replacement ? "ReplacementB" : "Module" + (char)('A' + index)).transform;
            root.SetParent(parent, false); root.localPosition = position; root.localRotation = Quaternion.Euler(0, 0, roll);
            var bodyRenderers = new List<Renderer>
            {
                Box("Case", root, Vector3.zero, new Vector3(0.60f, 0.86f, 0.26f), white, 0.035f).GetComponent<Renderer>(),
                Box("Front", root, new Vector3(0, 0, -0.145f), new Vector3(0.49f, 0.73f, 0.04f), gray, 0.025f).GetComponent<Renderer>(),
                Box("Key", root, new Vector3(-0.25f, 0.35f, 0.06f), new Vector3(0.12f, 0.20f, 0.30f), orange, 0.014f).GetComponent<Renderer>(),
            };
            var grip = Box("Grip", root, new Vector3(0, -0.09f, -0.205f), new Vector3(0.32f, 0.08f, 0.09f), steel, 0.02f);
            for (var i = 0; i < 4; i++) bodyRenderers.Add(Box("Vent", root, new Vector3(-0.13f + i * 0.085f, -0.28f, -0.172f), new Vector3(0.036f, 0.095f, 0.01f), dark, 0.005f).GetComponent<Renderer>());
            var lamp = Box("Status", root, new Vector3(0.17f, 0.25f, -0.175f), new Vector3(0.034f, 0.13f, 0.018f), good, 0.005f);
            Label(replacement ? "SPARE" : ((char)('A' + index)).ToString(), root, new Vector3(-0.05f, 0.18f, -0.173f), replacement ? 0.039f : 0.085f, new Color(0.13f, 0.23f, 0.27f));
            Label("24V DC", root, new Vector3(0, 0.035f, -0.173f), 0.025f, new Color(0.18f, 0.28f, 0.30f));
            Body(root.gameObject, new Vector3(0.63f, 0.87f, 0.32f));
            var part = root.gameObject.AddComponent<MaintenancePart>();
            part.kind = replacement ? MaintenancePart.PartKind.Replacement : MaintenancePart.PartKind.Module;
            part.level = level; part.index = index; part.displayName = name; part.homePosition = position; part.initialRoll = roll;
            part.pickHalfSize = replacement ? new Vector2(0.5f,0.5f) : new Vector2(0.31f, 0.43f); part.lamps = new[] { lamp.GetComponent<Renderer>() };
            part.gripRenderers = new[] { grip.GetComponent<Renderer>() };
            part.highlightRenderers = bodyRenderers.ToArray();
            return part;
        }
        private static Transform Finger(Transform parent, int side)
        {
            var finger = new GameObject(side < 0 ? "LeftJaw" : "RightJaw").transform;
            finger.SetParent(parent, false); finger.localPosition = new Vector3(side * 0.14f, 0, 0.1f);
            Box("Jaw", finger, new Vector3(0, 0, -0.025f), new Vector3(0.055f, 0.13f, 0.21f), steel, 0.018f);
            Box("Pad", finger, new Vector3(-side * 0.025f, 0, 0.07f), new Vector3(0.05f, 0.12f, 0.06f), orange, 0.013f);
            return finger;
        }
        private static void Body(GameObject go, Vector3 size)
        {
            go.AddComponent<BoxCollider>().size = size;
            var body = go.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false; body.mass = 0.45f;
            body.interpolation = RigidbodyInterpolation.Interpolate; body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
        }
        private static Material Shared(string name) => AssetDatabase.LoadAssetAtPath<Material>(Corridor + "/Materials/" + name + ".mat") ?? throw new InvalidOperationException("Missing shared material " + name);
        private static Material SharedFromShaft(string name) => AssetDatabase.LoadAssetAtPath<Material>("Assets/_Prototypes/Level2Shaft/Materials/" + name + ".mat") ?? cyan;
        private static Material NewMaterial(string name, Color color, bool emissive)
        {
            var path = Root + "/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(Shared(emissive ? "M_Emissive_Cyan" : "M_LightGray_Matte")) { name = name }; AssetDatabase.CreateAsset(material, path); }
            material.SetColor("_BaseColor", color);
            if (emissive) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", color * 1.1f); material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
            return material;
        }
        private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Material material, float bevel, bool collider = false)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false); go.transform.localPosition = position;
            go.GetComponent<MeshFilter>().sharedMesh = BevelMesh(size, bevel); go.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (collider) go.AddComponent<BoxCollider>().size = size;
            return go;
        }
        private static GameObject Cylinder(string name, Transform parent, Vector3 position, float radius, float height, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder); go.name = name;
            go.transform.SetParent(parent, false); go.transform.localPosition = position; go.transform.localScale = new Vector3(radius * 2, height / 2, radius * 2);
            go.GetComponent<Renderer>().sharedMaterial = material; UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>()); return go;
        }
        private static GameObject HexHead(Transform parent)
        {
            const string path = Root + "/Meshes/HexHead.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                var vertices = new List<Vector3>(); var triangles = new List<int>();
                void T(Vector3 a, Vector3 b, Vector3 c)
                {
                    if (Vector3.Dot(Vector3.Cross(b-a,c-a),(a+b+c)/3) < 0) (b,c)=(c,b);
                    var n=vertices.Count; vertices.Add(a);vertices.Add(b);vertices.Add(c);triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);
                }
                for(var i=0;i<6;i++)
                {
                    var a=i*Mathf.PI/3; var b=(i+1)*Mathf.PI/3;
                    var f0=new Vector3(Mathf.Cos(a),Mathf.Sin(a),-0.5f); var f1=new Vector3(Mathf.Cos(b),Mathf.Sin(b),-0.5f);
                    var r0=new Vector3(f0.x,f0.y,0.5f); var r1=new Vector3(f1.x,f1.y,0.5f);
                    T(f0,r0,r1);T(f0,r1,f1);T(new Vector3(0,0,-0.5f),f0,f1);T(new Vector3(0,0,0.5f),r0,r1);
                }
                mesh=new Mesh{name="HexHead"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);
            }
            var go=new GameObject("HexHead",typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(parent,false);go.transform.localScale=new Vector3(0.09f,0.09f,0.06f);
            go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<MeshRenderer>().sharedMaterial=steel;
            return go;
        }
        private static void Label(string text, Transform parent, Vector3 at, float size, Color color)
        {
            var go = new GameObject("Label_" + text, typeof(TextMesh)); go.transform.SetParent(parent, false); go.transform.localPosition = at;
            var mesh = go.GetComponent<TextMesh>(); mesh.text = text; mesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); mesh.fontSize = 70;
            mesh.characterSize = size * 0.2f; mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center; mesh.color = color;
            go.AddComponent<WorldLabelDepth>().Configure(labelMaterial);
        }
        private static Mesh BevelMesh(Vector3 size, float bevel)
        {
            var key = $"B_{size.x:F3}_{size.y:F3}_{size.z:F3}_{bevel:F3}";
            if (meshCache.TryGetValue(key, out var cached)) return cached;
            var path = Root + "/Meshes/" + key + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return meshCache[key] = existing;
            var h = size * 0.5f; var b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.8f);
            Vector3[] Ring(float x, float y, float z, float c) => new[] { new Vector3(-x+c,-y,z), new Vector3(x-c,-y,z), new Vector3(x,-y+c,z), new Vector3(x,y-c,z), new Vector3(x-c,y,z), new Vector3(-x+c,y,z), new Vector3(-x,y-c,z), new Vector3(-x,-y+c,z) };
            var rings = new[] { Ring(h.x-b,h.y-b,-h.z,b*0.5f), Ring(h.x,h.y,-h.z+b,b), Ring(h.x,h.y,h.z-b,b), Ring(h.x-b,h.y-b,h.z,b*0.5f) };
            var vertices = new List<Vector3>(); var triangles = new List<int>(); var uv = new List<Vector2>();
            void Tri(Vector3 a, Vector3 c, Vector3 d)
            {
                if (Vector3.Dot(Vector3.Cross(c-a,d-a),(a+c+d)/3) < 0) (c,d)=(d,c);
                var n=vertices.Count; vertices.Add(a); vertices.Add(c); vertices.Add(d); triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);
                uv.Add(new Vector2(a.x / size.x + 0.5f,a.y / size.y + 0.5f)); uv.Add(new Vector2(c.x / size.x + 0.5f,c.y / size.y + 0.5f)); uv.Add(new Vector2(d.x / size.x + 0.5f,d.y / size.y + 0.5f));
            }
            for(var r=0;r<3;r++) for(var i=0;i<8;i++) { var j=(i+1)%8; Tri(rings[r][i],rings[r+1][i],rings[r+1][j]); Tri(rings[r][i],rings[r+1][j],rings[r][j]); }
            for(var i=0;i<8;i++) { var j=(i+1)%8; Tri(new Vector3(0,0,-h.z),rings[0][i],rings[0][j]); Tri(new Vector3(0,0,h.z),rings[3][i],rings[3][j]); }
            var mesh = new Mesh { name = key }; mesh.SetVertices(vertices); mesh.SetTriangles(triangles,0); mesh.SetUVs(0,uv); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh,path); meshCache[key]=mesh; return mesh;
        }
        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = path.Substring(0,path.LastIndexOf('/')); Folder(parent); AssetDatabase.CreateFolder(parent,path.Substring(path.LastIndexOf('/')+1));
        }
        private static void SetSerialized(UnityEngine.Object target, string key, object value)
        {
            var so = new SerializedObject(target); var property = so.FindProperty(key);
            if (property == null) throw new InvalidOperationException("Missing serialized property " + key);
            if (value is bool b) property.boolValue = b; else if (value is float f) property.floatValue = f; else if (value is Color c) property.colorValue = c;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
