using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level6ArkBurn.Editor
{
    public static class ArkBurnValidation
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [MenuItem("SignalLost/终局关（方舟转向与点火）/校验飞轮容错")]
        public static void ValidateCrank()
        {
            var crank = new ArkBurnCrankInput();
            Vector2 Point(float angle) => new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad)) * .2f;
            void Check(bool condition, string message) { if (!condition) throw new Exception("[L6 validation] " + message); }
            Check(crank.Step(true, true, true, Point(0), 0f, .02f) == 0 && crank.Held, "capture must seed without rotation");
            Check(Mathf.Abs(crank.Step(true, true, false, Point(-12), .02f, .02f) - 12f) < .001f, "fast circle must drive after leaving capture zone");
            Check(crank.Step(false, false, false, Point(-90), .1f, .02f) == 0 && crank.Held, "short tracking loss must retain grip without rotation");
            Check(crank.Step(true, true, false, Point(-120), .16f, .02f) == 0 && crank.Held, "reacquisition must not add the missing arc");
            Check(crank.Step(true, true, false, Point(-130), .18f, .02f) == 0, "reacquisition settling must not generate travel");
            Check(crank.Step(true, true, false, Point(-142), .24f, .02f) > 11f, "rotation must resume after settling without reopening hand");
            Check(crank.Step(true, false, false, Point(-150), .28f, .02f) == 0 && crank.Held, "grip flicker must retain grip");
            Check(crank.Step(true, true, false, Point(-160), .30f, .02f) == 0 && crank.Held, "grip recovery must reseed");
            crank.Step(true, false, false, Point(-160), .55f, .02f);
            Check(!crank.Held, "intentional release must let go");
            crank.Step(true, true, true, Point(170), .60f, .02f);
            Check(Mathf.Abs(crank.Step(true, true, false, Point(-178), .62f, .02f) + 12f) < .001f, "angle wrap must preserve signed rotation");
            Check(crank.Step(true, true, false, Point(-60), .64f, .02f) == 0, "landmark teleport must be rejected");
            crank.Step(false, false, false, Point(0), 1.2f, .02f);
            Check(!crank.Held, "long loss must release");
            Check(crank.Step(true, true, true, Point(0), 1.22f, .02f) == 0 && crank.Held, "held fist must reacquire at wheel");
            crank.Reset();
            Check(!crank.Held, "restart must clear capture");
            Debug.Log("[L6 validation] PASS: fast circles, dropout, grip flicker, settling, release, wrap, teleport, reacquisition, reset");
        }

        // Run with -executeMethod ...ArkBurnValidation.BuildAndValidateBatch (without -quit).
        public static void BuildAndValidateBatch()
        {
            ValidateCrank();
            Level6ArkBurnBuilder.UpdateShotLayout();
            var visuals = Object.FindFirstObjectByType<ArkBurnVisuals>();
            visuals.SetJettisonShot(true);
            var vp = visuals.mainCamera.WorldToViewportPoint(visuals.smallWheelPivot.position);
            if (Vector2.Distance(new Vector2(vp.x, vp.y), new Vector2(.5f, .5f)) > .01f || vp.z <= 0f)
                throw new Exception("[L6 validation] wheel is not centred");
            Debug.Log("[L6 validation] PASS: wheel viewport " + vp);
            // The scene is already saved with the normal console camera; runtime selects shot one.
            SessionState.SetBool("L6Validation", true);
            EditorApplication.update += Poll;
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        private static void Resume()
        {
            if (SessionState.GetBool("L6Validation", false)) EditorApplication.update += Poll;
        }

        private static void Poll()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling || Time.frameCount < 2) return;
            EditorApplication.update -= Poll;
            Smoke();
        }

        private static void Smoke()
        {
            try
            {
                var level = Object.FindFirstObjectByType<ArkBurnLevel>();
                level.Restart();
                void Enter(ArkBurnLevel.Stage stage) => typeof(ArkBurnLevel).GetMethod("EnterStage", Private).Invoke(level, new object[] { stage });
                void Tick() => typeof(ArkBurnLevel).GetMethod("Update", Private).Invoke(level, null);
                void Age(float age) => typeof(ArkBurnLevel).GetField("stageAge", Private).SetValue(level, age);
                void Check(bool condition, string message) { if (!condition) throw new Exception("[L6 validation] " + message); }
                var visuals = level.visuals;
                var wheel = visuals.mainCamera.WorldToViewportPoint(visuals.smallWheelPivot.position);
                Check(Mathf.Abs(wheel.x - .5f) < .01f && Mathf.Abs(wheel.y - .5f) < .01f, "restart must select centred junction shot");
                level.hud.SetCenterMessage(null);
                Capture(visuals.mainCamera, "l6-junction.png");
                Enter(ArkBurnLevel.Stage.JettisonDeparture);
                Age(3.9f);
                Tick();
                var black = GameObject.Find("EndingBlack").GetComponent<Image>();
                Check(black.color.a > .99f, "departure must reach black before camera cut");
                Age(4.1f);
                Tick();
                Check(level.CurrentStage == ArkBurnLevel.Stage.Slew && black.color.a > .99f, "cut must switch to slew under black");
                Check(Vector3.Distance(visuals.cameraRig.position, visuals.consoleCameraPose.position) < .01f, "second shot must return to console");
                Age(1f);
                Tick();
                Check(black.color.a < .01f, "second shot must fade in");
                var demo = Object.FindFirstObjectByType<ArkBurnFlightDemo>();
                Check(demo != null && demo.gameObject.activeInHierarchy, "slew tutorial must be visible");
                level.hud.SetCenterMessage(null);
                Capture(visuals.mainCamera, "l6-slew-demo.png");
                Enter(ArkBurnLevel.Stage.ThrottleMaxQ);
                Tick();
                Check(demo.gameObject.activeInHierarchy, "最大结构载荷 tutorial must be visible even while waiting for phone");
                level.SelectArmSource(SignalLost.Core.Arm.ArmInputRouter.InputSource.KeyboardMouse);
                typeof(ArkBurnPhoneInput).GetMethod("Update", Private).Invoke(level.phoneInput, null);
                level.hud.SetSlewHud(false, Vector2.zero, 0f, 0f, 0f, 0f, false);
                Age(2f);
                Tick();
                level.hud.SetCenterMessage(null);
                Capture(visuals.mainCamera, "l6-trim-demo.png");
                foreach (var stage in new[] { ArkBurnLevel.Stage.SafetyLatch, ArkBurnLevel.Stage.ThrottleDetent, ArkBurnLevel.Stage.ThrottlePreheat, ArkBurnLevel.Stage.RedlineOverride, ArkBurnLevel.Stage.SilenceBeat })
                {
                    Enter(stage);
                    Tick();
                    Check(!demo.gameObject.activeSelf, "tutorial must hide outside phone flight stages");
                }
                level.Restart();
                Tick();
                Check(level.CurrentStage == ArkBurnLevel.Stage.Jettison && black.color.a < .01f, "restart must clear transition");
                Debug.Log("[L6 validation] PASS: play-mode shots, blackout cut, fade-in, both tutorials, stage cleanup, restart");
                SessionState.SetBool("L6Validation", false);
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                SessionState.SetBool("L6Validation", false);
                EditorApplication.Exit(1);
            }
        }

        private static void Capture(Camera camera, string fileName)
        {
            var canvas = Object.FindFirstObjectByType<ArkBurnHud>().GetComponentInChildren<Canvas>();
            var originalMode = canvas.renderMode;
            var originalCamera = canvas.worldCamera;
            var target = camera.targetTexture;
            var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(1920, 1080, 24);
            var pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = .2f;
                camera.targetTexture = rt;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0f, 0f, 1920f, 1080f), 0, 0);
                pixels.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(Application.dataPath, "../Logs/" + fileName), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = target;
                RenderTexture.active = active;
                canvas.renderMode = originalMode;
                canvas.worldCamera = originalCamera;
                Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
