// 生成关卡 2 白模场景：菜单 SignalLost / 关卡 2 白模 / 生成场景（docs/关卡设计.md 2.9）。
//
// 场景、材质、网格都由这个脚本生成，改几何或接线时改这里再重新生成，不要手改场景 YAML。
// 几何都从缆长和几个角度推出来，保证插座正好在插头够得到的球面上：
//   悬挂点 Anchor 在舱顶中央，插头球心只能在以它为中心、半径 CableLength 的球面上（或球面内，电缆松弛时）。
//   方位角从镜头正前方（+z）往右（+x）量；纬度角是偏离竖直向下的角度。
//   插座 1：正前方墙上，纬度 60°，摆幅刚好到这里时速度最小。单次倾斜最多摆到约 50°，必须泵摆。
//   插座 2：右前方 60° 方位、纬度 50°，开口朝切线方向（从镜头看是逆时针转进去）。
//   管道：在插座 2 方位、纬度 40° 处与球面相切（再往外让开 0.8 米），直线摆冲向插座 2 会先撞上它；
//         沿圆周转的插头和管道几乎平行，擦过去也只损失一点速度。
// 重新生成会覆盖 Level2Shaft.unity；材质和网格原地更新，GUID 不变。

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using SignalLost.Prototypes.PhoneTerminal;

namespace SignalLost.Prototypes.Level2Shaft
{
    public static class Level2ShaftBuilder
    {
        private const string Root = "Assets/_Prototypes/Level2Shaft";
        public const string ScenePath = Root + "/Level2Shaft.unity";
        private const string MaterialDir = Root + "/Materials";
        private const string MeshDir = Root + "/Meshes";

        private static readonly Vector3 Anchor = new(0f, 29f, 0f);
        private const float CableLength = 20f;
        private const float WallRadius = 19.5f;
        private const float ShaftBottom = -30f;
        private const float ShaftTop = 31f;
        private const float PlugRadius = 0.6f;
        private const float CaptureOffset = PlugRadius;

        private const float Socket1Azimuth = 0f;
        private const float Socket1Latitude = 60f;
        private const float Socket2Azimuth = 60f;
        private const float Socket2Latitude = 50f;
        private const float PipeLatitude = 40f;
        private const float PipeOffset = 0.8f;
        private const float PipeRadius = 0.8f;

        // 平台顶面和插头最低点（悬挂点下方一个缆长）差不多高，镜头和静止的插头齐平、微微仰视：
        // 插头在画面中央，两个插座在它上方约 15°，不会被插头挡住；脚下的零件也在画面里
        private const float PlatformTop = 7.4f;
        private static readonly Vector3 CameraPosition = new(-3.6f, PlatformTop + 1.6f, -15f);
        private const float CameraPitch = 12f;
        private const float CameraFov = 70f;

        private static readonly float[] RingHeights = { -26f, -19f, -12f, -5f, 2f, 9f, 16f, 23f, 30f };
        private static readonly Color AmbientOff = new(0.12f, 0.13f, 0.16f);
        private static readonly Color AmbientOn = new(0.3f, 0.32f, 0.36f);

        [MenuItem("SignalLost/关卡 2 白模/生成场景")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureFolder(MaterialDir);
            EnsureFolder(MeshDir);
            var m = new Materials();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = AmbientOff;
            RenderSettings.skybox = null;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.012f;
            RenderSettings.fogColor = new Color(0.02f, 0.03f, 0.04f);

            // ---------------- 系统 ----------------
            var terminal = new GameObject("Terminal", typeof(Terminal), typeof(TerminalOverlay));
            Set(terminal.GetComponent<TerminalOverlay>(), "visible", false);
            Set(terminal.GetComponent<TerminalOverlay>(), "textColor", new Color(0.8f, 0.94f, 1f));

            var cameraObject = new GameObject("Robot Camera", typeof(Camera), typeof(AudioListener));
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetPositionAndRotation(CameraPosition, Quaternion.Euler(-CameraPitch, 0f, 0f));
            var camera = cameraObject.GetComponent<Camera>();
            camera.fieldOfView = CameraFov;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 300f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.015f, 0.02f, 0.025f);

            var level = new GameObject("Level");
            var tilt = level.AddComponent<ShaftTilt>();
            var levelLogic = level.AddComponent<ShaftLevel>();
            Set(levelLogic, "trajectoryMaterial", AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat"));
            var hud = level.AddComponent<ShaftHud>();
            var sounds = level.AddComponent<ShaftSounds>();

            // ---------------- 竖井 ----------------
            var environment = new GameObject("Shaft").transform;
            var wall = MeshObject("Wall", environment, Tube("ShaftWall", WallRadius, ShaftBottom, ShaftTop, 96, true), m.Wall);
            wall.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var ribs = new GameObject("Ribs").transform;
            ribs.SetParent(environment, false);
            for (var i = 0; i < 24; i++)
            {
                var dir = Azimuth(i * 15f + 7.5f);
                Box($"Rib {i}", ribs, dir * (WallRadius - 0.15f) + Vector3.up * ((ShaftTop + ShaftBottom) * 0.5f),
                    Quaternion.LookRotation(dir), new Vector3(0.5f, ShaftTop - ShaftBottom, 0.3f), m.Rib);
            }
            Cylinder("Ceiling", environment, new Vector3(0f, ShaftTop + 0.25f, 0f), Quaternion.identity, new Vector3(WallRadius * 2f + 0.2f, 0.25f, WallRadius * 2f + 0.2f), m.Dark);
            Cylinder("Floor", environment, new Vector3(0f, ShaftBottom - 0.25f, 0f), Quaternion.identity, new Vector3(WallRadius * 2f + 0.2f, 0.25f, WallRadius * 2f + 0.2f), m.Dark);
            Cylinder("Hub", environment, new Vector3(0f, ShaftTop - 0.8f, 0f), Quaternion.identity, new Vector3(3f, 0.8f, 3f), m.Hub);
            Cylinder("Pulley", environment, Anchor + Vector3.up * 0.25f, Quaternion.identity, new Vector3(1.4f, 0.2f, 1.4f), m.PlugDark);
            var catwalkMesh = Annulus("Catwalk", WallRadius - 1.7f, WallRadius - 0.05f, 96);
            MeshObject("Catwalk Upper", environment, catwalkMesh, m.Platform).transform.position = new Vector3(0f, 26f, 0f);
            MeshObject("Catwalk Lower", environment, catwalkMesh, m.Platform).transform.position = new Vector3(0f, -8f, 0f);

            var anchor = new GameObject("Anchor").transform;
            anchor.SetParent(environment, false);
            anchor.position = Anchor;

            // ---------------- 灯光 ----------------
            var lightsRoot = new GameObject("Lights");
            var shaftLights = lightsRoot.AddComponent<ShaftLights>();
            var key = new GameObject("Key Light", typeof(Light));
            key.transform.SetParent(lightsRoot.transform, false);
            key.transform.rotation = Quaternion.Euler(65f, -30f, 0f);
            var keyLight = key.GetComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.intensity = 0.3f;
            keyLight.color = new Color(0.6f, 0.7f, 0.85f);
            keyLight.shadows = LightShadows.None;

            var ringMesh = Tube("LightRing", WallRadius - 0.35f, -0.15f, 0.15f, 96, true);
            var rings = new List<Renderer>();
            for (var i = 0; i < RingHeights.Length; i++)
            {
                var ring = MeshObject($"Light Ring {i}", lightsRoot.transform, ringMesh, m.LightStrip);
                ring.transform.position = new Vector3(0f, RingHeights[i], 0f);
                ring.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                rings.Add(ring.GetComponent<Renderer>());
            }
            // URP 的点光源按距离平方衰减，几十米的竖井要几十的强度
            var emergencyColor = new Color(1f, 0.15f, 0.1f);
            var emergency = new[]
            {
                PointLight("Emergency Platform", lightsRoot.transform, new Vector3(0f, PlatformTop + 4f, -9f), emergencyColor, 25f, 22f),
                PointLight("Emergency Socket 1", lightsRoot.transform, new Vector3(0f, 23f, 15f), emergencyColor, 40f, 22f),
                PointLight("Emergency Socket 2", lightsRoot.transform, new Vector3(10.5f, 20f, 4.5f), emergencyColor, 40f, 22f),
                PointLight("Emergency Left", lightsRoot.transform, new Vector3(-15f, 12f, 4f), emergencyColor, 30f, 26f),
            };
            var lamps = new List<Light>();
            float[] lampHeights = { -20f, -10f, 0f, 6f, 13f, 19f, 24f, 28f };
            float[] lampAzimuths = { 30f, 150f, 270f, 90f, 210f, 330f, 120f, 240f };
            for (var i = 0; i < lampHeights.Length; i++)
                lamps.Add(PointLight($"Lamp {i}", lightsRoot.transform, Azimuth(lampAzimuths[i]) * 16f + Vector3.up * lampHeights[i], new Color(0.9f, 0.95f, 1f), 0f, 40f));
            SetArray(shaftLights, "rings", rings.ToArray());
            SetArray(shaftLights, "lamps", lamps.ToArray());
            SetArray(shaftLights, "emergency", emergency);
            Set(shaftLights, "lampIntensity", 60f);
            Set(shaftLights, "ambientOff", AmbientOff);
            Set(shaftLights, "ambientOn", AmbientOn);

            // ---------------- 平台与小零件 ----------------
            var platform = new GameObject("Platform").transform;
            // 平台从背后的墙伸到 z = platformFront；先按顶面 y = 0 摆好，最后整体抬到 PlatformTop
            const float platformFront = -3f;
            var deckDepth = WallRadius + platformFront;
            var deckCenterZ = (-WallRadius + platformFront) * 0.5f;
            Box("Deck", platform, new Vector3(0f, -0.3f, deckCenterZ), Quaternion.identity, new Vector3(12f, 0.6f, deckDepth), m.Platform, true);
            Box("Curb Front", platform, new Vector3(0f, 0.175f, platformFront - 0.1f), Quaternion.identity, new Vector3(12f, 0.35f, 0.2f), m.Hazard, true);
            Box("Curb Back", platform, new Vector3(0f, 0.175f, -WallRadius + 0.3f), Quaternion.identity, new Vector3(12f, 0.35f, 0.2f), m.Hazard, true);
            Box("Curb Left", platform, new Vector3(-5.9f, 0.175f, deckCenterZ), Quaternion.identity, new Vector3(0.2f, 0.35f, deckDepth), m.Hazard, true);
            Box("Curb Right", platform, new Vector3(5.9f, 0.175f, deckCenterZ), Quaternion.identity, new Vector3(0.2f, 0.35f, deckDepth), m.Hazard, true);
            for (var x = -6f; x <= 6.01f; x += 2f)
                Box("Post", platform, new Vector3(x, 0.55f, platformFront - 0.1f), Quaternion.identity, new Vector3(0.08f, 1.1f, 0.08f), m.Rib);
            Box("Rail Front", platform, new Vector3(0f, 1.1f, platformFront - 0.1f), Quaternion.identity, new Vector3(12f, 0.06f, 0.06f), m.Rib);
            foreach (var side in new[] { -6f, 6f })
            {
                for (var z = platformFront; z >= -WallRadius + 1f; z -= 2.5f)
                    Box("Post", platform, new Vector3(side, 0.55f, z), Quaternion.identity, new Vector3(0.08f, 1.1f, 0.08f), m.Rib);
                Box("Rail Side", platform, new Vector3(side, 1.1f, deckCenterZ), Quaternion.identity, new Vector3(0.06f, 0.06f, deckDepth), m.Rib);
            }

            var friction = PhysicsMat();
            foreach (var c in platform.GetComponentsInChildren<Collider>()) c.sharedMaterial = friction;
            platform.position = Vector3.up * PlatformTop;
            var partsRoot = new GameObject("Parts");
            var parts = partsRoot.AddComponent<SlidingParts>();
            Part(partsRoot.transform, PrimitiveType.Cube, "Crate Large", new Vector3(-2.5f, 0.36f, -8.5f), Quaternion.Euler(0f, 20f, 0f), new Vector3(0.7f, 0.7f, 0.7f), m.Crate, 8f, friction);
            Part(partsRoot.transform, PrimitiveType.Cube, "Crate Small", new Vector3(1.8f, 0.26f, -7.6f), Quaternion.Euler(0f, -12f, 0f), new Vector3(0.5f, 0.5f, 0.5f), m.Part, 4f, friction);
            Part(partsRoot.transform, PrimitiveType.Cylinder, "Pipe Offcut", new Vector3(0.3f, 0.16f, -9.2f), Quaternion.Euler(0f, 35f, 90f), new Vector3(0.3f, 0.5f, 0.3f), m.Rib, 3f, friction);
            Part(partsRoot.transform, PrimitiveType.Cube, "Toolbox", new Vector3(3.2f, 0.19f, -9.6f), Quaternion.Euler(0f, 70f, 0f), new Vector3(0.6f, 0.35f, 0.35f), m.Toolbox, 5f, friction);
            Part(partsRoot.transform, PrimitiveType.Cube, "Bracket", new Vector3(-1f, 0.19f, -7.2f), Quaternion.Euler(0f, 5f, 0f), new Vector3(0.35f, 0.35f, 0.35f), m.Part, 2f, friction);
            Part(partsRoot.transform, PrimitiveType.Cylinder, "Canister", new Vector3(-3.6f, 0.31f, -10.2f), Quaternion.identity, new Vector3(0.4f, 0.3f, 0.4f), m.Crate, 3f, friction);
            Part(partsRoot.transform, PrimitiveType.Cube, "Panel", new Vector3(2.6f, 0.05f, -6.9f), Quaternion.Euler(0f, -25f, 0f), new Vector3(0.8f, 0.08f, 0.6f), m.Part, 2f, friction);
            partsRoot.transform.position = Vector3.up * PlatformTop;

            // ---------------- 插头与电缆 ----------------
            var plug = new GameObject("Plug").transform;
            plug.position = Anchor + Vector3.down * CableLength;
            Cylinder("Body", plug, Vector3.zero, Quaternion.identity, new Vector3(0.9f, 0.5f, 0.9f), m.Plug, local: true);
            Cylinder("Collar", plug, new Vector3(0f, 0.42f, 0f), Quaternion.identity, new Vector3(1.05f, 0.08f, 1.05f), m.PlugGlow, local: true);
            // 插头自带一盏琥珀色工作灯：断电的竖井里，摆到远处也看得见插头，还能照亮经过的墙面
            var plugLight = PointLight("Plug Light", plug, Vector3.zero, new Color(1f, 0.62f, 0.3f), 12f, 14f);
            plugLight.transform.localPosition = new Vector3(0f, 0.2f, 0f);
            Cylinder("Strain Relief", plug, new Vector3(0f, 0.72f, 0f), Quaternion.identity, new Vector3(0.45f, 0.22f, 0.45f), m.PlugDark, local: true);
            Box("Prong A", plug, new Vector3(-0.2f, -0.72f, 0f), Quaternion.identity, new Vector3(0.1f, 0.45f, 0.24f), m.Prong, local: true);
            Box("Prong B", plug, new Vector3(0.2f, -0.72f, 0f), Quaternion.identity, new Vector3(0.1f, 0.45f, 0.24f), m.Prong, local: true);
            Cylinder("Pin", plug, new Vector3(0f, -0.7f, 0.25f), Quaternion.identity, new Vector3(0.12f, 0.22f, 0.12f), m.Prong, local: true);
            var attach = new GameObject("Cable Attach").transform;
            attach.SetParent(plug, false);
            attach.localPosition = new Vector3(0f, 0.92f, 0f);

            var cable = new GameObject("Cable", typeof(LineRenderer));
            var pendulum = cable.AddComponent<CablePendulum>();
            var line = cable.GetComponent<LineRenderer>();
            line.widthMultiplier = 0.32f;
            line.numCapVertices = 2;
            line.numCornerVertices = 2;
            line.sharedMaterial = m.Cable;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.positionCount = 2;
            line.SetPositions(new[] { Anchor, attach.position });
            var cableLine = cable.AddComponent<CableLine>();
            Set(cableLine, "pendulum", pendulum);
            Set(cableLine, "plugAttach", attach);

            // ---------------- 插座与管道 ----------------
            var socket1 = Socket("Socket 1", "插座 1", Socket1Azimuth, Socket1Latitude, Vector3.forward, new Vector3(2.4f, 2.4f, 1.6f), 1.5f, 18f, false, m);
            // 插座 2 的捕获区大一些：圆锥摆的纬度对倾斜幅度很敏感，2.4 米约等于 ±7° 的纬度窗口
            var tangent = -Tangent(Socket2Azimuth);
            var socket2 = Socket("Socket 2", "插座 2", Socket2Azimuth, Socket2Latitude, tangent, new Vector3(2.2f, 2.2f, 1.8f), 2.4f, 90f, true, m);
            // 插座 2 悬在墙前：用一根托架连到墙上
            var housing2 = socket2.transform.position + tangent * 0.9f;
            var outward = new Vector3(housing2.x, 0f, housing2.z).normalized;
            var start = new Vector3(housing2.x, 0f, housing2.z).magnitude + 1.1f;
            Box("Bracket", socket2.transform, new Vector3(0f, housing2.y, 0f) + outward * ((start + WallRadius) * 0.5f), Quaternion.LookRotation(outward), new Vector3(0.6f, 0.9f, WallRadius - start + 0.3f), m.Housing);

            var pipe = Pipe(m);

            // ---------------- 火花 ----------------
            var sparksObject = new GameObject("Sparks", typeof(ParticleSystem));
            sparksObject.GetComponent<ParticleSystemRenderer>().sharedMaterial = m.Sparks;
            var sparks = sparksObject.AddComponent<Sparks>();

            // ---------------- 接线 ----------------
            Set(pendulum, "anchor", anchor);
            Set(pendulum, "plug", plug);
            Set(pendulum, "viewReference", cameraObject.transform);
            Set(pendulum, "tilt", tilt);
            SetArray(pendulum, "pipes", new Object[] { pipe });
            SetArray(pendulum, "sockets", new Object[] { socket1, socket2 });
            Set(pendulum, "cableLength", CableLength);
            Set(pendulum, "wallRadius", WallRadius);
            Set(pendulum, "plugRadius", PlugRadius);
            Set(parts, "pendulum", pendulum);
            Set(sounds, "parts", parts);
            Set(hud, "pendulum", pendulum);
            Set(hud, "viewer", cameraObject.transform);
            Set(levelLogic, "pendulum", pendulum);
            Set(levelLogic, "tilt", tilt);
            Set(levelLogic, "socket1", socket1);
            Set(levelLogic, "socket2", socket2);
            Set(levelLogic, "hud", hud);
            Set(levelLogic, "lights", shaftLights);
            Set(levelLogic, "parts", parts);
            Set(levelLogic, "sounds", sounds);
            Set(levelLogic, "sparks", sparks);

            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.All(s => s.path != ScenePath))
            {
                scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[L2] 白模场景已生成：{ScenePath}");
        }

        // ---------------------------------------------------------------------
        // 几何
        // ---------------------------------------------------------------------

        /// <summary>方位角（度，从 +z 往 +x 量）的水平单位向量</summary>
        private static Vector3 Azimuth(float degrees) =>
            new(Mathf.Sin(degrees * Mathf.Deg2Rad), 0f, Mathf.Cos(degrees * Mathf.Deg2Rad));

        /// <summary>方位角增大的水平切向</summary>
        private static Vector3 Tangent(float degrees) =>
            new(Mathf.Cos(degrees * Mathf.Deg2Rad), 0f, -Mathf.Sin(degrees * Mathf.Deg2Rad));

        /// <summary>插头球心可达球面上的点</summary>
        private static Vector3 OnSphere(float azimuth, float latitude) =>
            Anchor + CableLength * (Azimuth(azimuth) * Mathf.Sin(latitude * Mathf.Deg2Rad) + Vector3.down * Mathf.Cos(latitude * Mathf.Deg2Rad));

        private static ShaftSocket Socket(string name, string display, float azimuth, float latitude, Vector3 insert, Vector3 housing, float captureRadius, float speedLimit, bool sideways, Materials m)
        {
            // 捕获区中心在球面上，插座口在它沿插入方向再往里一个插头半径
            var mouth = OnSphere(azimuth, latitude) + insert * CaptureOffset;
            var root = new GameObject(name).transform;
            root.SetPositionAndRotation(mouth, Quaternion.LookRotation(insert, Vector3.up));
            Box("Housing", root, new Vector3(0f, 0f, housing.z * 0.5f), Quaternion.identity, housing, m.Housing, local: true);
            Box("Mouth", root, new Vector3(0f, 0f, -0.01f), Quaternion.identity, new Vector3(1.25f, 1.25f, 0.04f), m.Dark, local: true);
            var outer = housing.x * 0.84f;
            const float bar = 0.24f;
            var indicators = new List<Renderer>
            {
                Box("Frame Top", root, new Vector3(0f, (outer - bar) * 0.5f, -0.03f), Quaternion.identity, new Vector3(outer, bar, 0.06f), m.Indicator, local: true).GetComponent<Renderer>(),
                Box("Frame Bottom", root, new Vector3(0f, -(outer - bar) * 0.5f, -0.03f), Quaternion.identity, new Vector3(outer, bar, 0.06f), m.Indicator, local: true).GetComponent<Renderer>(),
                Box("Frame Left", root, new Vector3(-(outer - bar) * 0.5f, 0f, -0.03f), Quaternion.identity, new Vector3(bar, outer - 2f * bar, 0.06f), m.Indicator, local: true).GetComponent<Renderer>(),
                Box("Frame Right", root, new Vector3((outer - bar) * 0.5f, 0f, -0.03f), Quaternion.identity, new Vector3(bar, outer - 2f * bar, 0.06f), m.Indicator, local: true).GetComponent<Renderer>(),
                Box("Beacon", root, new Vector3(0f, housing.y * 0.5f + 0.25f, housing.z * 0.3f), Quaternion.identity, new Vector3(0.5f, 0.5f, 0.5f), m.Indicator, local: true).GetComponent<Renderer>(),
            };
            var socket = root.gameObject.AddComponent<ShaftSocket>();
            Set(socket, "displayName", display);
            Set(socket, "captureRadius", captureRadius);
            Set(socket, "captureOffset", CaptureOffset);
            Set(socket, "speedLimit", speedLimit);
            Set(socket, "requireDirection", sideways);
            Set(socket, "maxAngle", 30f);
            Set(socket, "housingSize", housing);
            SetArray(socket, "indicators", indicators.ToArray());
            return socket;
        }

        private static ShaftPipe Pipe(Materials m)
        {
            // 与球面相切的点，再沿球面外法线让开 PipeOffset；管道沿切向横穿竖井，两端插进墙里
            var touch = OnSphere(Socket2Azimuth, PipeLatitude);
            var axisPoint = touch + (touch - Anchor).normalized * PipeOffset;
            var dir = Tangent(Socket2Azimuth);
            var p = new Vector2(axisPoint.x, axisPoint.z);
            var d = new Vector2(dir.x, dir.z);
            var pd = Vector2.Dot(p, d);
            var root = Mathf.Sqrt(pd * pd - p.sqrMagnitude + WallRadius * WallRadius);
            var t0 = -pd - root;
            var t1 = -pd + root;
            var center = axisPoint + dir * ((t0 + t1) * 0.5f);
            var halfLength = (t1 - t0) * 0.5f + 0.3f;

            var go = Cylinder("Pipe", null, center, Quaternion.FromToRotation(Vector3.up, dir), new Vector3(PipeRadius * 2f, halfLength, PipeRadius * 2f), m.Pipe);
            for (var s = -halfLength + 2f; s < halfLength - 1f; s += 4f)
                Cylinder("Flange", go.transform, new Vector3(0f, s / halfLength, 0f), Quaternion.identity, new Vector3(1.18f, 0.1f / halfLength, 1.18f), m.PlugDark, local: true);
            var pipe = go.AddComponent<ShaftPipe>();
            Set(pipe, "radius", PipeRadius);
            Set(pipe, "halfLength", halfLength);
            Set(pipe, "bounce", 0.5f);
            return pipe;
        }

        // ---------------------------------------------------------------------
        // 物体
        // ---------------------------------------------------------------------

        private static GameObject Box(string name, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale, Material material, bool collider = false, bool local = false) =>
            Primitive(PrimitiveType.Cube, name, parent, position, rotation, scale, material, collider, local);

        private static GameObject Cylinder(string name, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale, Material material, bool collider = false, bool local = false) =>
            Primitive(PrimitiveType.Cylinder, name, parent, position, rotation, scale, material, collider, local);

        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale, Material material, bool collider, bool local)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            if (local) go.transform.SetLocalPositionAndRotation(position, rotation);
            else go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        private static void Part(Transform parent, PrimitiveType type, string name, Vector3 position, Quaternion rotation, Vector3 scale, Material material, float mass, PhysicsMaterial friction)
        {
            var go = Primitive(type, name, parent, position, rotation, scale, material, true, false);
            go.GetComponent<Collider>().sharedMaterial = friction;
            var body = go.AddComponent<Rigidbody>();
            body.mass = mass;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearDamping = 0.05f;
            body.angularDamping = 0.3f;
        }

        private static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        private static Light PointLight(string name, Transform parent, Vector3 position, Color color, float intensity, float range)
        {
            var go = new GameObject(name, typeof(Light));
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var light = go.GetComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }

        // ---------------------------------------------------------------------
        // 网格（原地更新，GUID 不变）
        // ---------------------------------------------------------------------

        /// <summary>竖直的圆筒侧面，inward 为 true 时从里面看得见</summary>
        private static Mesh Tube(string name, float radius, float y0, float y1, int segments, bool inward)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (var i = 0; i <= segments; i++)
            {
                var a = i * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var n = inward ? -dir : dir;
                vertices.Add(dir * radius + Vector3.up * y0);
                vertices.Add(dir * radius + Vector3.up * y1);
                normals.Add(n);
                normals.Add(n);
                uvs.Add(new Vector2((float)i / segments * 8f, y0 / 4f));
                uvs.Add(new Vector2((float)i / segments * 8f, y1 / 4f));
            }
            for (var i = 0; i < segments; i++)
            {
                var b0 = i * 2;
                var t0 = b0 + 1;
                var b1 = b0 + 2;
                var t1 = b0 + 3;
                if (inward) triangles.AddRange(new[] { t1, t0, b0, t1, b0, b1 });
                else triangles.AddRange(new[] { t0, t1, b1, t0, b1, b0 });
            }
            return SaveMesh(name, vertices, normals, uvs, triangles);
        }

        /// <summary>水平圆环（上下两面都可见）</summary>
        private static Mesh Annulus(string name, float inner, float outer, int segments)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach (var up in new[] { true, false })
            {
                var start = vertices.Count;
                for (var i = 0; i <= segments; i++)
                {
                    var a = i * Mathf.PI * 2f / segments;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    vertices.Add(dir * inner);
                    vertices.Add(dir * outer);
                    normals.Add(up ? Vector3.up : Vector3.down);
                    normals.Add(up ? Vector3.up : Vector3.down);
                    uvs.Add(new Vector2((float)i / segments * 16f, 0f));
                    uvs.Add(new Vector2((float)i / segments * 16f, 1f));
                }
                for (var i = 0; i < segments; i++)
                {
                    var in0 = start + i * 2;
                    var out0 = in0 + 1;
                    var in1 = in0 + 2;
                    var out1 = in0 + 3;
                    if (up) triangles.AddRange(new[] { in1, out1, out0, in1, out0, in0 });
                    else triangles.AddRange(new[] { in0, out0, out1, in0, out1, in1 });
                }
            }
            return SaveMesh(name, vertices, normals, uvs, triangles);
        }

        private static Mesh SaveMesh(string name, List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs, List<int> triangles)
        {
            var path = $"{MeshDir}/{name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            var created = mesh == null;
            if (created) mesh = new Mesh { name = name };
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            if (created) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // ---------------------------------------------------------------------
        // 材质（原地更新，GUID 不变）
        // ---------------------------------------------------------------------

        private sealed class Materials
        {
            public readonly Material Wall = Lit("Wall", new Color(0.17f, 0.18f, 0.2f), 0.5f, 0.3f);
            public readonly Material Rib = Lit("Rib", new Color(0.24f, 0.25f, 0.27f), 0.6f, 0.35f);
            public readonly Material Dark = Lit("Dark", new Color(0.04f, 0.04f, 0.05f), 0.2f, 0.2f);
            public readonly Material Hub = Lit("Hub", new Color(0.22f, 0.22f, 0.24f), 0.7f, 0.4f);
            public readonly Material Platform = Lit("Platform", new Color(0.3f, 0.31f, 0.32f), 0.4f, 0.3f);
            public readonly Material Hazard = Lit("Hazard", new Color(0.85f, 0.65f, 0.1f), 0.1f, 0.3f);
            public readonly Material Part = Lit("Part", new Color(0.45f, 0.48f, 0.5f), 0.5f, 0.4f);
            public readonly Material Crate = Lit("Crate", new Color(0.75f, 0.38f, 0.1f), 0.1f, 0.3f);
            public readonly Material Toolbox = Lit("Toolbox", new Color(0.7f, 0.12f, 0.1f), 0.2f, 0.4f);
            public readonly Material Plug = Lit("Plug", new Color(0.95f, 0.45f, 0.08f), 0.1f, 0.45f);
            public readonly Material PlugDark = Lit("PlugDark", new Color(0.1f, 0.1f, 0.11f), 0.3f, 0.3f);
            public readonly Material Prong = Lit("Prong", new Color(0.8f, 0.8f, 0.82f), 0.9f, 0.7f);
            public readonly Material Housing = Lit("SocketHousing", new Color(0.3f, 0.32f, 0.35f), 0.6f, 0.4f);
            public readonly Material Pipe = Lit("Pipe", new Color(0.36f, 0.4f, 0.44f), 0.7f, 0.45f);
            public readonly Material Indicator = Make("Indicator", "Universal Render Pipeline/Unlit", new Color(0.16f, 0.2f, 0.24f));
            public readonly Material LightStrip = Make("LightStrip", "Universal Render Pipeline/Unlit", new Color(0.08f, 0.1f, 0.12f));
            public readonly Material PlugGlow = Make("PlugGlow", "Universal Render Pipeline/Unlit", new Color(1f, 0.78f, 0.45f));
            public readonly Material Cable = Make("Cable", "Universal Render Pipeline/Unlit", new Color(0.2f, 0.21f, 0.23f));
            public readonly Material Sparks = Make("Sparks", "Universal Render Pipeline/Particles/Unlit", Color.white);

            private static Material Lit(string name, Color color, float metallic, float smoothness)
            {
                var material = Make(name, "Universal Render Pipeline/Lit", color);
                material.SetFloat("_Metallic", metallic);
                material.SetFloat("_Smoothness", smoothness);
                return material;
            }

            private static Material Make(string name, string shaderName, Color color)
            {
                var path = $"{MaterialDir}/{name}.mat";
                var shader = Shader.Find(shaderName);
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(shader) { name = name };
                    AssetDatabase.CreateAsset(material, path);
                }
                else if (material.shader != shader)
                {
                    material.shader = shader;
                }
                material.SetColor("_BaseColor", color);
                EditorUtility.SetDirty(material);
                return material;
            }
        }

        private static PhysicsMaterial PhysicsMat()
        {
            var path = $"{MaterialDir}/PartFriction.asset";
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material == null)
            {
                material = new PhysicsMaterial("PartFriction");
                AssetDatabase.CreateAsset(material, path);
            }
            material.dynamicFriction = 0.2f;
            material.staticFriction = 0.25f;
            material.bounciness = 0.05f;
            material.frictionCombine = PhysicsMaterialCombine.Average;
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---------------------------------------------------------------------
        // 序列化字段（组件的字段是 private [SerializeField]，只能这样设）
        // ---------------------------------------------------------------------

        private static void Set(Object target, string field, object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null)
            {
                Debug.LogError($"[L2] {target.GetType().Name} 没有字段 {field}");
                return;
            }
            switch (value)
            {
                case null: p.objectReferenceValue = null; break;
                case Object o: p.objectReferenceValue = o; break;
                case float f: p.floatValue = f; break;
                case int i: p.intValue = i; break;
                case bool b: p.boolValue = b; break;
                case string s: p.stringValue = s; break;
                case Vector3 v: p.vector3Value = v; break;
                case Color c: p.colorValue = c; break;
                default: Debug.LogError($"[L2] 不支持的字段类型 {value.GetType().Name}"); return;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            p.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
