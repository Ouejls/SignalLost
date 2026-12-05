// 终局关「方舟转向与点火（SLEW & BURN）」重型物理升级版白模场景生成器：
// 菜单：SignalLost/终局关（方舟转向与点火）/生成白模场景
// 相比初版新增：
//   - 窗外 3 倍放大的巨型受损外挂桁架 + 3 组可逐个崩断发光的承力卡扣
//   - 窗外固定站体前部巨型壳体与散热翼边缘（转向时形成强烈的巨物近景视差！）
//   - 飞轮机械爪张力连线（肉眼看到机械臂绷紧拽动咬死飞轮）
//   - 推杆青色“手机指令游标” + 沉重红色液压推杆 + 60% 机械限位锁红色拔销

using System;
using System.Collections.Generic;
using System.Linq;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Departure;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SignalLost.Prototypes.Level6ArkBurn.Editor
{
    public static class Level6ArkBurnBuilder
    {
        public const string Root = "Assets/_Prototypes/Level6ArkBurn";
        public const string ScenePath = Root + "/Level6ArkBurn.unity";
        private const string Corridor = "Assets/_Prototypes/Corridor";
        private const string MatDir = Root + "/Materials";

        private static Material white, gray, steel, orange, cyan, dark, emissiveRed, translucentGhost, glassMat, earthBlue, earthScar, starMat, plumeMat;

        [MenuItem("SignalLost/终局关（方舟转向与点火）/打开场景")]
        public static void OpenForReview()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("SignalLost/终局关（方舟转向与点火）/立即试玩")]
        public static void PlayNow()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!System.IO.File.Exists(ScenePath)) Build();
            else if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("SignalLost/终局关（方舟转向与点火）/生成白模场景")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("请先停止 Play 再生成终局关白模。");
            if (!Application.isBatchMode && UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            EnsureFolder(Root);
            EnsureFolder(MatDir);
            LoadOrCreateMaterials();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.16f, 0.19f, 0.22f);
            RenderSettings.skybox = null;
            var volProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Corridor + "/CorridorVolume.asset");
            if (volProfile != null)
            {
                var volGo = new GameObject("PostProcessVolume", typeof(Volume));
                var vol = volGo.GetComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = volProfile;
            }

            var net = new GameObject("SignalLostSession", typeof(DepartureSession), typeof(Terminal), typeof(TerminalOverlay), typeof(HandTransport));
            SetBool(net.GetComponent<Terminal>(), "enableHandEndpoint", true);
            SetBool(net.GetComponent<TerminalOverlay>(), "visible", false);
            SetBool(net.GetComponent<HandTransport>(), "debugOverlay", false);

            var rootGo = new GameObject("Level6_ArkBurn",
                typeof(ShaftTilt),
                typeof(ArkBurnPhoneInput),
                typeof(ArmInputRouter),
                typeof(ArkBurnSounds),
                typeof(ArkBurnVisuals),
                typeof(ArkBurnHud),
                typeof(ArkBurnLevel));
            var visuals = rootGo.GetComponent<ArkBurnVisuals>();
            var level = rootGo.GetComponent<ArkBurnLevel>();

            var camRig = new GameObject("RobotCameraRig").transform;
            camRig.position = new Vector3(0f, 1.48f, -2.15f);
            camRig.rotation = Quaternion.Euler(5f, 0f, 0f);
            var camGo = new GameObject("MainCamera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            camGo.transform.SetParent(camRig, false);
            var mainCam = camGo.GetComponent<Camera>();
            mainCam.fieldOfView = 56f;
            mainCam.nearClipPlane = 0.05f;
            mainCam.farClipPlane = 1200f;
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.008f, 0.012f, 0.02f);
            mainCam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            visuals.mainCamera = mainCam;
            visuals.cameraRig = camRig;
            visuals.consoleCameraPose = Node("ConsoleCameraPose", null, camRig.position);
            visuals.consoleCameraPose.rotation = camRig.rotation;
            visuals.jettisonCameraPose = Node("JettisonCameraPose", null, new Vector3(12f, 1.48f, -2.15f));
            visuals.shoulder = Node("Shoulder", camRig, new Vector3(0.45f, -0.82f, 0.72f));

            var keyGo = new GameObject("CabinKeyLight", typeof(Light));
            keyGo.transform.SetPositionAndRotation(new Vector3(0f, 2.7f, -1.2f), Quaternion.Euler(65f, 0f, 0f));
            var keyLight = keyGo.GetComponent<Light>();
            keyLight.type = LightType.Spot;
            keyLight.range = 9f;
            keyLight.spotAngle = 110f;
            keyLight.innerSpotAngle = 35f;
            keyLight.intensity = 1.7f;
            keyLight.color = new Color(0.92f, 0.96f, 1f);
            keyLight.shadows = LightShadows.Soft;
            visuals.cabinKeyLight = keyLight;

            var alertGo = new GameObject("AlertBeaconLight", typeof(Light));
            alertGo.transform.position = new Vector3(0f, 2.35f, -0.35f);
            var alertLight = alertGo.GetComponent<Light>();
            alertLight.type = LightType.Point;
            alertLight.range = 8f;
            alertLight.intensity = 0f;
            alertLight.color = new Color(1f, 0.45f, 0.18f);
            visuals.alertLight = alertLight;

            var sunGo = new GameObject("SpaceSun", typeof(Light));
            sunGo.transform.rotation = Quaternion.Euler(22f, -38f, 0f);
            var sun = sunGo.GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.color = new Color(1f, 0.96f, 0.92f);
            sun.shadows = LightShadows.None;

            BuildBridgeCabin();
            BuildExteriorStationProw();
            BuildSpaceWorld(visuals, camRig.position, level.escapeTargetAngles);
            BuildConsole(visuals);
            BuildGripperAndSparks(visuals);
            BuildEndingDiorama(visuals);

            if (System.IO.File.Exists(Root + "/Meshes/ark_layout.json")) ArkBurnArtBuilder.Apply(scene);

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("保存场景失败：" + ScenePath);

            if (!EditorBuildSettings.scenes.Any(s => s.path == ScenePath))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(ScenePath, true)).ToArray();

            AssetDatabase.SaveAssets();
            Debug.Log("[Level6ArkBurn] 终局关重型物理版白模场景已生成：" + ScenePath);
        }

        private static void BuildBridgeCabin()
        {
            var cabin = new GameObject("BridgeCabin").transform;
            Box("Floor", cabin, new Vector3(0f, 0f, -1.2f), new Vector3(5.6f, 0.16f, 4.4f), gray);
            Box("Ceiling", cabin, new Vector3(0f, 2.95f, -1.2f), new Vector3(5.6f, 0.18f, 4.4f), white);
            Box("LeftWall", cabin, new Vector3(-2.75f, 1.48f, -1.2f), new Vector3(0.24f, 3.0f, 4.4f), white);
            Box("RightWall", cabin, new Vector3(2.75f, 1.48f, -1.2f), new Vector3(0.24f, 3.0f, 4.4f), white);

            Box("WindowTopFrame", cabin, new Vector3(0f, 2.68f, 0.55f), new Vector3(5.6f, 0.56f, 0.34f), white);
            Box("WindowBottomFrame", cabin, new Vector3(0f, 0.50f, 0.55f), new Vector3(5.6f, 1.0f, 0.34f), gray);
            Box("WindowLeftPillar", cabin, new Vector3(-2.38f, 1.6f, 0.55f), new Vector3(0.76f, 2.2f, 0.34f), steel);
            Box("WindowRightPillar", cabin, new Vector3(2.38f, 1.6f, 0.55f), new Vector3(0.76f, 2.2f, 0.34f), steel);
            Box("MullionL", cabin, new Vector3(-1.35f, 1.68f, 0.54f), new Vector3(0.07f, 1.62f, 0.16f), steel);
            Box("MullionR", cabin, new Vector3(1.35f, 1.68f, 0.54f), new Vector3(0.07f, 1.62f, 0.16f), steel);
            Box("SafetyAccentStripe", cabin, new Vector3(0f, 0.98f, 0.37f), new Vector3(4.0f, 0.045f, 0.03f), orange);
        }

        /// <summary>窗外固定不动的空间站自身巨大舰首与散热翼：整站转向时作为近景参照，大幅增强巨轮转向视差！</summary>
        private static void BuildExteriorStationProw()
        {
            var prow = new GameObject("ExteriorStationProw").transform;
            // 右下方延伸出去的巨型前部主脊梁与散热板
            Box("ProwSpineR", prow, new Vector3(4.8f, -1.8f, 11.5f), new Vector3(1.6f, 1.3f, 16.0f), white);
            Box("ProwRib1", prow, new Vector3(4.8f, -1.3f, 7.5f), new Vector3(2.2f, 1.8f, 0.55f), steel);
            Box("ProwRib2", prow, new Vector3(4.8f, -1.3f, 12.5f), new Vector3(2.2f, 1.8f, 0.55f), steel);
            Box("ProwWingR", prow, new Vector3(9.5f, -1.5f, 13.5f), new Vector3(8.5f, 0.22f, 4.2f), steel);
            // 顶部边缘的厚重外部雷达桁架投影
            Box("UpperExternalBoom", prow, new Vector3(0f, 4.8f, 9.0f), new Vector3(12.0f, 0.45f, 0.7f), steel);
        }

        private static void BuildSpaceWorld(ArkBurnVisuals visuals, Vector3 centerPos, Vector2 escapeAngles)
        {
            var space = new GameObject("SpaceWorld").transform;
            space.position = centerPos;
            visuals.spaceWorld = space;

            var stars = new GameObject("Starfield").transform;
            stars.SetParent(space, false);
            var rng = new System.Random(1984);
            for (var i = 0; i < 200; i++)
            {
                var dir = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f).normalized;
                var s = GameObject.CreatePrimitive(PrimitiveType.Cube);
                s.name = "Star_" + i;
                UnityEngine.Object.DestroyImmediate(s.GetComponent<Collider>());
                s.transform.SetParent(stars, false);
                s.transform.localPosition = dir * Mathf.Lerp(115f, 175f, (float)rng.NextDouble());
                s.transform.localScale = Vector3.one * Mathf.Lerp(0.18f, 0.54f, (float)rng.NextDouble());
                s.GetComponent<Renderer>().sharedMaterial = starMat;
            }

            var earth = new GameObject("Earth").transform;
            earth.SetParent(space, false);
            earth.localPosition = new Vector3(-6f, -4f, 82f);
            Sphere("EarthGlobe", earth, Vector3.zero, Vector3.one * 38f, earthBlue);
            var scar = Sphere("EarthCrimsonScar", earth, new Vector3(7.5f, 5.2f, -15.2f), new Vector3(11.5f, 2.8f, 3.2f), earthScar);
            scar.transform.localRotation = Quaternion.Euler(0f, -22f, 24f);
            visuals.earthTransform = earth;
            visuals.earthScarRenderer = scar.GetComponent<Renderer>();

            var escapeDir = Quaternion.Euler(-escapeAngles.y, escapeAngles.x, 0f) * Vector3.forward;
            var beacon = new GameObject("EscapeVectorBeacon").transform;
            beacon.SetParent(space, false);
            beacon.localPosition = escapeDir * 95f;
            beacon.LookAt(space.position);
            Box("BeaconH", beacon, Vector3.zero, new Vector3(7.5f, 0.38f, 0.38f), cyan);
            Box("BeaconV", beacon, Vector3.zero, new Vector3(0.38f, 7.5f, 0.38f), cyan);
            visuals.escapeBeacon = beacon;

            // 窗外 3 倍放大的巨型受损外挂对接桁架（横跨左半扇全景窗）
            var truss = new GameObject("JettisonExteriorTruss").transform;
            truss.SetParent(space, false);
            truss.localPosition = new Vector3(12f, 0.35f, 6.5f);
            truss.localRotation = Quaternion.Euler(3f, 16f, -8f);
            Box("TrussMainGirderTop", truss, new Vector3(0f, 1.35f, 0f), new Vector3(8.4f, 0.65f, 0.85f), steel);
            Box("TrussMainGirderBot", truss, new Vector3(0f, -1.35f, 0f), new Vector3(8.4f, 0.65f, 0.85f), steel);
            Box("TrussBulkhead", truss, new Vector3(-1.8f, 0f, 0.2f), new Vector3(2.6f, 3.2f, 1.5f), white);
            Box("TrussRib1", truss, new Vector3(0.4f, 0f, 0f), new Vector3(0.42f, 3.1f, 0.65f), white);
            Box("TrussRib2", truss, new Vector3(2.2f, 0f, 0f), new Vector3(0.42f, 3.1f, 0.65f), white);
            Box("TrussDockingRing", truss, new Vector3(3.4f, 0f, 0f), new Vector3(1.15f, 2.7f, 1.3f), gray);
            visuals.jettisonTruss = truss;
        }

        [MenuItem("SignalLost/终局关（方舟转向与点火）/更新双分镜布局")]
        public static void UpdateShotLayout()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("请先停止 Play 再更新分镜。");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath);
            white = Shared("M_WarmWhite_Matte", new Color(.94f, .94f, .91f));
            gray = Shared("M_LightGray_Matte", new Color(.83f, .84f, .85f));
            steel = Shared("M_Silver_Brushed", new Color(.57f, .60f, .62f));
            orange = Shared("M_SafetyOrange", new Color(.91f, .49f, .21f));
            var visuals = UnityEngine.Object.FindFirstObjectByType<ArkBurnVisuals>();
            if (visuals == null || visuals.smallWheelPivot == null) throw new InvalidOperationException("终局场景缺少飞轮。");
            var bay = GameObject.Find("JettisonJunctionBay")?.transform ?? BuildJettisonBay();
            var mount = visuals.smallWheelPivot.parent;
            mount.SetParent(bay, false);
            mount.localPosition = new Vector3(0f, 1.48f, -.74f);
            visuals.consoleCameraPose = visuals.consoleCameraPose != null ? visuals.consoleCameraPose : Node("ConsoleCameraPose", null, new Vector3(0f, 1.48f, -2.15f));
            visuals.consoleCameraPose.rotation = Quaternion.Euler(5f, 0f, 0f);
            visuals.jettisonCameraPose = visuals.jettisonCameraPose != null ? visuals.jettisonCameraPose : Node("JettisonCameraPose", null, new Vector3(12f, 1.48f, -2.15f));
            visuals.jettisonTruss.localPosition = new Vector3(12f, .35f, 6.5f);
            EditorUtility.SetDirty(visuals);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        private static Transform BuildJettisonBay()
        {
            var bay = Node("JettisonJunctionBay", null, new Vector3(12f, 0f, 0f));
            Box("JunctionFloor", bay, new Vector3(0f, 0f, -1f), new Vector3(5.6f, .16f, 4.4f), gray);
            Box("JunctionHeader", bay, new Vector3(0f, 2.8f, .55f), new Vector3(5.6f, .3f, .45f), steel);
            for (var side = -1; side <= 1; side += 2)
            {
                Box("CouplingPillar", bay, new Vector3(side * 2.4f, 1.4f, .55f), new Vector3(.35f, 2.8f, .65f), steel);
                Box("CouplingWarning", bay, new Vector3(side * 2.4f, 1.5f, .20f), new Vector3(.37f, .22f, .06f), orange);
                Box("WalkwayRail", bay, new Vector3(side * 1.5f, .8f, -.8f), new Vector3(.08f, .08f, 2.6f), white);
            }
            Box("WheelPedestal", bay, new Vector3(0f, .55f, -.5f), new Vector3(.48f, 1.1f, .45f), gray);
            var bayLight = Node("JunctionLight", bay, new Vector3(0f, 2.65f, -1.6f)).gameObject.AddComponent<Light>();
            bayLight.type = LightType.Point;
            bayLight.range = 8f;
            bayLight.intensity = 2.2f;
            bayLight.color = new Color(.65f, .86f, 1f);
            return bay;
        }

        private static void BuildConsole(ArkBurnVisuals visuals)
        {
            var console = new GameObject("MainIgnitionConsole").transform;
            console.position = new Vector3(0f, 0f, -0.72f);

            Box("ConsoleBody", console, new Vector3(0f, 0.48f, 0.08f), new Vector3(2.45f, 0.96f, 0.86f), gray);
            Box("ConsoleTopDeck", console, new Vector3(0f, 0.98f, 0.04f), new Vector3(2.54f, 0.09f, 0.96f), white);
            Box("ConsoleRim", console, new Vector3(0f, 0.94f, -0.45f), new Vector3(2.54f, 0.07f, 0.05f), steel);

            // 分镜一：舱段衔接检修位，飞轮在光轴中央，近距离直视脱离结构。
            var bay = BuildJettisonBay();
            var flywheelBase = Node("FlywheelMount", bay, new Vector3(0f, 1.48f, -0.74f));
            Box("MountHousing", flywheelBase, new Vector3(-0.10f, -0.08f, 0.22f), new Vector3(0.72f, 0.52f, 0.28f), steel);

            // 1) 后方巨型重型飞轮（大尺寸厚重钢环 + 4 块配重块，缓慢加速至临界转速）
            var heavyPivot = Node("HeavyFlywheelPivot", flywheelBase, new Vector3(-0.22f, 0.14f, 0.16f));
            var heavyRends = new List<Renderer>();
            for (var i = 0; i < 12; i++)
            {
                var a = i * 30f;
                var seg = Box("HeavyRim_" + i, heavyPivot, Quaternion.Euler(0f, 0f, a) * new Vector3(0f, 0.36f, 0f), new Vector3(0.20f, 0.085f, 0.11f), steel);
                seg.transform.localRotation = Quaternion.Euler(0f, 0f, a);
                heavyRends.Add(seg.GetComponent<Renderer>());
            }
            for (var i = 0; i < 4; i++)
            {
                var a = i * 90f;
                var spoke = Box("HeavySpoke_" + i, heavyPivot, Vector3.zero, new Vector3(0.065f, 0.70f, 0.07f), gray);
                spoke.transform.localRotation = Quaternion.Euler(0f, 0f, a);
                var weight = Box("HeavyWeight_" + i, heavyPivot, Quaternion.Euler(0f, 0f, a) * new Vector3(0f, 0.29f, -0.03f), new Vector3(0.14f, 0.11f, 0.08f), orange);
                weight.transform.localRotation = Quaternion.Euler(0f, 0f, a);
                heavyRends.Add(weight.GetComponent<Renderer>());
            }
            var heavyHub = Cylinder("HeavyHub", heavyPivot, Vector3.zero, 0.11f, 0.14f, steel);
            heavyHub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            visuals.heavyFlywheelPivot = heavyPivot;
            visuals.heavyFlywheelRenderers = heavyRends.ToArray();

            // 传动连杆视觉（连接小手轮轴与后方重型飞轮）
            var belt = Box("TransmissionCoupler", flywheelBase, new Vector3(-0.11f, 0.07f, 0.08f), new Vector3(0.32f, 0.09f, 0.05f), dark);
            belt.transform.localRotation = Quaternion.Euler(0f, 0f, -32f);

            // 2) 前景小手轮（紧跟玩家机械臂画圈旋转）
            var smallPivot = Node("SmallWheelPivot", flywheelBase, Vector3.zero);
            smallPivot.localScale = Vector3.one * ArkBurnVisuals.HandWheelScale;
            var smallRends = new List<Renderer>();
            for (var i = 0; i < 8; i++)
            {
                var a = i * 45f;
                var seg = Box("SmallRim_" + i, smallPivot, Quaternion.Euler(0f, 0f, a) * new Vector3(0f, 0.16f, 0f), new Vector3(0.14f, 0.036f, 0.044f), white);
                seg.transform.localRotation = Quaternion.Euler(0f, 0f, a);
                smallRends.Add(seg.GetComponent<Renderer>());
            }
            for (var i = 0; i < 2; i++)
            {
                var sp = Box("SmallSpoke_" + i, smallPivot, Vector3.zero, new Vector3(0.032f, 0.30f, 0.03f), gray);
                sp.transform.localRotation = Quaternion.Euler(0f, 0f, i * 90f);
            }
            var smallHub = Cylinder("SmallHub", smallPivot, Vector3.zero, 0.06f, 0.08f, steel);
            smallHub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var handle = Cylinder("CrankHandle", smallPivot, new Vector3(0.16f, 0f, -0.07f), 0.032f, 0.13f, orange);
            handle.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            smallRends.Add(handle.GetComponent<Renderer>());
            visuals.smallWheelPivot = smallPivot;
            visuals.crankHandle = handle.transform;
            visuals.smallWheelHighlightRenderers = smallRends.ToArray();

            var ghostRoot = Node("CrankGhostRoot", flywheelBase, new Vector3(0f, 0f, -0.09f));
            ghostRoot.localScale = Vector3.one * ArkBurnVisuals.HandWheelScale;
            var ghostRends = new List<Renderer>();
            for (var i = 0; i < 12; i++)
            {
                var a = i * 30f;
                var dash = Box("GhostArc_" + i, ghostRoot, Quaternion.Euler(0f, 0f, a) * new Vector3(0f, 0.24f, 0f), new Vector3(0.08f, 0.018f, 0.014f), translucentGhost);
                dash.transform.localRotation = Quaternion.Euler(0f, 0f, a);
                ghostRends.Add(dash.GetComponent<Renderer>());
            }
            var ghostArrow = Node("CrankGhostArrow", ghostRoot, Vector3.zero);
            var arrowHead = Box("ArrowHead", ghostArrow, new Vector3(0f, 0.24f, -0.01f), new Vector3(0.10f, 0.045f, 0.018f), translucentGhost);
            ghostRends.Add(arrowHead.GetComponent<Renderer>());
            visuals.crankGhostRoot = ghostRoot;
            visuals.crankGhostArrow = ghostArrow;
            visuals.crankGhostRenderers = ghostRends.ToArray();

            // --- 中右侧：阶段 3a 主点火安全总闸 ---
            var latchMount = Node("SafetyLatchMount", console, new Vector3(0.62f, 1.18f, -0.02f));
            Box("LatchTrack", latchMount, new Vector3(0f, 0f, 0.08f), new Vector3(0.18f, 0.56f, 0.10f), dark);
            Box("LatchFrame", latchMount, new Vector3(0f, 0f, 0.12f), new Vector3(0.26f, 0.62f, 0.08f), steel);
            var latchHandle = Box("SafetyLatchHandle", latchMount, new Vector3(0f, 0.17f, -0.04f), new Vector3(0.24f, 0.085f, 0.12f), orange);
            visuals.safetyLatchHandle = latchHandle.transform;
            visuals.safetyLatchRenderers = new[] { latchHandle.GetComponent<Renderer>() };

            // --- 正中央：液压重型主推杆 + 青色指令游标 + 60% 红色物理限位销 + 护罩 + 3D 弧形刻度轨 ---
            var throttleBase = Node("ThrottleAssembly", console, new Vector3(0f, 1.01f, -0.02f));
            Box("ThrottleSlot", throttleBase, new Vector3(0f, 0.02f, 0f), new Vector3(0.46f, 0.08f, 0.58f), dark);

            var hoodPivot = Node("SafetyHoodPivot", throttleBase, new Vector3(0f, 0.06f, 0.28f));
            Box("HoodGlass", hoodPivot, new Vector3(0f, 0.24f, -0.28f), new Vector3(0.50f, 0.42f, 0.56f), glassMat);
            visuals.safetyHoodPivot = hoodPivot;

            // 实体厚重红色液压推杆
            var thPivot = Node("ThrottlePivot", throttleBase, Vector3.zero);
            Box("LeverArmL", thPivot, new Vector3(-0.14f, 0.20f, 0f), new Vector3(0.044f, 0.40f, 0.056f), steel);
            Box("LeverArmR", thPivot, new Vector3(0.14f, 0.20f, 0f), new Vector3(0.044f, 0.40f, 0.056f), steel);
            var gripBar = Box("ThrottleRedGrip", thPivot, new Vector3(0f, 0.40f, 0f), new Vector3(0.44f, 0.092f, 0.105f), emissiveRed);
            visuals.throttlePivot = thPivot;
            visuals.throttleHandleRenderers = new[] { gripBar.GetComponent<Renderer>() };

            // 青色秒跟手机指令游标（让玩家一眼看出手机命令与沉重铁杆之间的液压滞后！）
            var cmdPivot = Node("ThrottleCommandPivot", throttleBase, Vector3.zero);
            var cmdBar = Box("CommandIndicator", cmdPivot, new Vector3(0f, 0.47f, 0f), new Vector3(0.54f, 0.026f, 0.026f), translucentGhost);
            visuals.throttleCommandPivot = cmdPivot;
            visuals.throttleCommandRenderers = new[] { cmdBar.GetComponent<Renderer>() };

            // 60% 物理安全限位销（卡在 60% 弧位右侧，需要右手向右拔出！）
            var stopAngle = Mathf.Lerp(-32f, 44f, 0.60f);
            var stopPos = Quaternion.Euler(stopAngle, 0f, 0f) * new Vector3(0f, 0.36f, 0f);
            var pinHandle = Box("RedlineOverridePin", throttleBase, stopPos + new Vector3(0.30f, 0f, -0.02f), new Vector3(0.24f, 0.085f, 0.09f), emissiveRed);
            visuals.redlinePinHandle = pinHandle.transform;
            visuals.redlinePinRenderers = new[] { pinHandle.GetComponent<Renderer>() };

            // 竖起啮合虚影卡位框
            var detentRoot = Node("DetentSlotRoot", throttleBase, Vector3.zero);
            detentRoot.localRotation = Quaternion.Euler(-32f, 0f, 0f);
            var detentBox = Box("DetentBracket", detentRoot, new Vector3(0f, 0.40f, 0f), new Vector3(0.48f, 0.12f, 0.14f), translucentGhost);
            visuals.detentSlotRoot = detentRoot;
            visuals.detentSlotRenderers = new[] { detentBox.GetComponent<Renderer>() };

            // 前推虚影推杆
            var thGhost = Node("ThrottleGhostPivot", throttleBase, Vector3.zero);
            var gArmL = Box("GhostArmL", thGhost, new Vector3(-0.14f, 0.20f, 0f), new Vector3(0.025f, 0.40f, 0.03f), translucentGhost);
            var gArmR = Box("GhostArmR", thGhost, new Vector3(0.14f, 0.20f, 0f), new Vector3(0.025f, 0.40f, 0.03f), translucentGhost);
            var gGrip = Box("GhostGrip", thGhost, new Vector3(0f, 0.40f, 0f), new Vector3(0.42f, 0.08f, 0.09f), translucentGhost);
            visuals.throttleGhostPivot = thGhost;
            visuals.throttleGhostRenderers = new[] { gArmL.GetComponent<Renderer>(), gArmR.GetComponent<Renderer>(), gGrip.GetComponent<Renderer>() };

            // 3D 发光弧形推力刻度轨
            var arcRends = new List<Renderer>();
            const int arcSteps = 10;
            for (var i = 0; i < arcSteps; i++)
            {
                var frac = (float)i / (arcSteps - 1);
                var ang = Mathf.Lerp(-32f, 44f, frac);
                var pos = Quaternion.Euler(ang, 0f, 0f) * new Vector3(0f, 0.43f, 0f);
                var segL = Box("ArcSegL_" + i, throttleBase, pos + new Vector3(-0.27f, 0f, 0f), new Vector3(0.034f, 0.038f, 0.046f), cyan);
                segL.transform.localRotation = Quaternion.Euler(ang, 0f, 0f);
                arcRends.Add(segL.GetComponent<Renderer>());
            }
            visuals.arcSegmentRenderers = arcRends.ToArray();
        }

        private static void BuildGripperAndSparks(ArkBurnVisuals visuals)
        {
            var gripper = new GameObject("Gripper").transform;
            gripper.position = new Vector3(0.4f, 1.0f, -0.74f);
            Box("Housing", gripper, new Vector3(0f, 0f, -0.10f), new Vector3(0.14f, 0.11f, 0.12f), white);
            Box("Motor", gripper, new Vector3(0f, 0f, -0.18f), new Vector3(0.095f, 0.08f, 0.055f), steel);
            Box("StatusLight", gripper, new Vector3(0f, 0.032f, -0.162f), new Vector3(0.045f, 0.014f, 0.012f), cyan);
            var jawL = Box("LeftJaw", gripper, new Vector3(-0.06f, 0f, 0.03f), new Vector3(0.025f, 0.055f, 0.11f), steel);
            var jawR = Box("RightJaw", gripper, new Vector3(0.06f, 0f, 0.03f), new Vector3(0.025f, 0.055f, 0.11f), steel);
            var beam = Cylinder("ArmBeam", null, Vector3.zero, 0.045f, 0.8f, white);

            visuals.gripper = gripper;
            visuals.leftJaw = jawL.transform;
            visuals.rightJaw = jawR.transform;
            visuals.armBeam = beam.transform;

            var sparks = new GameObject("ArkSparks").AddComponent<ParticleSystem>();
            var main = sparks.main;
            main.playOnAwake = false;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.048f);
            main.startColor = new Color(1f, 0.68f, 0.24f);
            main.gravityModifier = 0.2f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = sparks.emission;
            em.enabled = false;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;
            var sparkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Prototypes/Level2Shaft/Materials/Sparks.mat");
            sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial = sparkMat != null ? sparkMat : orange;
            visuals.sparks = sparks;
        }

        private static void BuildEndingDiorama(ArkBurnVisuals visuals)
        {
            var root = new GameObject("EndingDiorama");
            root.transform.position = new Vector3(0f, -220f, 0f);
            visuals.endingRoot = root;

            var camGo = new GameObject("EndingCamera", typeof(Camera));
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.localPosition = new Vector3(-5.8f, 2.4f, -7.2f);
            camGo.transform.LookAt(root.transform.position + new Vector3(0f, 0f, 4f));
            var cam = camGo.GetComponent<Camera>();
            cam.fieldOfView = 48f;
            cam.farClipPlane = 1200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.005f, 0.008f, 0.015f);
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            cam.enabled = false;
            visuals.endingCamera = cam;

            var station = Node("SL1_ExteriorSilhouette", root.transform, Vector3.zero);
            var spine = Cylinder("CentralSpine", station, Vector3.zero, 0.65f, 9.2f, white);
            spine.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Box("HabModule", station, new Vector3(0f, 0f, 1.8f), new Vector3(2.4f, 1.5f, 2.8f), gray);
            Box("SolarWingL", station, new Vector3(-3.8f, 0f, 0.6f), new Vector3(5.2f, 0.08f, 1.4f), steel);
            Box("SolarWingR", station, new Vector3(3.8f, 0f, 0.6f), new Vector3(5.2f, 0.08f, 1.4f), steel);
            var bell = Cylinder("MainEngineBell", station, new Vector3(0f, 0f, -4.9f), 1.05f, 1.4f, steel);
            bell.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var plume = Cylinder("MainEnginePlume", station, new Vector3(0f, 0f, -8.8f), 0.55f, 3.8f, plumeMat);
            plume.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            visuals.endingStation = station;
            visuals.endingPlume = plume.transform;

            var earth = Node("EndingEarth", root.transform, new Vector3(26f, -12f, -68f));
            Sphere("EarthBody", earth, Vector3.zero, Vector3.one * 44f, earthBlue);
            var crack = Sphere("EarthFracture", earth, new Vector3(-11f, 8f, 17f), new Vector3(16f, 4.5f, 4.5f), earthScar);
            crack.transform.localRotation = Quaternion.Euler(0f, 18f, -22f);
            visuals.endingEarth = earth;

            root.SetActive(false);
        }

        private static void LoadOrCreateMaterials()
        {
            white = Shared("M_WarmWhite_Matte", new Color(0.94f, 0.94f, 0.91f));
            gray = Shared("M_LightGray_Matte", new Color(0.83f, 0.84f, 0.85f));
            steel = Shared("M_Silver_Brushed", new Color(0.57f, 0.60f, 0.62f));
            orange = Shared("M_SafetyOrange", new Color(0.91f, 0.49f, 0.21f));
            cyan = Shared("M_Emissive_Cyan", new Color(0.26f, 0.75f, 0.78f));

            dark = MakeMat("M_Ark_Dark", new Color(0.08f, 0.11f, 0.13f), 0.15f, 0.45f, false, false);
            emissiveRed = MakeMat("M_Ark_ThrottleRed", new Color(0.88f, 0.20f, 0.15f), 0.1f, 0.55f, true, false);
            translucentGhost = MakeMat("M_Ark_Ghost", new Color(0.26f, 0.85f, 0.92f, 0.45f), 0f, 0.2f, true, true);
            glassMat = MakeMat("M_Ark_HoodGlass", new Color(0.70f, 0.86f, 0.92f, 0.16f), 0f, 0.88f, false, true);
            earthBlue = MakeMat("M_Ark_Earth", new Color(0.11f, 0.34f, 0.64f), 0f, 0.42f, true, false, new Color(0.05f, 0.16f, 0.30f));
            earthScar = MakeMat("M_Ark_EarthScar", new Color(0.95f, 0.28f, 0.08f), 0f, 0.2f, true, false, new Color(1.4f, 0.36f, 0.08f));
            starMat = MakeMat("M_Ark_Star", Color.white, 0f, 0f, true, false, new Color(1.6f, 1.7f, 1.9f));
            plumeMat = MakeMat("M_Ark_Plume", new Color(0.75f, 0.95f, 1.0f, 0.85f), 0f, 0f, true, true, new Color(1.4f, 2.2f, 2.8f));
        }

        private static Material Shared(string name, Color fallback)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(Corridor + "/Materials/" + name + ".mat");
            return m != null ? m : MakeMat("M_Ark_Fallback_" + name, fallback, 0f, 0.55f, false, false);
        }

        private static Material MakeMat(string name, Color color, float metallic, float smoothness, bool emissive, bool transparent, Color? emissionColor = null)
        {
            var path = MatDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetColor("_Color", color);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            if (transparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_ZWrite", 1f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Geometry;
            }
            if (emissive)
            {
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                mat.SetColor("_EmissionColor", emissionColor ?? color * 0.8f);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Transform Node(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        private static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject Cylinder(string name, Transform parent, Vector3 pos, float radius, float height, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject Sphere(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var idx = path.LastIndexOf('/');
            AssetDatabase.CreateFolder(path.Substring(0, idx), path.Substring(idx + 1));
        }

        private static void SetBool(UnityEngine.Object target, string prop, bool value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(prop);
            if (p != null) p.boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
