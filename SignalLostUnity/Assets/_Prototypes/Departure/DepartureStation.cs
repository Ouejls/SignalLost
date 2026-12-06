using System.Collections.Generic;
using SignalLost.Core.Audio;
using UnityEngine;
using UnityEngine.InputSystem;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.PhoneTerminal;

namespace SignalLost.Prototypes.Departure
{
    public abstract class DepartureStation : MonoBehaviour
    {
        protected ShaftTilt tilt;
        protected ArmInputRouter arm;
        protected Camera view;
        protected Vector2 hand, lean;
        protected bool grip, pressed, released;
        protected float turn, age, elapsed;
        protected string title, hint, readings;
        protected Transform claw;
        private float lastRoll, phoneAt, messageUntil;
        private string message, sent;
        private bool previousGrip;
        private bool waitingForTilt, continueRequested;
        private string nextScene, continueLabel;
        private Font font;
        private GUIStyle markerStyle;
        protected readonly Color metal = new(.29f,.42f,.48f), amber = new(1f,.46f,.10f), aqua = new(.2f,.95f,.85f);
        public Material surface;
        protected abstract void Setup();
        protected abstract void Tick(float dt);
        protected abstract void SkipStep();
        protected abstract string PhoneValue { get; }
        protected virtual bool ShowOverride => false;
        protected virtual bool UsesArm => true;
        protected virtual void ClearHold() {}
        protected void Report(string text, string vibration = "tick", StationCue cue = StationCue.Grip)
        {
            message = text;
            messageUntil = Time.time + 2;
            Terminal.Vibrate(vibration);
            bool important = vibration is "alarm" or "impact" or "confirm";
            StationAudio.Play(cue, important ? .70f : .45f, priority: important ? 2 : 1,
                cooldown: vibration == "warn" ? .40f : .12f);
        }
        protected void Phase(string name,string instruction)
        {
            title = name;
            hint = instruction;
            age = 0;
            ClearHold();
            PhoneScreen();
        }
        protected void Finish(string name, string scene, string action)
        {
            nextScene = Application.CanStreamedLevelBeLoaded(scene) ? scene : gameObject.scene.name;
            continueLabel = nextScene == scene ? action : "再玩本关";
            Phase(name, $"手机点「{continueLabel}」，或在电脑按 Enter。");
        }
        private void PhoneScreen()
        {
            if (!Terminal.IsOnline || title == null) return;
            var widgets = new List<Widget>{Widget.Text("status","任务",title,span:4), Widget.Text("value","读数",PhoneValue,span:4)};
            if (nextScene != null)
                widgets.Add(Widget.Button("continue", continueLabel, span: 4));
            else if (ShowOverride)
                widgets.Add(new Widget { Id = "override", Type = "button", Label = "按住 2 秒 · 覆盖安全规程", Hold = 2000, Span = 4 });
            else
                widgets.Add(Widget.Button("calibrate", "姿态回正", span: 4));
            Terminal.Screen(new ScreenData { Id=GetType().Name, Theme=Theme.Normal, Widgets=widgets });
        }
        protected virtual void OnEnable()
        {
            Terminal.Connected += PhoneConnected;
            Terminal.LifecycleChanged += PhoneBackground;
            Terminal.InputReceived += PhoneInput;
        }
        protected virtual void OnDisable()
        {
            Terminal.Connected -= PhoneConnected;
            Terminal.LifecycleChanged -= PhoneBackground;
            Terminal.InputReceived -= PhoneInput;
        }
        private void PhoneConnected()
        {
            if (tilt) tilt.Calibrate();
            PhoneScreen();
        }
        private void PhoneBackground(bool background)
        {
            if (tilt && !background) tilt.Calibrate();
        }
        private void PhoneInput(InputData input)
        {
            if (!input.IsPress) return;
            if (input.Widget == "calibrate" && tilt) tilt.Calibrate();
            if (input.Widget == "continue" && nextScene != null) continueRequested = true;
        }
        protected virtual void Start()
        {
            view = Camera.main;
            tilt = GetComponent<ShaftTilt>();
            arm = GetComponent<ArmInputRouter>();
            if (DepartureSession.KeyboardMode) arm.SelectSource(ArmInputRouter.InputSource.KeyboardMouse);
            font = Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","Arial"},22);
            claw = Piece("机械爪",PrimitiveType.Sphere,Vector3.zero,new Vector3(.22f,.22f,.12f),aqua);
            Setup();
        }
        protected Transform Piece(string name,PrimitiveType shape,Vector3 pos,Vector3 size,Color color,Transform parent=null)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name=name;
            go.transform.SetParent(parent ? parent : transform,false);
            go.transform.localPosition=pos;
            go.transform.localScale=size;
            var render=go.GetComponent<Renderer>();
            render.sharedMaterial=surface;
            Tint(go.transform,color);
            return go.transform;
        }
        protected static void Tint(Transform obj, Color color)
        {
            var props=new MaterialPropertyBlock();
            props.SetColor("_BaseColor",color);
            props.SetColor("_Color",color);
            obj.GetComponent<Renderer>().SetPropertyBlock(props);
        }
        protected static bool Near(Vector2 a,Vector2 b,float radius=.52f) => (a-b).sqrMagnitude < radius*radius;
        protected void Update()
        {
            var k=Keyboard.current;
            if(k!=null && k.rKey.wasPressedThisFrame)
            {
                DepartureSession.Load(gameObject.scene.name);
                return;
            }
            if (nextScene != null)
            {
                claw.gameObject.SetActive(false);
                if (continueRequested || k?.enterKey.wasPressedThisFrame == true)
                {
                    continueRequested = false;
                    DepartureSession.Load(nextScene);
                }
                return;
            }
            if(k!=null && k.tabKey.wasPressedThisFrame)
            {
                DepartureSession.KeyboardMode = !DepartureSession.KeyboardMode;
                arm.SelectSource(DepartureSession.KeyboardMode ? ArmInputRouter.InputSource.KeyboardMouse : ArmInputRouter.InputSource.Hand);
                arm.RequireRelease();
                ClearHold();
            }
            if (k?.cKey.wasPressedThisFrame == true) tilt.Calibrate();
            bool hasTilt = DepartureSession.KeyboardMode || tilt.ActiveSource == ShaftTilt.Source.Autopilot ||
                tilt.ActiveSource == ShaftTilt.Source.Keyboard ||
                (Terminal.IsOnline && !Terminal.Instance.PhoneInBackground && tilt.ActiveSource == ShaftTilt.Source.Phone && tilt.PhoneCalibrated);
            if (!hasTilt)
            {
                if (!waitingForTilt) { ClearHold(); arm.RequireRelease(); }
                waitingForTilt = true;
                previousGrip = false;
                claw.gameObject.SetActive(false);
                return;
            }
            waitingForTilt = false;
            lean = DepartureSession.KeyboardMode && tilt.ActiveSource == ShaftTilt.Source.Phone
                ? Vector2.zero : tilt.Deflection / tilt.MaxDeflection;
            hand=view.ViewportToWorldPoint(new Vector3(arm.Position.x,1-arm.Position.y,10));
            grip=arm.Ready && arm.Tracking && arm.Grabbing;
            pressed=grip && !previousGrip;
            released=!grip && previousGrip;
            turn=grip && previousGrip ? Mathf.DeltaAngle(lastRoll,arm.RollDegrees) : 0;
            lastRoll=arm.RollDegrees;
            previousGrip=grip;
            float dt=Mathf.Min(.05f,Time.deltaTime);
            age+=dt;
            elapsed+=dt;
            if(age>=60 && k?.f8Key.wasPressedThisFrame==true) { SkipStep(); age=0; }
            Tick(dt);
            claw.position=new Vector3(hand.x,hand.y,-3f);
            claw.gameObject.SetActive(UsesArm && arm.Ready && arm.Tracking);
            if(Time.time>=phoneAt && Terminal.IsOnline)
            {
                phoneAt=Time.time+.2f;
                if(sent!=PhoneValue) { sent=PhoneValue; Terminal.Set("value",sent); }
            }
        }
        protected static Vector2 Disturbance(float time,float strength) =>
            new Vector2(Mathf.Sin(time*1.15f),Mathf.Sin(time*.79f+.6f))*strength;
        protected virtual void Instruments() {}
        protected void Mark(Vector2 world,string text,int size=19)
        {
            Vector3 p=view.WorldToScreenPoint(world);
            Caption(new Vector2(p.x, Screen.height - p.y), text, size, Color.white);
        }
        protected void Caption(Vector2 center, string text, int size, Color color)
        {
            markerStyle ??= new GUIStyle(GUI.skin.label) {font=font, alignment=TextAnchor.MiddleCenter};
            markerStyle.fontSize = size;
            markerStyle.normal.textColor = color;
            GUI.Label(new Rect(center.x-80, center.y-16, 160, 32), text, markerStyle);
        }
        protected void Stability(Vector2 error)
        {
            Vector2 center=new(Screen.width*.5f,Screen.height*.71f);
            float scale=Screen.height*.15f;
            Color feedback = error.magnitude <= .33f ? aqua : amber;
            Ring(center,scale*.33f,feedback);
            Vector2 dot=center+new Vector2(error.x,-error.y)*scale;
            Line(dot-Vector2.right*5,dot+Vector2.right*5,Color.white,2);
            Line(dot-Vector2.up*5,dot+Vector2.up*5,Color.white,2);
            if (age >= 30f && error.magnitude > .33f)
            {
                Vector2 direction = (center - dot).normalized;
                Vector2 end = dot + direction * Mathf.Min(26f, (center-dot).magnitude);
                Vector2 side = new(-direction.y, direction.x);
                Line(dot, end, amber);
                Line(end, end-direction*6f+side*4f, amber);
                Line(end, end-direction*6f-side*4f, amber);
            }
        }
        protected static void Line(Vector2 a,Vector2 b,Color color,float width=2)
        {
            var matrix=GUI.matrix;
            var old=GUI.color;
            GUI.color=color;
            Vector2 delta=b-a;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg,a);
            GUI.DrawTexture(new Rect(a.x,a.y-width*.5f,delta.magnitude,width),Texture2D.whiteTexture);
            GUI.matrix=matrix;
            GUI.color=old;
        }
        protected static void Ring(Vector2 center,float radius,Color color)
        {
            Vector2 previous=center+Vector2.right*radius;
            for(int i=1;i<=32;i++)
            {
                float t=i*Mathf.PI/16;
                Vector2 point=center+new Vector2(Mathf.Cos(t),Mathf.Sin(t))*radius;
                Line(previous,point,color);
                previous=point;
            }
        }
        private void OnGUI()
        {
            if(!view) return;
            GUI.skin.label.font=font;
            GUI.skin.label.fontSize=Mathf.Clamp(Screen.height/39,15,28);
            GUILayout.BeginArea(new Rect(20,12,Screen.width-40,Screen.height*.32f));
            GUILayout.Label(title);
            string prompt = Time.time < messageUntil ? message : hint;
            if (waitingForTilt)
                prompt = Terminal.IsOnline ? "将手机横握，保持不动以校准。回到 App 后继续。" : "按 F1 查看手机连接信息，或按 Tab 使用键鼠。";
            else if (nextScene == null && UsesArm && !arm.Ready)
                prompt += "　张开右手面对摄像头，保持不动以校准。";
            GUILayout.Label(prompt);
            GUILayout.Label(readings);
            GUILayout.EndArea();
            Instruments();
            string controls = DepartureSession.KeyboardMode ? "键鼠　方向键倾斜　左键抓取　E / Q 拧转" : "手机横握控制倾斜　右手抓取 / 拧转　C 回正";
            GUI.Label(new Rect(20,Screen.height-45,Screen.width-40,44),controls + "　Tab 切换　R 重置　F1 连接"+(age>=60 && nextScene==null?"　F8 跳步":""));
        }
        private void OnDestroy() { if (font) Destroy(font); }
    }
}
