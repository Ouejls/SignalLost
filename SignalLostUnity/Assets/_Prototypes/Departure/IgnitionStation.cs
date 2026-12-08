using SignalLost.Core.Audio;
using UnityEngine;

namespace SignalLost.Prototypes.Departure
{
    public sealed class IgnitionStation : DepartureStation
    {
        readonly FuelHose hose=new();
        Transform plug, cable, socket, debris, earth;
        readonly Transform[] gates=new Transform[3];
        readonly Transform[] gateRails=new Transform[3], lamps=new Transform[3];
        Transform console;
        float impactAt=-10f;
        int stage, locked, obstacle;
        readonly float[] arrivals={8,16,24,32};
        float pull, twist, lastY, escape, beat;
        bool caught, alerted;
        Vector2 startHand,error,aim,velocity,window;
        readonly Vector3[] trail=new Vector3[36];
        int samples;
        float nextTrace;
        bool releaseWindow;
        Vector2 Gate => new((locked-1)*2f,.7f-pull);
        protected override string PhoneValue => $"信号 {Mathf.CeilToInt((1-escape)*5)}/5";
        protected override bool UsesArm => stage < 2;
        protected override void Setup()
        {
            plug=Piece("软管接头",PrimitiveType.Capsule,hose.Position,Vector3.one*.24f,amber);
            cable=Piece("燃料主管",PrimitiveType.Cylinder,hose.Position,Vector3.one,metal);
            socket=Piece("捕获接口",PrimitiveType.Cube,FuelHose.Socket,new Vector3(.68f,.65f,.4f),aqua);
            console=Piece("点火控制台",PrimitiveType.Cube,new Vector3(0,0,1),new Vector3(6.4f,2.8f,.4f),metal*.55f);
            console.gameObject.SetActive(false);
            for(int i=0;i<3;i++)
            {
                gates[i]=Piece("点火闸 "+(i+1),PrimitiveType.Cube,new Vector3((i-1)*2,.7f,0),new Vector3(.85f,.26f,.42f),metal);
                gates[i].gameObject.SetActive(false);
                gateRails[i]=Piece("导槽",PrimitiveType.Cube,new Vector3((i-1)*2,.1f,.4f),new Vector3(.15f,1.65f,.16f),metal);
                lamps[i]=Piece("锁定灯",PrimitiveType.Sphere,new Vector3((i-1)*2,1.02f,.3f),Vector3.one*.2f,metal);
                gateRails[i].gameObject.SetActive(false);
                lamps[i].gameObject.SetActive(false);
            }
            debris=Piece("碎片",PrimitiveType.Cube,Vector3.zero,Vector3.one*.4f,metal);
            debris.gameObject.SetActive(false);
            earth=Piece("后视地球",PrimitiveType.Sphere,new Vector3(-4,-2.4f,.5f),Vector3.one,aqua);
            earth.gameObject.SetActive(false);
            Phase("06　接通燃料线","抓住左侧接头，左右倾斜泵大摆幅，向右摆起时松手。");
        }
        protected override void Tick(float dt)
        {
            if(stage==0)
            {
                if (pressed && hose.Current == FuelHose.State.Waiting && Near(hand, hose.Position, .75f))
                {
                    hose.Grab();
                    startHand = hand;
                    StationAudio.Play(StationCue.Grip, .46f, -.40f);
                }
                if(hose.Current == FuelHose.State.Swinging && !grip)
                {
                    if (released && arm.Tracking) { hose.Throw(); StationAudio.Play(StationCue.Release, .36f); }
                    else hose.Reset();
                }
                var result = hose.Advance(dt,lean,hand-startHand);
                if (hose.Current is FuelHose.State.Flying or FuelHose.State.Swinging)
                    StationAudio.Drive(StationCue.CableAir, .5f * Mathf.Clamp01(hose.Velocity.magnitude / 9f),
                        .83f + Mathf.Clamp01(hose.Velocity.magnitude / 15f), Mathf.Clamp(hose.Position.x * .22f, -.7f, .7f));
                releaseWindow = hose.CanRelease();
                if (result == FuelHose.ThrowResult.TooFast || result == FuelHose.ThrowResult.Missed)
                {
                    samples = 0;
                    Report(result == FuelHose.ThrowResult.TooFast ? "接头撞开了。重新抓住，减小摆幅再抛。" : "接头已收回。重新抓住，朝右摆到绿色提示时松手。", "warn", result == FuelHose.ThrowResult.TooFast ? StationCue.Knockback : StationCue.Release);
                }
                hint = hose.Current switch
                {
                    FuelHose.State.Waiting => "把机械爪移到左侧接头，握住它。",
                    FuelHose.State.Flying => "接头飞行中，可轻倾手机修正轨迹。",
                    _ when releaseWindow => "现在张手，保持手机倾斜。",
                    _ => "保持抓取，左右交替倾斜，把接头荡向右侧接口。"
                };
                if(age>=nextTrace)
                {
                    trail[samples++%trail.Length]=hose.Position;
                    nextTrace=age+.045f;
                }
                plug.position=hose.Position;
                Vector3 delta=hose.Position-hose.Anchor;
                cable.position=hose.Anchor+delta*.5f; cable.up=delta.normalized;
                cable.localScale=new Vector3(.07f,delta.magnitude*.5f,.07f);
                readings=$"接头速度 {hose.Velocity.magnitude:F1} m/s　侧向偏移 {hose.Position.z:F1} m";
                if(hose.Current==FuelHose.State.Swinging && age>=30 && age>=beat) { TerminalTick(); beat=age+.9f; }
                if(result==FuelHose.ThrowResult.Connected)
                {
                    stage=1; foreach(var t in new[]{plug,cable,socket}) t.gameObject.SetActive(false);
                    SetConsole(true);
                    Phase("06　点火控制台","反向倾斜稳住圆点，再抓住亮起的闸，下拉到底并顺时针拧 90°。");
                    Report("燃料线接通","confirm", StationCue.Seat);
                }
            }
            else if(stage==1)
            {
                error=lean+Disturbance(age,.42f+locked*.12f);
                hand+=new Vector2(Mathf.Sin(age*19),Mathf.Cos(age*16))*error.magnitude*.28f;
                bool steady=error.magnitude<=.33f;
                if(pressed && steady && Near(hand,Gate,.65f)) { caught=true; lastY=hand.y; }
                if(caught && !steady) Report("偏出稳定区，点火闸脱手","warn", StationCue.Spring);
                if(!grip || !steady) caught=false;
                if(caught)
                {
                    if (pull < 1.2f)
                    {
                        float previous = pull;
                        pull = Mathf.Clamp(pull + lastY - hand.y, 0, 1.2f);
                        if (dt > 0) StationAudio.Drive(StationCue.Hydraulic, .38f * Mathf.Clamp01(Mathf.Abs(pull - previous) / dt), .89f);
                        if (pull >= 1.2f) StationAudio.Play(StationCue.Endstop, .43f);
                    }
                    else
                    {
                        int tooth = Mathf.FloorToInt(twist / 18f);
                        twist += Mathf.Max(0, turn);
                        if (Mathf.FloorToInt(twist / 18f) > tooth) StationAudio.Play(StationCue.Tooth, .30f, cooldown: .06f);
                    }
                    lastY=hand.y;
                }
                else pull=Mathf.MoveTowards(pull,Mathf.Min(pull,.64f),dt*.35f);
                var gate=gates[locked];
                Tint(lamps[locked],steady ? amber : Color.red);
                hint = !steady ? "反向倾斜，把十字移回稳定圈，再抓亮起的闸。" :
                    pull >= 1.2f ? "已拉到底。握住闸柄，顺时针拧到 90°。" : "抓住亮起的闸，沿导槽向下拉到底。";
                gate.position=Gate; gate.rotation=Quaternion.Euler(0,0,-twist); Tint(gate,amber);
                readings=$"已锁定 {locked}/3　行程 {pull/1.2f:P0}　角度 {twist:F0}°";
                if(twist>=90)
                {
                    Tint(gate,aqua); Tint(lamps[locked],aqua);
                    locked++; caught=false; pull=twist=0; Report("点火闸锁定","confirm", StationCue.LargeLatch);
                    if(locked==3)
                    {
                        stage=2; SetConsole(false); impactAt=Time.time;
                        earth.gameObject.SetActive(true);
                        Phase("06　脱离轨道","倾斜控制推力十字，追踪窗口。碎片掠过时暂时避开航线。");
                        Report("主推进器点火","impact", StationCue.Ignite);
                    }
                }
            }
            else if(stage==2)
            {
                StationAudio.Drive(StationCue.Turbine, .45f, .87f + lean.magnitude * .24f);
                velocity=Vector2.Lerp(velocity,lean*1.8f,1-Mathf.Exp(-dt*3));
                aim=Vector2.ClampMagnitude(aim+velocity*dt,3f);
                if(age<60) window=Disturbance(age*.55f,.94f);
                float radius=age>=60 ? 1.25f:.48f;
                Vector2 guidance=aim-window;
                if(Mathf.Max(Mathf.Abs(guidance.x),Mathf.Abs(guidance.y))<=radius)
                    escape=Mathf.Min(1,escape+dt/30);
                bool warning=obstacle<arrivals.Length && arrivals[obstacle]-age<=2;
                debris.gameObject.SetActive(warning);
                if(warning)
                {
                    if(!alerted) { Report("碎片进入轨道窗口","warn", StationCue.Alert); alerted=true; }
                    float remaining=arrivals[obstacle]-age;
                    debris.position=window+Vector2.right*remaining*2;
                    if(remaining<=0)
                    {
                        if(Near(aim,window,.7f))
                        {
                            escape=Mathf.Max(0,escape-.06f);
                            impactAt=Time.time;
                            Report("撞击 · 航线偏移","impact", StationCue.Wall);
                        }
                        else
                        {
                            float side = Mathf.Clamp((window.x - aim.x) / 2f, -.8f, .8f);
                            StationAudio.Play(StationCue.DebrisPass, .52f, side, cooldown: .34f);
                        }
                        obstacle++; alerted=false;
                    }
                }
                earth.localScale=Vector3.one*Mathf.Lerp(1,.22f,escape);
                readings=$"逃逸 {escape:P0}　{PhoneValue}";
                if(escape>=1) FinishRun();
            }
        }
        void TerminalTick() => SignalLost.Prototypes.PhoneTerminal.Terminal.Vibrate("tick");
        void FinishRun()
        {
            escape=1;
            stage=3;
            debris.gameObject.SetActive(false);
            readings="逃逸 100%　任务完成";
            Finish("轨道脱离完成","Level4Docking","从第四关再玩");
            Report("已脱离地球轨道","confirm", StationCue.Transfer);
        }
        void SetConsole(bool visible)
        {
            console.gameObject.SetActive(visible);
            for(int i=0;i<gates.Length;i++)
            {
                gates[i].gameObject.SetActive(visible);
                gateRails[i].gameObject.SetActive(visible);
                lamps[i].gameObject.SetActive(visible);
            }
        }
        protected override void SkipStep()
        {
            if(stage==0)
            {
                foreach(var t in new[]{plug,cable,socket}) t.gameObject.SetActive(false);
                SetConsole(true);
                stage=1;
                Phase("06　点火控制台","稳住控制台，下拉点火闸并拧转。");
            }
            else if(stage==1)
            {
                SetConsole(false);
                earth.gameObject.SetActive(true);
                stage=2;
                Phase("06　脱离轨道","倾斜追踪窗口，避开碎片。");
            }
            else if(stage==2) FinishRun();
        }
        protected override void Instruments()
        {
            if(stage==0)
            {
                Mark(FuelHose.Socket+Vector3.up*.65f,"燃料接口");
                Vector2 radar=new(Screen.width*.84f,Screen.height*.34f);
                float scale=Screen.height*.033f;
                Ring(radar,scale*3,metal);
                Line(radar,radar+new Vector2(lean.x,-lean.y)*scale,amber);
                for(int i=1;i<Mathf.Min(samples,trail.Length);i++)
                {
                    Vector3 a=trail[(samples-i-1)%trail.Length], b=trail[(samples-i)%trail.Length];
                    Line(radar+new Vector2(a.x,-a.z)*scale,radar+new Vector2(b.x,-b.z)*scale,aqua);
                }
                Vector2 port=radar+new Vector2(FuelHose.Socket.x,-FuelHose.Socket.z)*scale;
                Ring(port,4,amber);
                if(hose.Current==FuelHose.State.Swinging && (releaseWindow || hose.Position.y>-.45f))
                {
                    Color color = releaseWindow ? aqua : Color.white;
                    for (int i=1; i<=10; i++)
                    {
                        Vector3 p=view.WorldToScreenPoint(hose.PredictedPosition(i*.05f));
                        Line(new Vector2(p.x-2, Screen.height-p.y),new Vector2(p.x+2, Screen.height-p.y),color,3);
                    }
                    if (releaseWindow) Mark(hose.Position + Vector3.up*.45f,"松手");
                }
            }
            else if(stage==1) Stability(error);
            else if(stage==2)
            {
                float impact=Mathf.Clamp01(1-(Time.time-impactAt)/.35f);
                if(impact>0)
                {
                    var old=GUI.color;
                    GUI.color=new Color(1f,.65f,.3f,impact*.36f);
                    GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
                    GUI.color=old;
                }
                Mark(aim,"+",30);
                float radius=age>=60 ? 1.25f:.48f;
                Vector3 projected=view.WorldToScreenPoint(window);
                Vector2 center=new(projected.x,Screen.height-projected.y);
                float half=radius*Screen.height/(2*view.orthographicSize);
                Vector2 h=Vector2.right*half, v=Vector2.up*half;
                Line(center-h-v,center+h-v,aqua);
                Line(center+h-v,center+h+v,aqua);
                Line(center+h+v,center-h+v,aqua);
                Line(center-h+v,center-h-v,aqua);
                Mark(new Vector2(-4,-3),"后视");
                Vector2 bar=new(Screen.width*.35f,Screen.height*.86f);
                Vector2 barWidth=Vector2.right*(Screen.width*.3f);
                Line(bar,bar+barWidth,metal,6);
                Line(bar,bar+barWidth*escape,aqua,6);
                if(alerted && obstacle < arrivals.Length)
                    Mark(window+Vector2.up*.75f,$"碎片　{Mathf.Max(0f,arrivals[obstacle]-age):F1}s");
                for(int i=0;i<(int)(escape*35);i++)
                {
                    float x=Mathf.Repeat(i*.618f+Time.time*.13f,1)*Screen.width;
                    float y=Mathf.Repeat(i*.783f+Time.time*2,1)*Screen.height;
                    GUI.DrawTexture(new Rect(x,y,6,1),Texture2D.whiteTexture);
                }
            }
            for(int i=0;i<5;i++)
            {
                var bottom=new Vector2(Screen.width-85+i*12,Screen.height-30);
                Line(bottom,bottom-Vector2.up*(6+i*4),i<Mathf.CeilToInt((1-escape)*5)?aqua:metal,6);
            }
        }
    }
}
