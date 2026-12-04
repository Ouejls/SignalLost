// 关卡 3 白模场景生成器：菜单 SignalLost/关卡 3 白模/生成场景。
//
// 依据 docs/关卡设计.md 3.10：一块面板、对位框（HUD）、两颗旋钮、一块盖板、一个卡歪的模块、一块弹性挡板、一个锁定环、
// 一个天线主轴卡口，全部用基本几何体。重新生成会覆盖 Level4Eva.unity：场景不要手改，改这里再生成。
//
// 面板在世界 z = 0（正面朝 -z），面板平面坐标就是世界 x、y（单位米），工作位置在面板中心正前方 2.4 米。
// 结构的外观按 3.3 区分：轻 = 白色 / 浅灰；重 = 钢灰 + 橙黑警示条纹；弹性 = 琥珀色弯板 + 弹簧。
// 步骤 2–7 待操作结构的本体与可抓部位（M_Eva_Grip）会周期性青色闪烁高亮，对准时转为青色常亮、抓住时把手转为橙色常亮。

using System;
using System.Collections.Generic;
using System.Linq;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Level1Maintenance;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SignalLost.Prototypes.Level4Eva.Editor
{
    public static class Level4EvaBuilder
    {
        public const string Root = "Assets/_Prototypes/Level4Eva";
        public const string ScenePath = Root + "/Level4Eva.unity";
        private const string Corridor = "Assets/_Prototypes/Corridor";
        /// <summary>天空盒（走廊的太空全景，自带地球）绕竖直轴转多少度：让地球的弧线露在面板左下方</summary>
        private const float SkyRotation = 112f;

        private static Material white, gray, steel, orange, cyan, dark, hazard, springSteel, grip, lamp, hint, labelMaterial;

        [MenuItem("SignalLost/关卡 3 白模/生成场景")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("先停止 Play 再生成关卡 3");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("先保存当前场景再生成关卡 3");
            Folder(Root + "/Materials");
            LoadMaterials();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildEnvironment();

            // 机器人：第一人称摄像机 + 头灯 + 肩部（机械臂的根）
            var robotGo = new GameObject("Robot", typeof(Camera), typeof(AudioListener), typeof(EvaRobot)) { tag = "MainCamera" };
            var camera = robotGo.GetComponent<Camera>();
            camera.fieldOfView = 55f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 800f;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            robotGo.transform.SetPositionAndRotation(new Vector3(0f, 0f, -2.8f), Quaternion.identity);
            var helmet = new GameObject("HelmetLamp", typeof(Light));
            helmet.transform.SetParent(robotGo.transform, false);
            helmet.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            var helmetLight = helmet.GetComponent<Light>();
            helmetLight.type = LightType.Spot;
            helmetLight.range = 9f;
            helmetLight.spotAngle = 75f;
            helmetLight.innerSpotAngle = 30f;
            helmetLight.intensity = 1.3f;
            helmetLight.color = new Color(0.95f, 0.97f, 1f);
            helmetLight.shadows = LightShadows.Soft;
            // 肩部在画面下沿之外：机械臂从画面底边伸进来，不横穿画面
            var shoulder = Node("Shoulder", robotGo.transform, new Vector3(0.45f, -1.15f, 1.2f));

            var sun = new GameObject("Sun", typeof(Light));
            sun.transform.rotation = Quaternion.Euler(28f, 24f, 0f);
            var sunLight = sun.GetComponent<Light>();
            sunLight.type = LightType.Directional;
            sunLight.intensity = 1.0f;
            sunLight.color = new Color(1f, 0.96f, 0.9f);
            sunLight.shadows = LightShadows.Soft;

            var panel = new GameObject("CommsArrayPanel").transform;
            BuildPanel(panel);
            BuildArrayContext();

            var knobs = new EvaStructure[2];
            var cover = BuildCover(panel, knobs);
            var module = BuildModule(panel);
            var baffle = BuildBaffle(panel, out var baffleHints);
            var ring = BuildRing(panel);
            var (shaftSlide, shaftTwist) = BuildAntenna(panel);

            // 机械爪（世界里的物体，由关卡每帧摆到瞄准点）和机械臂
            var gripper = Node("Gripper", null, new Vector3(0.5f, -0.4f, -0.4f));
            Box("Housing", gripper, new Vector3(0f, 0f, -0.1f), new Vector3(0.16f, 0.13f, 0.14f), white);
            Box("Motor", gripper, new Vector3(0f, 0f, -0.19f), new Vector3(0.11f, 0.09f, 0.06f), steel);
            Box("StatusLight", gripper, new Vector3(0f, 0.035f, -0.172f), new Vector3(0.05f, 0.015f, 0.012f), cyan);
            var leftJaw = Jaw(gripper, -1);
            var rightJaw = Jaw(gripper, 1);
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.name = "ArmBeam";
            UnityEngine.Object.DestroyImmediate(beam.GetComponent<Collider>());
            beam.GetComponent<Renderer>().sharedMaterial = white;

            var sparks = new GameObject("ContactSparks").AddComponent<ParticleSystem>();
            var main = sparks.main;
            main.playOnAwake = false;
            main.duration = 0.6f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.035f);
            main.startColor = new Color(1f, 0.66f, 0.25f);
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.03f;
            var sparkMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Prototypes/Level2Shaft/Materials/Sparks.mat");
            sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial = sparkMaterial != null ? sparkMaterial : cyan;

            // 关卡逻辑
            var gameplay = new GameObject("Level4_Eva", typeof(ArmInputRouter), typeof(EvaThrusters), typeof(EvaLevel), typeof(EvaHud), typeof(ShaftSounds), typeof(EvaSounds));
            var level = gameplay.GetComponent<EvaLevel>();
            level.robot = robotGo.GetComponent<EvaRobot>();
            level.thrusters = gameplay.GetComponent<EvaThrusters>();
            level.viewCamera = camera;
            level.knobs = knobs;
            level.cover = cover;
            level.module = module;
            level.baffle = baffle;
            level.ring = ring;
            level.shaftSlide = shaftSlide;
            level.shaftTwist = shaftTwist;
            level.gripper = gripper;
            level.leftJaw = leftJaw;
            level.rightJaw = rightJaw;
            level.armBeam = beam.transform;
            level.shoulder = shoulder;
            level.baffleHintRenderers = baffleHints;
            level.sparks = sparks;
            SetSerialized(gameplay.GetComponent<ShaftSounds>(), "volume", 0.55f);
            // 开局姿态：面板在画面右上方、横过来（3.4 步骤 1）
            level.robot.transform.SetPositionAndRotation(new Vector3(-EvaRobot.RotCW(level.startView, level.startRoll).x, -EvaRobot.RotCW(level.startView, level.startRoll).y, -2.8f), Quaternion.Euler(0f, 0f, -level.startRoll));

            var network = new GameObject("SignalLostSession", typeof(Terminal), typeof(TerminalOverlay), typeof(HandTransport));
            SetSerialized(network.GetComponent<Terminal>(), "enableHandEndpoint", true);
            SetSerialized(network.GetComponent<TerminalOverlay>(), "visible", false);
            SetSerialized(network.GetComponent<TerminalOverlay>(), "textColor", new Color(0.75f, 0.9f, 0.95f));
            PlayerSettings.runInBackground = true;

            EditorSceneManager.MarkSceneDirty(scene);
            if (System.IO.File.Exists(Root + "/Meshes/eva_layout.json")) EvaArtBuilder.Apply(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.All(s => s.path != ScenePath))
            {
                scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[L3] 关卡 3 白模场景已生成：" + ScenePath);
        }

        // ---------------------------------------------------------------------
        // 面板与周边
        // ---------------------------------------------------------------------

        private static void BuildPanel(Transform panel)
        {
            Box("Backplate", panel, new Vector3(0f, 0f, 0.07f), new Vector3(2.7f, 1.8f, 0.14f), white);
            Box("Frame", panel, new Vector3(0f, 0f, 0.13f), new Vector3(2.86f, 1.96f, 0.08f), steel);
            for (var i = -1; i <= 1; i += 2)
            {
                Box("FrameRib" + i, panel, new Vector3(i * 1.38f, 0f, 0.02f), new Vector3(0.05f, 1.86f, 0.06f), steel);
                Box("FrameBeam" + i, panel, new Vector3(0f, i * 0.9f, 0.02f), new Vector3(2.8f, 0.05f, 0.06f), steel);
            }
            Box("Header", panel, new Vector3(0f, 0.76f, -0.012f), new Vector3(2.52f, 0.17f, 0.025f), dark);
            Label("SL-1   COMMS ARRAY   BAY 3", panel, new Vector3(-0.3f, 0.76f, -0.03f), 0.075f, new Color(0.9f, 0.92f, 0.9f));
            Box("UpTag", panel, new Vector3(1.0f, 0.76f, -0.03f), new Vector3(0.38f, 0.12f, 0.012f), orange);
            Label("THIS SIDE UP", panel, new Vector3(1.0f, 0.76f, -0.04f), 0.042f, new Color(0.12f, 0.12f, 0.12f));
            Label("MAINT ACCESS  /  EVA ONLY", panel, new Vector3(-0.72f, -0.84f, -0.02f), 0.032f, new Color(0.3f, 0.36f, 0.38f));
            // 对位用的四个角标，和 HUD 的对位框呼应
            foreach (var sx in new[] { -1f, 1f })
            foreach (var sy in new[] { -1f, 1f })
            {
                Box("CornerMarkH", panel, new Vector3(sx * 1.24f, sy * 0.86f, -0.006f), new Vector3(0.14f, 0.02f, 0.008f), orange);
                Box("CornerMarkV", panel, new Vector3(sx * 1.3f, sy * 0.8f, -0.006f), new Vector3(0.02f, 0.14f, 0.008f), orange);
            }
        }

        /// <summary>面板后面的通信阵列（折叠的天线盘和桁架），步骤 1 面板偏在一边时能看到</summary>
        private static void BuildArrayContext()
        {
            var array = new GameObject("CommsArray").transform;
            Box("TrussVertical", array, new Vector3(1.75f, 1.6f, 0.9f), new Vector3(0.14f, 3.6f, 0.14f), steel);
            Box("TrussDiagonal", array, new Vector3(2.4f, 2.4f, 1.2f), new Vector3(0.12f, 2.8f, 0.12f), steel).transform.localRotation = Quaternion.Euler(0f, 0f, -38f);
            var dish = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dish.name = "FoldedDish";
            UnityEngine.Object.DestroyImmediate(dish.GetComponent<Collider>());
            dish.transform.SetParent(array, false);
            dish.transform.localPosition = new Vector3(3.1f, 3.3f, 2.2f);
            dish.transform.localRotation = Quaternion.Euler(-20f, 35f, 0f);
            dish.transform.localScale = new Vector3(3.2f, 3.2f, 0.5f);
            dish.GetComponent<Renderer>().sharedMaterial = white;
            Cylinder("DishBoom", array, new Vector3(2.6f, 2.8f, 1.7f), 0.08f, 1.6f, steel).transform.localRotation = Quaternion.Euler(60f, 35f, 0f);
            // 远处的站体：只在对位时从画面边上露一角
            Box("StationHull", array, new Vector3(-6.5f, 1.8f, 7f), new Vector3(3f, 6f, 3f), white);
            Box("HullBand", array, new Vector3(-4.98f, 1.8f, 7f), new Vector3(0.06f, 6f, 3.04f), orange);
        }

        // ---------------------------------------------------------------------
        // 结构
        // ---------------------------------------------------------------------

        /// <summary>步骤 2、3：检修盖板（轻·滑动，往下拉）和盖板上的两颗快拆旋钮（轻·旋转，逆时针 90°）</summary>
        private static EvaStructure BuildCover(Transform panel, EvaStructure[] knobs)
        {
            Box("BayRecess", panel, new Vector3(-0.72f, 0.18f, -0.004f), new Vector3(0.92f, 0.64f, 0.01f), dark);
            Box("CoverRailL", panel, new Vector3(-1.2f, -0.15f, -0.12f), new Vector3(0.04f, 1.34f, 0.05f), steel);
            Box("CoverRailR", panel, new Vector3(-0.24f, -0.15f, -0.12f), new Vector3(0.04f, 1.34f, 0.05f), steel);
            Box("CoverStopL", panel, new Vector3(-1.2f, -0.83f, -0.12f), new Vector3(0.08f, 0.03f, 0.07f), orange);
            Box("CoverStopR", panel, new Vector3(-0.24f, -0.83f, -0.12f), new Vector3(0.08f, 0.03f, 0.07f), orange);

            var root = Node("ServiceCover", panel, new Vector3(-0.72f, 0.18f, -0.17f));
            var plate = Box("Plate", root, Vector3.zero, new Vector3(0.92f, 0.64f, 0.03f), white);
            var inset = Box("Inset", root, new Vector3(0f, 0.04f, -0.018f), new Vector3(0.78f, 0.3f, 0.008f), gray);
            Label("SERVICE COVER", root, new Vector3(0f, 0.08f, -0.025f), 0.045f, new Color(0.18f, 0.25f, 0.28f));
            // 往下的箭头：滑动类结构标明往哪边滑（3.4 步骤 3）
            var arrowShaft = Box("ArrowShaft", root, new Vector3(0f, -0.08f, -0.024f), new Vector3(0.028f, 0.13f, 0.006f), orange);
            var arrowHeadL = Box("ArrowHeadL", root, new Vector3(-0.026f, -0.15f, -0.024f), new Vector3(0.026f, 0.08f, 0.006f), orange);
            arrowHeadL.transform.localRotation = Quaternion.Euler(0f, 0f, 40f);
            var arrowHeadR = Box("ArrowHeadR", root, new Vector3(0.026f, -0.15f, -0.024f), new Vector3(0.026f, 0.08f, 0.006f), orange);
            arrowHeadR.transform.localRotation = Quaternion.Euler(0f, 0f, -40f);
            Label("PULL", root, new Vector3(0.13f, -0.1f, -0.025f), 0.038f, new Color(0.9f, 0.48f, 0.2f));
            var handle = Box("Handle", root, new Vector3(0f, -0.27f, -0.035f), new Vector3(0.28f, 0.06f, 0.05f), grip);
            var postL = Box("HandlePostL", root, new Vector3(-0.12f, -0.27f, -0.015f), new Vector3(0.03f, 0.05f, 0.03f), steel);
            var postR = Box("HandlePostR", root, new Vector3(0.12f, -0.27f, -0.015f), new Vector3(0.03f, 0.05f, 0.03f), steel);
            var cover = Structure(root.gameObject, "检修盖板", EvaStructure.Weight.Light, EvaStructure.Kind.Slide, new Vector2(0f, -1f), 0.62f, new Vector2(0f, -0.27f), 0.15f, -0.315f, 0.006f, new[] { handle }, null, new[] { plate, inset, arrowShaft, arrowHeadL, arrowHeadR, postL, postR });

            for (var i = 0; i < 2; i++)
            {
                var x = i == 0 ? -0.36f : 0.36f;
                var knobRoot = Node("Knob" + (i + 1), root, new Vector3(x, 0.22f, -0.035f));
                var knobBase = Cylinder("Base", knobRoot, Vector3.zero, 0.06f, 0.04f, steel);
                var bar = Box("TBar", knobRoot, new Vector3(0f, 0f, -0.03f), new Vector3(0.14f, 0.032f, 0.03f), grip);
                var index = Box("Index", knobRoot, new Vector3(0.05f, 0f, -0.047f), new Vector3(0.03f, 0.012f, 0.004f), orange);
                Box("LockedMark", root, new Vector3(x + 0.085f, 0.22f, -0.02f), new Vector3(0.03f, 0.012f, 0.004f), orange);
                Box("OpenMark", root, new Vector3(x, 0.305f, -0.02f), new Vector3(0.012f, 0.03f, 0.004f), cyan);
                var knobLamp = Box("Lamp", root, new Vector3(x + (i == 0 ? 0.11f : -0.11f), 0.29f, -0.02f), new Vector3(0.028f, 0.028f, 0.006f), lamp);
                knobs[i] = Structure(knobRoot.gameObject, $"快拆旋钮 {i + 1}", EvaStructure.Weight.Light, EvaStructure.Kind.Rotate, Vector2.zero, 90f, Vector2.zero, 0.11f, -0.345f, 1f, new[] { bar }, new[] { knobLamp }, new[] { knobBase, index });
                knobs[i].clockwise = false;
                knobs[i].ratchet = true;
            }
            return cover;
        }

        /// <summary>步骤 4：被撞歪的模块（重·滑动），往左推回卡槽</summary>
        private static EvaStructure BuildModule(Transform panel)
        {
            Box("SlotRailTop", panel, new Vector3(-0.9f, 0.42f, -0.03f), new Vector3(0.5f, 0.03f, 0.05f), steel);
            Box("SlotRailBottom", panel, new Vector3(-0.9f, -0.06f, -0.03f), new Vector3(0.5f, 0.03f, 0.05f), steel);
            Box("SlotStop", panel, new Vector3(-1.145f, 0.18f, -0.03f), new Vector3(0.03f, 0.51f, 0.05f), orange);
            Box("SlotGhost", panel, new Vector3(-0.9f, 0.18f, -0.012f), new Vector3(0.4f, 0.4f, 0.004f), new Color(0.15f, 0.55f, 0.6f));
            var root = Node("Module", panel, new Vector3(-0.62f, 0.18f, -0.07f));
            var body = Node("Body", root, Vector3.zero);
            var bodyParts = new List<GameObject> { Box("Case", body, Vector3.zero, new Vector3(0.4f, 0.4f, 0.12f), steel) };
            for (var i = 0; i < 6; i++)
                bodyParts.Add(Box("Stripe" + i, body, new Vector3(-0.15f + i * 0.06f, 0.155f, -0.064f), new Vector3(0.06f, 0.06f, 0.008f), i % 2 == 0 ? orange : hazard));
            var scar1 = Box("WeldScar", body, new Vector3(-0.08f, -0.05f, -0.063f), new Vector3(0.18f, 0.02f, 0.006f), hazard);
            scar1.transform.localRotation = Quaternion.Euler(0f, 0f, 24f);
            var scar2 = Box("WeldScar2", body, new Vector3(0.04f, -0.12f, -0.063f), new Vector3(0.12f, 0.016f, 0.006f), hazard);
            scar2.transform.localRotation = Quaternion.Euler(0f, 0f, -12f);
            bodyParts.Add(scar1);
            bodyParts.Add(scar2);
            Label("PWR-C", body, new Vector3(-0.04f, 0.04f, -0.066f), 0.05f, new Color(0.15f, 0.17f, 0.18f));
            var handle = Box("Handle", body, new Vector3(0.24f, 0f, -0.03f), new Vector3(0.07f, 0.24f, 0.08f), grip);
            var moduleLamp = Box("Lamp", body, new Vector3(-0.13f, -0.14f, -0.065f), new Vector3(0.04f, 0.04f, 0.008f), lamp);
            var module = Structure(root.gameObject, "卡歪的模块", EvaStructure.Weight.Heavy, EvaStructure.Kind.Slide, new Vector2(-1f, 0f), 0.28f, new Vector2(0.24f, 0f), 0.15f, -0.21f, 0.006f, new[] { handle }, new[] { moduleLamp }, bodyParts.ToArray());
            module.tilted = body;
            module.tiltAngle = 7f;
            return module;
        }

        /// <summary>步骤 5：被撞弯的弹性挡板（弹性·滑动）。导轨是往左拐 90° 的四分之一圆：从下往上推，过弯后改往左推，
        /// 推到头保持到锁扣扣上。推的方向一路在转，手机的支撑方向要跟着转；撑不住就顺着弯导轨弹回去</summary>
        private static EvaStructure BuildBaffle(Transform panel, out Renderer[] hints)
        {
            var c = new Vector2(0.7f, -0.24f); // 圆弧导轨的圆心
            const float r = 0.36f;             // 挡板中心走的线的半径
            const float turn = -90f;           // 一共拐的角度（负值往左拐）
            var travel = r * Mathf.Abs(turn) * Mathf.Deg2Rad;
            // φ：从圆心看的角度（逆时针，0° 在正右）。起点 φ = 0（往上走），终点 φ = 90°（往左走）
            Vector3 At(float phi, float radius, float z) => new(c.x + radius * Mathf.Cos(phi * Mathf.Deg2Rad), c.y + radius * Mathf.Sin(phi * Mathf.Deg2Rad), z);
            void Arc(string name, float radius, float width, float from, float to, float z, float depth, Material material)
            {
                const int n = 14;
                var step = (to - from) / n;
                for (var i = 0; i < n; i++)
                {
                    var phi = from + step * (i + 0.5f);
                    var length = radius * Mathf.Abs(step) * Mathf.Deg2Rad + 0.008f;
                    // 方块的局部 y 沿切线：绕 z 逆时针转 φ 后，局部 y 指向 φ + 90°
                    Box(name + i, panel, At(phi, radius, z), new Vector3(width, length, depth), material).transform.localRotation = Quaternion.Euler(0f, 0f, phi);
                }
            }
            Arc("BaffleSlot", r, 0.06f, -24f, 114f, -0.008f, 0.01f, dark);
            Arc("BaffleRailIn", r - 0.16f, 0.03f, -24f, 114f, -0.04f, 0.05f, steel);
            Arc("BaffleRailOut", r + 0.16f, 0.03f, -24f, 114f, -0.04f, 0.05f, steel);
            // 起点后面的回位弹簧
            for (var side = -1; side <= 1; side += 2)
            for (var i = 0; i < 4; i++)
                Cylinder("Spring", panel, At(-21f + i * 3.6f, r + side * 0.09f, -0.05f), 0.035f, 0.016f, springSteel).transform.localRotation = Quaternion.identity;
            // 尽头：终点区和锁扣横在槽上（挡板前沿推到这里、保持住才扣上）
            var frontPhi = 90f + 0.08f / r * Mathf.Rad2Deg;
            var endZone = Box("EndZone", panel, At(frontPhi - 2f, r, -0.02f), new Vector3(0.36f, 0.014f, 0.006f), hint);
            endZone.transform.localRotation = Quaternion.Euler(0f, 0f, frontPhi - 2f);
            var latchPhi = frontPhi + 0.035f / r * Mathf.Rad2Deg;
            var latch = Box("Latch", panel, At(latchPhi, r, -0.07f), new Vector3(0.24f, 0.04f, 0.05f), hint);
            latch.transform.localRotation = Quaternion.Euler(0f, 0f, latchPhi);
            Box("LatchBase", panel, At(latchPhi + 5f, r, -0.04f), new Vector3(0.36f, 0.04f, 0.05f), steel).transform.localRotation = Quaternion.Euler(0f, 0f, latchPhi + 5f);
            Label("LATCH", panel, new Vector3(0.43f, 0.13f, -0.03f), 0.032f, new Color(0.3f, 0.36f, 0.38f));
            // 挡板：局部 +y 是起点处的前进方向（往上），跟着弯导轨转
            var root = Node("ElasticBaffle", panel, At(0f, r, -0.07f));
            var plateMid = Box("PlateMid", root, Vector3.zero, new Vector3(0.12f, 0.16f, 0.025f), springSteel);
            var wingL = Box("PlateWingL", root, new Vector3(-0.095f, -0.005f, 0.015f), new Vector3(0.08f, 0.16f, 0.025f), springSteel);
            wingL.transform.localRotation = Quaternion.Euler(0f, -24f, 6f);
            var wingR = Box("PlateWingR", root, new Vector3(0.095f, 0.008f, 0.015f), new Vector3(0.08f, 0.16f, 0.025f), springSteel);
            wingR.transform.localRotation = Quaternion.Euler(0f, 24f, -5f);
            var dent = Box("Dent", root, new Vector3(0.02f, 0.02f, -0.014f), new Vector3(0.06f, 0.04f, 0.004f), hazard);
            dent.transform.localRotation = Quaternion.Euler(0f, 0f, 18f);
            var handle = Box("Handle", root, new Vector3(0f, -0.12f, -0.03f), new Vector3(0.16f, 0.045f, 0.05f), grip);
            var baffleLamp = Box("Lamp", panel, new Vector3(1.2f, 0.3f, -0.02f), new Vector3(0.04f, 0.04f, 0.008f), lamp);
            hints = new[] { latch.GetComponent<Renderer>(), endZone.GetComponent<Renderer>() };
            var baffle = Structure(root.gameObject, "弹性挡板", EvaStructure.Weight.Elastic, EvaStructure.Kind.Slide, new Vector2(0f, 1f), travel, new Vector2(0f, -0.12f), 0.14f, -0.21f, 0.03f, new[] { handle }, new[] { baffleLamp }, new[] { plateMid, wingL, wingR, dent });
            baffle.arcAngle = turn;
            return baffle;
        }

        /// <summary>步骤 6：变形的锁定环（重·旋转），逆时针转一整圈（360°），凸耳转回下方的起点标记时锁死；转轴正对机器人重心。
        /// 握住后转手机，机器人带着它一起翻滚，转满一圈正好回到正立；环外一圈进度灯每转 30° 亮一盏</summary>
        private static EvaStructure BuildRing(Transform panel)
        {
            Cylinder("RingSeat", panel, new Vector3(0f, 0f, -0.01f), 0.27f, 0.02f, dark);
            Box("RingStartMark", panel, new Vector3(0f, -0.285f, -0.025f), new Vector3(0.05f, 0.03f, 0.008f), orange);
            Label("360°", panel, new Vector3(0.44f, -0.1f, -0.025f), 0.032f, new Color(0.25f, 0.6f, 0.65f));
            // 进度灯：从起点（正下方）沿逆时针方向排开，第 k 盏在逆时针转过 30°·(k+1) 的位置
            var progress = new Renderer[12];
            for (var k = 0; k < progress.Length; k++)
            {
                var a = (180f - (k + 1) * 30f) * Mathf.Deg2Rad; // 从正上方顺时针量
                progress[k] = Box("ProgressLamp" + k, panel, new Vector3(Mathf.Sin(a) * 0.335f, Mathf.Cos(a) * 0.335f, -0.02f), new Vector3(0.035f, 0.035f, 0.008f), lamp).GetComponent<Renderer>();
            }
            var root = Node("LockRing", panel, new Vector3(0f, 0f, -0.06f));
            var ringParts = new List<GameObject>();
            for (var k = 0; k < 12; k++)
            {
                var a = k * 30f;
                var p = new Vector3(Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad), 0f) * 0.2f;
                var seg = Box("Segment" + k, root, p, new Vector3(0.105f, 0.06f, 0.07f), k % 2 == 0 ? orange : hazard);
                seg.transform.localRotation = Quaternion.Euler(0f, 0f, -a);
                ringParts.Add(seg);
            }
            ringParts.Add(Cylinder("Hub", root, new Vector3(0f, 0f, -0.01f), 0.09f, 0.08f, steel));
            var handle = Box("Handle", root, new Vector3(0f, 0f, -0.065f), new Vector3(0.22f, 0.05f, 0.04f), grip);
            ringParts.Add(Box("IndexLug", root, new Vector3(0f, -0.2f, -0.05f), new Vector3(0.05f, 0.08f, 0.03f), white));
            Cylinder("AlignDot", root, new Vector3(0f, 0f, -0.09f), 0.018f, 0.01f, cyan);
            var ringLamp = Box("Lamp", panel, new Vector3(0.36f, 0.3f, -0.02f), new Vector3(0.04f, 0.04f, 0.008f), lamp);
            var ring = Structure(root.gameObject, "锁定环", EvaStructure.Weight.Heavy, EvaStructure.Kind.Rotate, Vector2.zero, 360f, Vector2.zero, 0.16f, -0.235f, 1f, new[] { handle }, new[] { ringLamp }, ringParts.ToArray());
            ring.clockwise = false;
            ring.progressRenderers = progress;
            return ring;
        }

        /// <summary>步骤 7：天线主轴（轻·滑入卡口）+ 卡口逆时针拧 60°（重·旋转，跟着机器人的翻滚转）</summary>
        private static (EvaStructure slide, EvaStructure twist) BuildAntenna(Transform panel)
        {
            Box("ShaftRailTop", panel, new Vector3(0.37f, -0.43f, -0.03f), new Vector3(0.86f, 0.025f, 0.04f), steel);
            Box("ShaftRailBottom", panel, new Vector3(0.37f, -0.67f, -0.03f), new Vector3(0.86f, 0.025f, 0.04f), steel);
            Cylinder("BayonetSocket", panel, new Vector3(0f, -0.55f, -0.015f), 0.155f, 0.03f, dark);
            for (var k = 0; k < 3; k++)
            {
                var a = (60f + k * 120f) * Mathf.Deg2Rad;
                Box("LockedNotch" + k, panel, new Vector3(Mathf.Sin(a) * 0.175f, -0.55f + Mathf.Cos(a) * 0.175f, -0.025f), new Vector3(0.035f, 0.035f, 0.01f), cyan);
            }
            Label("ANT-1", panel, new Vector3(-0.27f, -0.55f, -0.02f), 0.034f, new Color(0.3f, 0.36f, 0.38f));
            var slideRoot = Node("AntennaShaft", panel, new Vector3(0.62f, -0.55f, -0.08f));
            var shaftEnd = Cylinder("ShaftEnd", slideRoot, new Vector3(0f, 0f, 0.03f), 0.075f, 0.1f, white);
            var collar = Node("BayonetCollar", slideRoot, Vector3.zero);
            var collarParts = new List<GameObject> { Cylinder("CollarBody", collar, new Vector3(0f, 0f, -0.02f), 0.11f, 0.06f, steel) };
            for (var k = 0; k < 8; k++)
            {
                var a = k * 45f;
                var p = new Vector3(Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad), 0f) * 0.105f;
                var band = Box("Band" + k, collar, p + new Vector3(0f, 0f, -0.02f), new Vector3(0.07f, 0.03f, 0.065f), k % 2 == 0 ? orange : hazard);
                band.transform.localRotation = Quaternion.Euler(0f, 0f, -a);
                collarParts.Add(band);
            }
            for (var k = 0; k < 3; k++)
            {
                var a = k * 120f;
                var p = new Vector3(Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad), 0f) * 0.14f;
                var lug = Box("Lug" + k, collar, p + new Vector3(0f, 0f, -0.02f), new Vector3(0.045f, 0.045f, 0.05f), white);
                lug.transform.localRotation = Quaternion.Euler(0f, 0f, -a);
                collarParts.Add(lug);
            }
            var handle = Box("Handle", collar, new Vector3(0f, 0f, -0.065f), new Vector3(0.17f, 0.045f, 0.045f), grip);
            var shaftLamp = Box("Lamp", panel, new Vector3(-0.24f, -0.42f, -0.02f), new Vector3(0.04f, 0.04f, 0.008f), lamp);
            var slideParts = new List<GameObject> { shaftEnd };
            slideParts.AddRange(collarParts);
            var slide = Structure(slideRoot.gameObject, "天线主轴", EvaStructure.Weight.Light, EvaStructure.Kind.Slide, new Vector2(-1f, 0f), 0.62f, Vector2.zero, 0.15f, -0.255f, 0.006f, new[] { handle }, null, slideParts.ToArray());
            var twist = Structure(collar.gameObject, "天线卡口", EvaStructure.Weight.Heavy, EvaStructure.Kind.Rotate, Vector2.zero, 60f, Vector2.zero, 0.15f, -0.255f, 1f, new[] { handle }, new[] { shaftLamp }, collarParts.ToArray());
            twist.clockwise = false;
            return (slide, twist);
        }

        private static EvaStructure Structure(GameObject go, string name, EvaStructure.Weight weight, EvaStructure.Kind kind, Vector2 axis, float travel, Vector2 gripOffset, float pickRadius, float frontZ, float endZone, GameObject[] grips, GameObject[] lamps = null, GameObject[] highlights = null)
        {
            var s = go.AddComponent<EvaStructure>();
            s.displayName = name;
            s.weight = weight;
            s.kind = kind;
            s.axis = axis;
            s.travel = travel;
            s.gripOffset = gripOffset;
            s.pickRadius = pickRadius;
            s.frontZ = frontZ;
            s.endZone = endZone;
            s.moving = go.transform;
            s.gripRenderers = grips.Select(g => g.GetComponent<Renderer>()).ToArray();
            s.highlightRenderers = (highlights ?? Array.Empty<GameObject>()).Select(g => g.GetComponent<Renderer>()).ToArray();
            s.statusRenderers = (lamps ?? Array.Empty<GameObject>()).Select(g => g.GetComponent<Renderer>()).ToArray();
            return s;
        }

        private static Transform Jaw(Transform gripper, int side)
        {
            var jaw = Node(side < 0 ? "LeftJaw" : "RightJaw", gripper, new Vector3(side * 0.1f, 0f, 0.06f));
            Box("Jaw", jaw, new Vector3(0f, 0f, -0.02f), new Vector3(0.04f, 0.09f, 0.15f), steel);
            Box("Pad", jaw, new Vector3(-side * 0.018f, 0f, 0.05f), new Vector3(0.035f, 0.085f, 0.045f), orange);
            return jaw;
        }

        // ---------------------------------------------------------------------
        // 环境与材质
        // ---------------------------------------------------------------------

        private static void BuildEnvironment()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.17f, 0.18f, 0.2f);
            var skyPath = Root + "/Materials/M_Eva_Sky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if (sky == null)
            {
                var source = AssetDatabase.LoadAssetAtPath<Material>(Corridor + "/Materials/M_Space_Sky.mat");
                sky = source != null ? new Material(source) : new Material(Shader.Find("Skybox/Panoramic"));
                AssetDatabase.CreateAsset(sky, skyPath);
            }
            sky.SetFloat("_Rotation", SkyRotation);
            sky.SetFloat("_Exposure", 1f);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
            RenderSettings.customReflectionTexture = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 1f;
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Corridor + "/CorridorVolume.asset");
            if (profile == null) return;
            var volume = new GameObject("EVA_Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        private static void LoadMaterials()
        {
            white = Shared("M_Ext_White");
            steel = Shared("M_Ext_Steel");
            gray = Shared("M_LightGray_Matte");
            orange = Shared("M_SafetyOrange");
            cyan = Shared("M_Emissive_Cyan");
            dark = NewMaterial("M_Eva_Dark", new Color(0.075f, 0.09f, 0.1f), false);
            hazard = NewMaterial("M_Eva_HazardDark", new Color(0.11f, 0.11f, 0.11f), true, Color.black);
            springSteel = NewMaterial("M_Eva_Spring", new Color(0.86f, 0.64f, 0.2f), true, Color.black);
            grip = NewMaterial("M_Eva_Grip", new Color(0.78f, 0.81f, 0.82f), true, Color.black);
            lamp = NewMaterial("M_Eva_Lamp", EvaPalette.Lamp, true, EvaPalette.Lamp * 1.4f);
            hint = NewMaterial("M_Eva_Hint", new Color(0.2f, 0.24f, 0.25f), true, Color.black);
            labelMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Prototypes/Level1Maintenance/Materials/M_WorldLabel.mat");
        }

        private static Material Shared(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>(Corridor + "/Materials/" + name + ".mat") ?? throw new InvalidOperationException("缺少走廊材质 " + name);

        private static Material NewMaterial(string name, Color color, bool emissive, Color emission = default)
        {
            var path = Root + "/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shared(emissive ? "M_Emissive_Cyan" : "M_LightGray_Matte")) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            if (emissive)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission);
                // URP 的材质后处理会在没有自发光标记时清掉 _EMISSION（见走廊美术的踩坑记录）
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---------------------------------------------------------------------
        // 几何体
        // ---------------------------------------------------------------------

        private static Transform Node(string name, Transform parent, Vector3 position)
        {
            var t = new GameObject(name).transform;
            if (parent != null) t.SetParent(parent, false);
            t.localPosition = position;
            return t;
        }

        private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>纯色小方块（不需要单独材质的标记）</summary>
        private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Color color)
        {
            var go = Box(name, parent, position, size, cyan);
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_EmissionColor", color * 0.6f);
            go.GetComponent<Renderer>().SetPropertyBlock(block);
            return go;
        }

        /// <summary>轴线朝向面板法线（世界 z）的圆柱</summary>
        private static GameObject Cylinder(string name, Transform parent, Vector3 position, float radius, float depth, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(radius * 2f, depth * 0.5f, radius * 2f);
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        private static void Label(string text, Transform parent, Vector3 at, float size, Color color)
        {
            var go = new GameObject("Label_" + text, typeof(TextMesh));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var mesh = go.GetComponent<TextMesh>();
            mesh.text = text;
            mesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mesh.fontSize = 70;
            mesh.characterSize = size * 0.2f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = color;
            if (labelMaterial != null) go.AddComponent<WorldLabelDepth>().Configure(labelMaterial);
            else go.GetComponent<MeshRenderer>().sharedMaterial = mesh.font.material;
        }

        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = path.Substring(0, path.LastIndexOf('/'));
            Folder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(path.LastIndexOf('/') + 1));
        }

        private static void SetSerialized(UnityEngine.Object target, string key, object value)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(key) ?? throw new InvalidOperationException("缺少序列化字段 " + key);
            switch (value)
            {
                case bool b: property.boolValue = b; break;
                case float f: property.floatValue = f; break;
                case Color c: property.colorValue = c; break;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
