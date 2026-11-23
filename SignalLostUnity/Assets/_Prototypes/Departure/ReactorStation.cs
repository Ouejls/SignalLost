using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using SignalLost.Prototypes.PhoneTerminal;

namespace SignalLost.Prototypes.Departure
{
    public sealed class ReactorStation : DepartureStation
    {
        enum Rod { Old, CarryOld, Tray, Empty, CarryNew, Inserted, Fixed }
        [SerializeField] int[] problemSlots = {2,3,6};
        readonly Rod[] rods=new Rod[6];
        readonly float[] cool=new float[6], observed=new float[6];
        readonly bool[] diagnosed=new bool[6];
        readonly Transform[] sockets=new Transform[6];
        readonly Transform[] safetyRods=new Transform[3];
        readonly float[] temperatureHistory=new float[48];
        float nextSample;
        int sampleIndex;
        readonly Vector2 rack=new(-3,0), well=new(3,0), tray=new(0,-2);
        Transform core, carried;
        Transform aperture;
        int slot=-1, service=-1, fixedCount, controls;
        float yaw=150, pitch, angle, hot, roll, hold, pull, lastY, power, stable;
        bool latched, inside, turning, overrideDown, authorized, pulling, balancing, finished;
        Vector2 drive,error;
        protected override bool ShowOverride => fixedCount==3 && !authorized && pitch>70;
        protected override string PhoneValue => ShowOverride
            ? $"按住覆盖按钮　{Mathf.Clamp01(hold/2f):P0}"
            : $"功率 {power:P0}　新棒 {fixedCount}/3";
        protected override void OnEnable()
        {
            base.OnEnable();
            Terminal.InputReceived+=Button; Terminal.LifecycleChanged+=Background; Terminal.Disconnected+=Offline;
        }
        protected override void OnDisable()
        {
            base.OnDisable();
            Terminal.InputReceived-=Button; Terminal.LifecycleChanged-=Background; Terminal.Disconnected-=Offline;
        }
        void Button(InputData d) { if(d.Widget=="override") overrideDown=d.IsPress && ShowOverride; }
        void Background(bool bg) { if(bg) ClearHold(); }
        void Offline(string reason) => ClearHold();
        protected override void ClearHold() { overrideDown=false; hold=0; }
        protected override void Setup()
        {
            core=new GameObject("万向核心").transform;
            core.SetParent(transform,false);
            aperture=new GameObject("检修口").transform;
            aperture.SetParent(transform,false);
            for(int i=0;i<12;i++)
            {
                var rotation=Quaternion.Euler(0,0,i*30f);
                var edge=Piece("屏蔽环",PrimitiveType.Cube,rotation*(Vector3.up*1.7f)+Vector3.back*.45f,
                    new Vector3(.88f,.12f,.34f),i%3==0 ? amber : metal,aperture);
                edge.localRotation=rotation;
            }
            Piece("屏蔽球",PrimitiveType.Sphere,Vector3.zero,Vector3.one*2.5f,metal,core);
            for(int i=0;i<6;i++)
            {
                var dir=Quaternion.Euler(0,-60*i,0)*Quaternion.Euler(i%2==0?30:-30,0,0)*Vector3.back;
                sockets[i]=Piece("插槽 "+(i+1),PrimitiveType.Sphere,dir*1.28f,Vector3.one*.38f,Color.gray,core);
            }
            Piece("新棒架",PrimitiveType.Cube,rack,new Vector3(1,.8f,.5f),aqua);
            Piece("废料井",PrimitiveType.Cylinder,well,new Vector3(1,.4f,1),amber);
            Piece("接料盘",PrimitiveType.Cube,tray,new Vector3(1.6f,.18f,.65f),metal);
            for(int i=0;i<3;i++)
                safetyRods[i]=Piece("控制棒 "+(i+1),PrimitiveType.Capsule,new Vector3((i-1)*.56f,1.15f,-.06f),new Vector3(.15f,.5f,.16f),amber,core);
            carried=Piece("燃料棒",PrimitiveType.Capsule,rack,new Vector3(.19f,.5f,.19f),amber);
            Phase("05　反应堆满载","倾斜转动核心，对准后回正。悬停读数，抓住锁环顺时针拧 90°。");
        }
        bool Fault(int i) => System.Array.IndexOf(problemSlots,i+1)>=0;
        void Aim(float dt)
        {
            if(latched && lean.magnitude<.32f) inside=true;
            if(latched && inside && lean.magnitude>.56f && service<0 && !grip)
            { latched=false; inside=false; angle=0; turning=false; sampleIndex=0; System.Array.Clear(temperatureHistory,0,temperatureHistory.Length); }
            if(latched || service>=0) return;
            drive=Vector2.Lerp(drive,lean,1-Mathf.Exp(-dt*8));
            yaw=Mathf.Clamp(yaw+drive.x*45*dt,-200,200);
            pitch=Mathf.Clamp(pitch+drive.y*45*dt,-48,88);
            int nearest=Mathf.RoundToInt(Mathf.Repeat(yaw-150,360)/60)%6;
            float delta=Mathf.DeltaAngle(yaw-150,nearest*60);
            float latitude=nearest%2==0 ? 30:-30;
            if(lean.magnitude<.56f && Mathf.Abs(delta)<8 && Mathf.Abs(latitude-pitch)<8 && Mathf.Abs(yaw+delta)<=200)
            {
                slot=nearest; yaw+=delta; pitch=latitude; latched=true; inside=false; drive=Vector2.zero;
                Report($"插槽 {slot+1} 对正");
            }
            core.localRotation=Quaternion.Euler(-pitch,0,0)*Quaternion.Euler(0,yaw-150,0);
        }
        protected override void Tick(float dt)
        {
            if(finished)
            {
                if(Keyboard.current?.enterKey.wasPressedThisFrame==true && Application.CanStreamedLevelBeLoaded("Level6Ignition"))
                {
                    Terminal.Instance?.KeepForNextScene();
                    SceneManager.LoadScene("Level6Ignition");
                }
                return;
            }
            if(balancing)
            {
                error=Disturbance(age*(1+power*.35f),.4f+power*.28f)+lean;
                core.localPosition=Vector2.ClampMagnitude(error,1)*.32f;
                if(error.magnitude<.33f) power=Mathf.Min(1,power+dt/12);
                stable=power>=1 && error.magnitude<.33f ? stable+dt : 0;
                readings=$"核心功率 {power:P0}　保持 {stable:F1}/3 秒";
                if(stable>=3) { finished=true; Phase("功率稳定","按 Enter 进入第六关。"); Report("满载稳定","confirm"); }
                return;
            }
            if(fixedCount==3)
            {
                bool before=ShowOverride;
                latched=false; Aim(dt);
                if(before!=ShowOverride) { Phase("05　拔出控制棒","将顶部转向检修口，按住手机覆盖按钮两秒。键鼠按空格。"); }
                if(pitch<70) { pulling=false; ClearHold(); }
                else if(!authorized)
                {
                    bool held=overrideDown || (arm.Source==SignalLost.Core.Arm.ArmInputRouter.InputSource.KeyboardMouse && Keyboard.current?.spaceKey.isPressed==true);
                    hold=held?hold+dt:0;
                    if(hold>=2) { authorized=true; Phase("安全规程已覆盖","抓住亮起的控制棒，沿导槽向下拉。"); Report("授权已确认","warn"); }
                }
                else
                {
                    Vector2 target=new((controls-1)*.8f,.4f-pull);
                    if(pressed && Near(hand,target)) { pulling=true; lastY=hand.y; }
                    if(!grip) pulling=false;
                    if(pulling) { pull=Mathf.Clamp(pull+lastY-hand.y,0,1.3f); lastY=hand.y; }
                    else pull=Mathf.MoveTowards(pull,0,dt*.4f);
                    safetyRods[controls].position=new Vector3(target.x,.4f-pull,-1.65f);
                    if(pull>=1.29f)
                    {
                        safetyRods[controls].gameObject.SetActive(false);
                        controls++; pull=0; pulling=false; Report("控制棒已拔出","warn");
                        Tint(core.GetChild(0),Color.Lerp(metal,Color.red,controls*.22f));
                    }
                    if(controls==3) { balancing=true; Phase("05　稳住功率","反向倾斜，把光点稳定在圆圈内。"); }
                }
                readings=$"顶部俯仰 {pitch:F0}° / 70°　覆盖 {hold:F1}/2 秒　控制棒 {controls}/3";
                return;
            }
            Aim(dt);
            carried.gameObject.SetActive(false);
            if(!latched)
            {
                int nearest=Mathf.RoundToInt(Mathf.Repeat(yaw-150f,360f)/60f)%6;
                float bearing=Mathf.DeltaAngle(yaw-150f,nearest*60f);
                readings=$"软管 {yaw:F0}° / ±200°　最近插槽 {nearest+1}　水平差 {bearing:+0;-0;0}°　俯仰 {pitch:F0}° → {(nearest%2==0?30:-30)}°";
                hint=Mathf.Abs(yaw)>196f ? "软管已绷紧。向相反方向转动核心绕行。" : "左右倾斜选插槽，前后倾斜对准纬度，再回正手机吸附。";
                return;
            }
            int i=slot;
            bool hovering=Near(hand,Vector2.zero,.65f) && arm.Ready && arm.Tracking;
            if(hovering) observed[i]+=dt;
            bool spike=i==2 && Mathf.Repeat(observed[i],3f)>2.2f;
            if(hovering && Time.time>=nextSample)
            {
                nextSample=Time.time+.08f;
                temperatureHistory[sampleIndex++%temperatureHistory.Length]=spike && rodIsOld(i) ? 1f:.28f;
            }
            if(hovering && (i!=2 || spike)) diagnosed[i]=true;
            var rod=rods[i];
            hint=rod switch
            {
                Rod.Old => "在中央插槽悬停读取输出和温度。握住锁环，顺时针转动解锁。",
                Rod.CarryOld => "把旧棒移到右侧废料井，张开手。",
                Rod.Tray => hot>0 ? $"接料盘正在冷却，还剩 {hot:F1} 秒。" : "从下方接料盘抓起旧棒，再送入右侧废料井。",
                Rod.Empty => "从左侧架上抓起新棒。",
                Rod.CarryNew => "保持抓取，在中央插槽前拧腕，使接口角差接近零。",
                Rod.Inserted => "顺时针拧转 90° 锁死。可松手回腕，再次抓住锁环。",
                _ => "新棒已锁死。放开手，让手机回正后大幅倾斜，转向下一个插槽。"
            };
            readings=$"插槽 {i+1}　软管 {yaw:F0}°　已换 {fixedCount}/3　";
            if(hovering) readings+=$"输出 {(Fault(i)&&i!=2&&rod!=Rod.Fixed?12:98)}%　温度 {(spike&&rod!=Rod.Fixed?135:68)}°　";
            if(cool[i]>Time.time) readings+=$"冷却 {cool[i]-Time.time:F1}s";
            if(turning) readings+=$"　锁环 {angle:F0}° / 90°";
            if(rod==Rod.Old || rod==Rod.Inserted)
            {
                if(pressed && hovering) turning=true;
                if(!grip) turning=false;
                if(turning) angle+=Mathf.Max(0,turn);
                if(angle>=90)
                {
                    angle=0; turning=false;
                    if(rod==Rod.Inserted)
                    {
                        rods[i]=Rod.Fixed; fixedCount++; service=-1;
                        cool[(i+1)%6]=cool[(i+5)%6]=Time.time+15; Report("新棒已锁死","confirm");
                        if(fixedCount==3) Phase("05　拔出控制棒","前倾使核心顶部朝向检修口。");
                    }
                    else if(cool[i]>Time.time) Report("相邻插槽过热，等待冷却","warn");
                    else if(!Fault(i)) Report("此棒输出正常，已复位");
                    else { rods[i]=Rod.CarryOld; service=i; hot=5; Report("五秒内送入右侧废料井"); }
                }
            }
            else if(rod==Rod.CarryOld)
            {
                DisplayRod(hand,amber); hot-=dt; readings+=$"　烫手 {hot:F1}s";
                if(!grip || hot<=0)
                {
                    rods[i]=released && arm.Tracking && Near(hand,well,.8f) && hot>0 ? Rod.Empty:Rod.Tray;
                    hot=3; Report(rods[i]==Rod.Empty?"从左架取新棒":"掉入接料盘，等待冷却");
                }
            }
            else if(rod==Rod.Tray)
            {
                DisplayRod(tray,amber); hot-=dt;
                if(hot<=0 && pressed && Near(hand,tray)) { rods[i]=Rod.CarryOld; hot=5; }
            }
            else if(rod==Rod.Empty && pressed && Near(hand,rack,.8f)) { rods[i]=Rod.CarryNew; roll=60; }
            else if(rod==Rod.CarryNew)
            {
                roll=Mathf.DeltaAngle(0,roll+turn);
                DisplayRod(hand,aqua); carried.rotation=Quaternion.Euler(0,0,-roll);
                readings+=$"　接口角差 {roll:F0}°";
                if(!grip) rods[i]=Rod.Empty;
                else if(hovering && Mathf.Abs(roll)<=12) { rods[i]=Rod.Inserted; turning=true; angle=0; Report("已吸入，继续拧 90°"); }
            }
            for(int j=0;j<6;j++) Tint(sockets[j],cool[j]>Time.time?Color.red:rods[j]==Rod.Fixed?aqua:diagnosed[j]?(Fault(j)?amber:Color.white):Color.gray);
        }
        void DisplayRod(Vector2 p,Color c)
        {
            carried.gameObject.SetActive(true); carried.position=new Vector3(p.x,p.y,-2); Tint(carried,c);
        }
        bool rodIsOld(int i) => rods[i]==Rod.Old;
        protected override void SkipStep()
        {
            if(finished) return;
            if(fixedCount<3)
            {
                foreach(int number in problemSlots) rods[number-1]=Rod.Fixed;
                fixedCount=3; latched=false; service=-1;
                carried.gameObject.SetActive(false);
                Phase("05　拔出控制棒","将核心顶部转向检修口。");
            }
            else if(!balancing)
            {
                foreach(var stick in safetyRods) stick.gameObject.SetActive(false);
                controls=3; balancing=true;
                Phase("05　稳住功率","反向倾斜以抵消晃动。");
            }
            else { power=1; stable=3; finished=true; Phase("功率稳定","按 Enter 进入第六关。"); }
        }
        protected override void Instruments()
        {
            if(balancing) { Stability(finished ? Vector2.zero : error); return; }
            Mark(rack,"新棒架"); Mark(well,"废料井"); Mark(tray,"接料盘");
            if(fixedCount==3 && controls<3) Mark(new Vector2((controls-1)*.8f,.4f-pull),"▼ 控制棒");
            else if(latched) Mark(Vector2.zero,(slot+1).ToString());
            for(int i=0;i<6;i++) Mark(new Vector2((i-2.5f)*.8f,-3),$"{i+1} {(rods[i]==Rod.Fixed?"✓":Time.time<cool[i]?"热":diagnosed[i]?(Fault(i)?"!":"好"):"?")}");
            var origin=new Vector2(Screen.width*.83f,Screen.height*.31f);
            if(service>=0 && rods[service]==Rod.CarryOld)
            {
                var position=view.WorldToScreenPoint(hand);
                var center=new Vector2(position.x,Screen.height-position.y);
                Ring(center,20,Color.Lerp(Color.red,Color.white,hot/5));
                Mark(hand+Vector2.up*.42f,$"{Mathf.Max(0,hot):F1}s");
            }
            Ring(origin,32,metal);
            float rad=yaw/200f*2.4f;
            Line(origin,origin+new Vector2(Mathf.Sin(rad),-Mathf.Cos(rad))*30,Mathf.Abs(yaw)>189?Color.red:aqua);
            if(latched && Near(hand,Vector2.zero,.65f))
                for(int n=1;n<Mathf.Min(sampleIndex,temperatureHistory.Length);n++)
                {
                    int a=(sampleIndex-n-1)%temperatureHistory.Length;
                    Vector2 b=origin+new Vector2(62-n*2,88);
                    Line(b-new Vector2(2,temperatureHistory[a]*28),b-Vector2.up*temperatureHistory[(a+1)%temperatureHistory.Length]*28,amber);
                }
        }
    }
}
