using SignalLost.Core.Art;
using UnityEngine;

namespace SignalLost.Prototypes.Level4Eva
{
    [DefaultExecutionOrder(110)]
    public sealed class EvaArtPresentation : MonoBehaviour
    {
        public EvaLevel level;
        public Transform rotorA,rotorB;
        public FirstPersonArmVisual arm;
        public float rotorRpm=1.8f;
        public Vector3 rotorLocalAxis=Vector3.right;
        public Transform antennaAssembly,feed,mast,boom,hatchL,hatchR;
        public Transform[] reflectorPetals;
        public Vector3[] petalAxes;
        public float reserveTravel=20,reserveOutreach=4,foldedAngle=100;
        public Renderer[] sectorLamps,linkLamps;
        public Light[] sectorLights;
        public float Power01 { get; private set; }
        public float Extension01 { get; private set; }
        public float Deployment01 { get; private set; }
        public float Calibration01 { get; private set; }
        public bool LinkReady=>Calibration01>=1;
        private float phase,releaseTime;
        private EvaLevel.Step previousStep;
        private bool captured;
        private Vector3 assemblyHome,feedHome,boomHome;
        private Quaternion rotorBaseA,rotorBaseB;
        private MaterialPropertyBlock block;
        private void Capture()
        {
            if(captured) return;
            assemblyHome=antennaAssembly!=null?antennaAssembly.localPosition:Vector3.zero;
            feedHome=feed!=null?feed.localPosition:Vector3.zero;
            boomHome=boom!=null?boom.localPosition:Vector3.zero;
            rotorBaseA=rotorA!=null?rotorA.localRotation:Quaternion.identity;
            rotorBaseB=rotorB!=null?rotorB.localRotation:Quaternion.identity;
            captured=true;
        }
        public void SetRotorPhase(float degrees)
        {
            Capture(); phase=degrees;
            if(rotorA==null||rotorB==null) return;
            rotorA.localRotation=rotorBaseA*Quaternion.AngleAxis(phase,rotorLocalAxis.normalized);
            rotorB.localRotation=rotorBaseB*Quaternion.AngleAxis(-phase,rotorLocalAxis.normalized);
        }
        public void RefreshFeedback(float deltaTime=0)
        {
            if(level==null||antennaAssembly==null) return;
            Capture(); var dt=Mathf.Max(0,deltaTime);
            Power01=!level.module.Done?0:Mathf.MoveTowards(Power01,1,dt/1.15f);
            releaseTime=!level.baffle.Done||Power01<1?0:Mathf.Min(3,releaseTime+dt);
            var hatch=Mathf.SmoothStep(0,1,Mathf.Clamp01(releaseTime/.8f));
            Extension01=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.8f,3,releaseTime));
            hatchL.localRotation=Quaternion.Euler(0,0,-100*hatch);
            hatchR.localRotation=Quaternion.Euler(0,0,100*hatch);
            var outreach=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.8f,1,Extension01))*reserveOutreach;
            antennaAssembly.localPosition=assemblyHome+Vector3.up*(reserveTravel*Extension01)-Vector3.forward*outreach;
            mast.localScale=new Vector3(1,7+reserveTravel*Extension01,1);
            boom.localPosition=boomHome+Vector3.up*(reserveTravel*Extension01);
            boom.localScale=new Vector3(1,1,1+outreach);
            // Explicit manual exception: ring travel drives deployment continuously.
            var unfoldTarget=Extension01>=.999f?level.ring.Fraction:0;
            Deployment01=level.ring.Fraction<=0?0:Mathf.MoveTowards(Deployment01,unfoldTarget,dt/1.2f);
            for(var i=0;i<reflectorPetals.Length;i++)
                reflectorPetals[i].localRotation=Quaternion.AngleAxis(-foldedAngle*(1-Deployment01),petalAxes[i]);
            feed.localPosition=feedHome+Vector3.forward*(12*(1-Deployment01)+(level.shaftSlide.Done ? .35f : 0));
            var acquire=level.shaftTwist.Done&&level.shaftSlide.Done&&level.ring.Done&&Deployment01>=.999f&&Extension01>=.999f;
            Calibration01=!acquire?0:Mathf.MoveTowards(Calibration01,1,dt/2.6f);
            var c=Calibration01;
            var yaw=-14*Mathf.SmoothStep(0,1,c)+Mathf.Sin(c*Mathf.PI*2)*28*(1-c);
            var pitch=-8*Mathf.SmoothStep(0,1,c)+Mathf.Sin(c*Mathf.PI)*12;
            antennaAssembly.localRotation=Quaternion.Euler(pitch,yaw,0);
            Lamps(sectorLamps,Power01,new Color(.65f,.9f,.94f));
            Lamps(linkLamps,LinkReady?1:0,EvaPalette.Good);
            if(sectorLights!=null)
                for(var i=0;i<sectorLights.Length;i++)
                    if(sectorLights[i]!=null) sectorLights[i].intensity=Power01*(i<2?2.8f:10);
        }
        private void Lamps(Renderer[] lamps,float strength,Color active)
        {
            if(lamps==null) return;
            block??=new MaterialPropertyBlock();
            var color=Color.Lerp(new Color(.045f,.06f,.065f),active,strength);
            foreach(var r in lamps)
            {
                if(r==null) continue;
                r.GetPropertyBlock(block); block.SetColor("_BaseColor",color);
                block.SetColor("_EmissionColor",active*(1.5f*strength)); r.SetPropertyBlock(block);
            }
        }
        private void LateUpdate()
        {
            if(level==null) return;
            if(arm!=null)
            {
                var visible=level.gripper.gameObject.activeInHierarchy;
                if(arm.gameObject.activeSelf!=visible) arm.gameObject.SetActive(visible);
                if(visible) arm.RefreshPose();
            }
            if(level.Paused) return;
            RefreshFeedback(Time.deltaTime);
            var reset=level.Current==EvaLevel.Step.Waiting||(previousStep>EvaLevel.Step.Align&&level.Current<=EvaLevel.Step.Align);
            phase=reset?0:Mathf.Repeat(phase+Time.deltaTime*rotorRpm*6,360);
            previousStep=level.Current; SetRotorPhase(phase);
        }
    }
}
