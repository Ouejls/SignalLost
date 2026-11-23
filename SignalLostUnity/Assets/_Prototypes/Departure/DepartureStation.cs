using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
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
        protected float turn, age;
        protected string title, hint, readings;
        protected Transform claw;
        private float lastRoll, phoneAt, messageUntil;
        private string message, sent;
        private bool previousGrip;
        private Font font;
        protected readonly Color metal = new(.29f,.42f,.48f), amber = new(1f,.46f,.10f), aqua = new(.2f,.95f,.85f);
        public Material surface;
        protected abstract void Setup();
        protected abstract void Tick(float dt);
        protected abstract void SkipStep();
        protected abstract string PhoneValue { get; }
        protected virtual bool ShowOverride => false;
        protected virtual void ClearHold() {}
        protected void Report(string text,string vibration = "tick")
        {
            message = text;
            messageUntil = Time.time + 2;
            Terminal.Vibrate(vibration);
            GetComponent<ShaftSounds>().Clack(.6f);
        }
        protected void Phase(string name,string instruction)
        {
            title = name;
            hint = instruction;
            age = 0;
            ClearHold();
            PhoneScreen();
        }
        private void PhoneScreen()
        {
            if (!Terminal.IsOnline) return;
            var widgets = new List<Widget>{Widget.Text("status","任务",title,span:4), Widget.Text("value","读数",PhoneValue,span:4)};
            if (ShowOverride) widgets.Add(Widget.Button("override","按住 2 秒 · 覆盖安全规程",span:4));
            Terminal.Screen(new ScreenData { Id=GetType().Name, Theme=Theme.Normal, Widgets=widgets });
        }
        protected virtual void OnEnable() { Terminal.Connected += PhoneScreen; }
        protected virtual void OnDisable() { Terminal.Connected -= PhoneScreen; }
        protected virtual void Start()
        {
            view = Camera.main;
            tilt = GetComponent<ShaftTilt>();
            arm = GetComponent<ArmInputRouter>();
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
                Terminal.Instance?.KeepForNextScene();
                SceneManager.LoadScene(gameObject.scene.name);
                return;
            }
            if(k!=null && k.tabKey.wasPressedThisFrame)
                arm.SelectSource(arm.Source==ArmInputRouter.InputSource.Hand ? ArmInputRouter.InputSource.KeyboardMouse : ArmInputRouter.InputSource.Hand);
            lean=tilt.Deflection / tilt.MaxDeflection;
            hand=view.ViewportToWorldPoint(new Vector3(arm.Position.x,1-arm.Position.y,10));
            grip=arm.Ready && arm.Tracking && arm.Grabbing;
            pressed=grip && !previousGrip;
            released=!grip && previousGrip;
            turn=grip && previousGrip ? Mathf.DeltaAngle(lastRoll,arm.RollDegrees) : 0;
            lastRoll=arm.RollDegrees;
            previousGrip=grip;
            float dt=Mathf.Min(.05f,Time.deltaTime);
            age+=dt;
            if(age>=60 && k?.f8Key.wasPressedThisFrame==true) { SkipStep(); age=0; }
            Tick(dt);
            claw.position=new Vector3(hand.x,hand.y,-3f);
            claw.gameObject.SetActive(arm.Ready && arm.Tracking);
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
            GUI.Label(new Rect(p.x-60,Screen.height-p.y-16,120,40),text,new GUIStyle(GUI.skin.label){font=font,fontSize=size,alignment=TextAnchor.MiddleCenter});
        }
        protected void Stability(Vector2 error)
        {
            Vector2 center=new(Screen.width*.5f,Screen.height*.71f);
            float scale=Screen.height*.15f;
            Ring(center,scale*.33f,aqua);
            Vector2 dot=center+new Vector2(error.x,-error.y)*scale;
            Line(dot-Vector2.right*5,dot+Vector2.right*5,Color.white,2);
            Line(dot-Vector2.up*5,dot+Vector2.up*5,Color.white,2);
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
            GUILayout.Label(Time.time<messageUntil ? message : hint);
            GUILayout.Label(readings);
            GUILayout.EndArea();
            Instruments();
            GUI.Label(new Rect(20,Screen.height-45,Screen.width-40,44),"Tab 手势 / 键鼠　方向键倾斜　左键抓取　E / Q 拧转　R 重置　F1 连接"+(age>=60?"　F8 跳步":""));
        }
    }
}
