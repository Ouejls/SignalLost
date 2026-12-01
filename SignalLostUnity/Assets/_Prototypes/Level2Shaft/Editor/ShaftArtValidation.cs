// Batch entry point: imports art, upgrades the saved L2 scene, checks gameplay
// invariants and captures actual URP views. Outputs are ignored under Logs/.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level2Shaft
{
    public static class ShaftArtValidation
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly string Output = Path.GetFullPath("Logs/L2Art");

        public static void UpgradeAndValidate()
        {
            ShaderUtil.allowAsyncCompilation = false;
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output,"validation.json"),"{\"result\":\"RUNNING\"}");
            var scene = EditorSceneManager.OpenScene(Level2ShaftBuilder.ScenePath);
            var camera = Object.FindFirstObjectByType<Camera>();
            var originalRotation = camera.transform.rotation;
            const float requestedLens = 78f;
            var pendulum = Object.FindFirstObjectByType<CablePendulum>();
            var physics = PhysicsSnapshot(pendulum);
            ShaftArtBuilder.Apply(scene);
            Require(physics == PhysicsSnapshot(pendulum), "Art upgrade changed analytical collision/pendulum parameters.");
            var colliderCount = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Length;
            var bodiesCount = Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Length;
            Require(colliderCount==5 && bodiesCount==0,"Legacy platform colliders or scattered parts remain.");
            Require(!scene.GetRootGameObjects().Any(g=>g.name=="Parts"),"Scattered part root remains.");
            var deck=scene.GetRootGameObjects().Single(g=>g.name=="Platform").GetComponentsInChildren<BoxCollider>()
                .Single(c=>c.name=="Small cantilever deck");
            Require(Vector3.Distance(deck.size,new Vector3(3.2f,.4f,8f))<.001f,"Cantilever deck footprint is not 3.2 x 8 metres.");
            Require(camera.transform.position.x == 0f, "Camera is not on the shaft centre plane.");
            Require(Quaternion.Angle(originalRotation, camera.transform.rotation) < .001f, "Camera direction changed.");
            Require(camera.fieldOfView == requestedLens, "Camera has not switched to the requested 78 degree lens.");
            var centre = camera.WorldToViewportPoint(new Vector3(0f,9f,0f));
            Require(Mathf.Abs(centre.x-.5f) < .0001f && centre.z > 0, "Shaft axis is not horizontally centred.");
            CheckSockets(pendulum);
            var art=scene.GetRootGameObjects().Single(g=>g.name=="L2 · Industrial Shaft").transform;
            Require(art.Find("Windows").childCount==40,"Expected 40 evenly spaced multi-level portholes.");
            Require(art.Find("DecorativeCables").childCount==11,"Unexpected cable count after view pruning.");
            Require(art.Find("UtilityPipes").childCount==10,"Unexpected pipe count after view pruning.");
            Require(art.Find("FixedCircuits").childCount==3,"Expected three already-connected power cables.");
            Require(Object.FindObjectsByType<ShaftSocket>(FindObjectsSortMode.None).Length==2,"Scenery introduced a new gameplay socket.");
            var visibleDressing=art.Find("DecorativeCables").GetComponentsInChildren<Renderer>()
                .Concat(art.Find("UtilityPipes").GetComponentsInChildren<Renderer>())
                .Count(r=>GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera),r.bounds));
            Require(visibleDressing==21,"Out-of-view cable/pipe dressing was retained.");
            var ceiling=scene.GetRootGameObjects().Single(g=>g.name=="Shaft").transform.Find("Ceiling");
            Require(ceiling.position.y>110f,"Shaft ceiling has not been raised.");
            for(var i=0;i<48;i++)
            {
                var a=i*2*Mathf.PI/48;
                var p=camera.WorldToViewportPoint(new Vector3(19.5f*Mathf.Sin(a),112f,19.5f*Mathf.Cos(a)));
                Require(p.z<=0 || p.y>1f,"Ceiling enters the original camera frustum.");
            }
            CheckImportedAxes();
            var count = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Length;
            // Reapply to prove rebuilds replace the art and reference arrays.
            ShaftArtBuilder.Apply(scene);
            art=scene.GetRootGameObjects().Single(g=>g.name=="L2 · Industrial Shaft").transform;
            Require(count == Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Length, "Art reapplication duplicates renderers.");
            Require(physics == PhysicsSnapshot(pendulum), "Reapplying art changed gameplay.");
            CheckGravityCables(camera,pendulum);
            ValidateReferences();
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            var lights = Object.FindFirstObjectByType<ShaftLights>();
            typeof(ShaftLights).GetMethod("Awake",Private).Invoke(lights,null);
            lights.ResetLights();
            CheckLightEmission(lights, false);
            foreach (var s in pendulum.Sockets) s.SetState(ShaftSocket.State.Idle);
            pendulum.Sockets[0].SetState(ShaftSocket.State.Target);
            typeof(ShaftSocket).GetMethod("RefreshAt",Private).Invoke(pendulum.Sockets[0],new object[]{.1f});
            Capture(camera,"01-emergency");
            var gravityCables=Object.FindFirstObjectByType<ShaftGravityCables>();
            for(var i=0;i<120;i++) gravityCables.Advance(new Vector3(.5f,-.8660254f,0f),1f/60f);
            Capture(camera,"07-gravity-right");
            gravityCables.ResetCables();
            for(var i=0;i<120;i++) gravityCables.Advance(new Vector3(-.5f,-.8660254f,0f),1f/60f);
            Capture(camera,"08-gravity-left");
            gravityCables.ResetCables();
            var lamp=new SerializedObject(pendulum.Sockets[0]).FindProperty("statusLamp").objectReferenceValue as Light;
            Require(lamp!=null && lamp.color.r>.9f && lamp.color.g<.08f && lamp.intensity>3f,"Caution pulse is not visibly red.");
            typeof(ShaftSocket).GetMethod("RefreshAt",Private).Invoke(pendulum.Sockets[0],new object[]{.6f});
            Require(lamp.intensity<.2f,"Caution beacon has no dark pulse interval.");
            Capture(camera,"01b-beacon-off");
            typeof(ShaftSocket).GetMethod("RefreshAt",Private).Invoke(pendulum.Sockets[0],new object[]{.1f});
            typeof(ShaftLights).GetMethod("Apply",Private).Invoke(lights,new object[]{1.2f});
            Capture(camera,"02-power-cascade");
            typeof(ShaftLights).GetMethod("Apply",Private).Invoke(lights,new object[]{10f});
            CheckLightEmission(lights, true);
            foreach (var s in pendulum.Sockets) s.SetState(ShaftSocket.State.Locked);
            Capture(camera,"03-powered");
            var position = camera.transform.position;
            camera.transform.position = new Vector3(-1.9f,9.6f,-2.8f);
            camera.transform.LookAt(new Vector3(0f,9.1f,0f));
            Capture(camera,"04-plug-detail");
            var target = pendulum.Sockets[0].transform;
            camera.transform.position = target.position + new Vector3(-2.5f,1f,-5f);
            camera.transform.LookAt(target.position + Vector3.up*.25f);
            Capture(camera,"05-socket-detail");
            var window=art.Find("Windows").Cast<Transform>().First(t=>Mathf.Abs(t.position.y-29.5f)<.1f && Mathf.Abs(t.eulerAngles.y-45f)<.1f);
            camera.transform.position=window.TransformPoint(new Vector3(0f,0f,15.8f));
            camera.transform.LookAt(window.TransformPoint(new Vector3(0f,0f,21f)));
            Capture(camera,"06-porthole-detail");
            camera.transform.SetPositionAndRotation(position,originalRotation);
            lights.ResetLights();
            // Screenshot lighting and detail cameras are never saved.
            EditorSceneManager.OpenScene(Level2ShaftBuilder.ScenePath);
            var renderers=Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r=>r.enabled).ToArray();
            var report = new {
                result="PASS", cameraPosition=position.ToString(),cameraRotation=originalRotation.eulerAngles.ToString(),
                cameraFov=requestedLens,colliderCount,bodiesCount,
                activeRenderers=renderers.Length, visibleDressing, uniqueMeshes=renderers.Select(r=>r.GetComponent<MeshFilter>()?.sharedMesh).Distinct().Count(),
                triangles=renderers.Sum(r=> {var m=r.GetComponent<MeshFilter>()?.sharedMesh; return m==null ? 0L : Enumerable.Range(0,m.subMeshCount).Sum(i=>(long)m.GetIndexCount(i)/3);}),
                checks=new[]{"Unity C# compilation","FBX axis/unit conversion","unchanged live pendulum/capture parameters", "camera position only", "centred shaft projection", "socket capture/reject directions", "idempotent upgrade", "no missing meshes/materials/scripts", "20 ordered light tiers", "40 enlarged portholes across five levels", "ceiling outside camera frustum", "red warning pulse and dark interval", "pruned dressing visible in camera", "small 3.2 x 8m platform and no scattered rigidbodies", "three fixed circuits and only two gameplay sockets", "foreground gravity direction / length / pause / reset / frame-rate checks", "URP emergency/powered/tilted renders"}
            };
            File.WriteAllText(Path.Combine(Output,"validation.json"),JsonConvert.SerializeObject(report,Formatting.Indented));
            Debug.Log("[L2 P1-1] VALIDATION PASS\n" + JsonConvert.SerializeObject(report));
        }

        private static void CheckGravityCables(Camera camera,CablePendulum pendulum)
        {
            var cables=Object.FindFirstObjectByType<ShaftGravityCables>();
            Require(cables!=null && cables.Count==4,"Missing foreground gravity witnesses.");
            Require(new SerializedObject(cables).FindProperty("pendulum").objectReferenceValue==pendulum,"Gravity witnesses read another source.");
            Require(new SerializedObject(Object.FindFirstObjectByType<ShaftLevel>()).FindProperty("gravityCables").objectReferenceValue==cables,"Level reset is not wired to gravity witnesses.");
            foreach(var direction in new[]{new Vector3(.5f,-.8660254f,0f),new Vector3(-.5f,-.8660254f,0f),
                new Vector3(0f,-.8660254f,.5f),new Vector3(0f,-.8660254f,-.5f)})
            {
                Vector3 reference=Vector3.zero;
                foreach(var fps in new[]{30,60,144})
                {
                    cables.ResetCables();
                    for(var frame=0;frame<fps*3;frame++) cables.Advance(direction,1f/fps);
                    for(var i=0;i<cables.Count;i++)
                    {
                        var d=cables.EndPosition(i)-cables.AnchorPosition(i);
                        Require(Vector3.Angle(d,direction)<1.5f,"Foreground lead does not follow gravity direction.");
                        var line=cables.GetComponentsInChildren<LineRenderer>()[i];
                        var length=0f;
                        for(var j=1;j<line.positionCount;j++) length+=Vector3.Distance(line.GetPosition(j-1),line.GetPosition(j));
                        Require(Mathf.Abs(length-cables.Length(i))<.002f,"Gravity cable stretches.");
                    }
                    if(reference!=Vector3.zero) Require(Vector3.Distance(reference,cables.EndPosition(0))<.01f,"Gravity response depends on frame rate.");
                    reference=cables.EndPosition(0);
                    var paused=cables.EndPosition(0);
                    cables.Advance(-direction,0f);
                    Require(cables.EndPosition(0)==paused,"Gravity cables move while paused.");
                }
            }
            for(var i=0;i<180;i++) cables.Advance(Vector3.down,1f/60f);
            for(var i=0;i<cables.Count;i++) Require(Vector3.Angle(cables.EndPosition(i)-cables.AnchorPosition(i),Vector3.down)<.5f,"Gravity lead fails to settle at neutral.");
            cables.ResetCables();
            for(var i=0;i<cables.Count;i++)
            {
                Require(Vector3.Distance(cables.EndPosition(i),cables.AnchorPosition(i)+Vector3.down*cables.Length(i))<.001f,"Gravity reset is not vertical.");
                var point=camera.WorldToViewportPoint(cables.EndPosition(i));
                Require(point.z>0 && point.x>0 && point.x<1 && point.y>0 && point.y<1,"Gravity indicator is outside the gameplay frame.");
            }
        }

        private static string PhysicsSnapshot(CablePendulum p) => JsonConvert.SerializeObject(new {
            p.CableLength,p.WallRadius,p.PlugRadius,p.TargetPeriod,anchor=p.AnchorPosition.ToString("F6"),
            sockets=p.Sockets.Select(s=>new {position=s.transform.position.ToString("F6"),rotation=s.transform.rotation.ToString("F6"),
                s.CaptureRadius,s.SpeedLimit,s.RequireDirection,offset=Value(s,"captureOffset"),angle=Value(s,"maxAngle"),housing=Value(s,"housingSize"),depth=Value(s,"dockDepth")}),
            pipes=p.Pipes.Select(pipe=>new {a=pipe.A.ToString("F6"),b=pipe.B.ToString("F6"),pipe.Radius,pipe.Bounce})
        });
        private static string Value(Object component,string field) => new SerializedObject(component).FindProperty(field).propertyType switch {
            SerializedPropertyType.Vector3 => new SerializedObject(component).FindProperty(field).vector3Value.ToString("F6"),
            _ => new SerializedObject(component).FindProperty(field).floatValue.ToString("R",System.Globalization.CultureInfo.InvariantCulture)
        };
        private static void CheckSockets(CablePendulum p)
        {
            var front=p.Sockets[0]; var side=p.Sockets[1];
            Require(front.Judge(front.CaptureCenter,Vector3.zero)==ShaftSocket.Verdict.Captured,"Front socket rejects an apex capture.");
            Require(front.Judge(front.CaptureCenter,Vector3.forward*(front.SpeedLimit+1))==ShaftSocket.Verdict.TooFast,"Front socket speed rejection failed.");
            Require(side.Judge(side.CaptureCenter,side.InsertDirection*5)==ShaftSocket.Verdict.Captured,"Tangential side capture failed.");
            Require(side.Judge(side.CaptureCenter,-side.InsertDirection*5)==ShaftSocket.Verdict.WrongAngle,"Side socket accepts the wrong direction.");
        }
        private static void CheckImportedAxes()
        {
            var kit=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prototypes/Level2Shaft/Meshes/SM_ShaftKit.fbx");
            var filters=kit.GetComponentsInChildren<MeshFilter>();
            var panel=filters.Single(f=>f.sharedMesh.name=="SM_Shaft_PressurePanel").sharedMesh.bounds;
            Require(panel.center.z>19f && Mathf.Abs(panel.center.y)<.01f && panel.size.y>6.8f && panel.size.y<6.9f,"FBX pressure panel axis/scale mismatch.");
            var plug=filters.Single(f=>f.sharedMesh.name=="SM_Shaft_IndustrialPlug").sharedMesh.bounds;
            Require(plug.min.y<-.9f && plug.max.y>.8f && plug.size.x<1.1f,"FBX plug axis/scale mismatch.");
        }
        private static void ValidateReferences()
        {
            foreach(var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
                Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go)==0,"Missing script on "+go.name);
            foreach(var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r=>r.enabled))
            {
                Require(renderer.GetComponent<MeshFilter>()?.sharedMesh!=null,"Missing mesh: "+renderer.name);
                Require(renderer.sharedMaterials.All(m=>m!=null),"Missing material: "+renderer.name);
            }
            var rings=new SerializedObject(Object.FindFirstObjectByType<ShaftLights>()).FindProperty("rings");
            Require(rings.arraySize==20,"Expected twenty light tiers.");
            var last=float.NegativeInfinity;
            for(var i=0;i<rings.arraySize;i++)
            {
                var ring=(Renderer)rings.GetArrayElementAtIndex(i).objectReferenceValue;
                Require(ring!=null && ring.enabled && ring.transform.position.y>last,"Invalid light order/reference.");
                last=ring.transform.position.y;
            }
        }
        private static void Capture(Camera camera,string name)
        {
            camera.GetUniversalAdditionalCameraData().renderPostProcessing=true;
            var rt=RenderTexture.GetTemporary(1600,900,24,RenderTextureFormat.ARGB32);
            var texture=new Texture2D(1600,900,TextureFormat.RGB24,false);
            var previous=RenderTexture.active;
            camera.targetTexture=rt;
            // A synchronous batch import can still defer a shader variant until
            // its first draw. Warm it before retaining the validation image.
            camera.Render();
            camera.Render();
            RenderTexture.active=rt;
            texture.ReadPixels(new Rect(0,0,1600,900),0,0);
            texture.Apply();
            File.WriteAllBytes(Path.Combine(Output,name+".png"),texture.EncodeToPNG());
            camera.targetTexture=null;
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(texture);
        }
        private static void CheckLightEmission(ShaftLights lights,bool powered)
        {
            var array=new SerializedObject(lights).FindProperty("rings");
            var block=new MaterialPropertyBlock();
            for(var i=0;i<array.arraySize;i++)
            {
                var renderer=(Renderer)array.GetArrayElementAtIndex(i).objectReferenceValue;
                renderer.GetPropertyBlock(block);
                var emission=block.GetColor("_EmissionColor").maxColorComponent;
                Require(powered ? emission>3f : emission==0f,"Light emission does not follow power/reset state.");
            }
        }
        private static void Require(bool passed,string message)
        {
            if(!passed) throw new InvalidOperationException("[L2 P1-1] "+message);
        }
    }
}
