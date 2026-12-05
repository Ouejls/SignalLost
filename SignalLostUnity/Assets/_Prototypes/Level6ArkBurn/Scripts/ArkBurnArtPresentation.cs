using SignalLost.Core.Art;
using UnityEngine;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    /// <summary>Art-only bindings. Input, stage progression and tuning remain owned by ArkBurnLevel.</summary>
    [DefaultExecutionOrder(150)]
    public sealed class ArkBurnArtPresentation : MonoBehaviour
    {
        public ArkBurnVisuals visuals;
        public GameObject bridgeSet, releaseSet, releaseGameplay;
        public Transform bridgeRotorA, bridgeRotorB, releaseRotorA, releaseRotorB, endingRotorA, endingRotorB;
        public FirstPersonArmVisual arm;
        public Transform[] releaseDogs;
        public Renderer[] releaseLamps;
        public Transform[] plumes;
        public Transform commandRoot, endingCommandRoot;
        public ArkBurnControlHighlight controlHighlight;
        public float rotorRpm = 1.8f;
        private float rotorAngle;
        private MaterialPropertyBlock block;

        public void SetShot(bool release)
        {
            if (bridgeSet != null) bridgeSet.SetActive(!release);
            if (releaseSet != null) releaseSet.SetActive(release);
            if (releaseGameplay != null) releaseGameplay.SetActive(release);
        }

        public void ResetPresentation()
        {
            rotorAngle = 0;
            SetReleased(false);
            RefreshRotors();
        }

        public void SetReleased(bool released)
        {
            block ??= new MaterialPropertyBlock();
            if (releaseDogs != null)
                foreach (var dog in releaseDogs)
                    if (dog != null) dog.localRotation = Quaternion.Euler(released ? -65 : 0, 0, 0);
            if (releaseLamps != null)
                foreach (var lamp in releaseLamps)
                {
                    if (lamp == null) continue;
                    var color = released ? new Color(.20f,.75f,.50f) : new Color(.91f,.49f,.21f);
                    block.SetColor("_BaseColor", color);
                    block.SetColor("_EmissionColor", color * .8f);
                    lamp.SetPropertyBlock(block);
                }
        }

        private void LateUpdate()
        {
            if (Time.timeScale <= 0) return;
            rotorAngle = Mathf.Repeat(rotorAngle + Time.deltaTime * rotorRpm * 6, 360);
            RefreshRotors();
            if (arm != null)
            {
                var visible = visuals != null && visuals.gripper != null && visuals.gripper.gameObject.activeInHierarchy;
                arm.gameObject.SetActive(visible);
                if(visible)RefreshArmPose();
            }
        }

        public void RefreshArmPose()
        {
            if(arm==null||visuals==null)return;
            var release=releaseSet!=null&&releaseSet.activeSelf;
            var target=visuals.gripper.position;
            // A separate visual wrist leaves the logical cursor and grab points
            // unchanged. Keep the bulky housing behind the controls, above desk.
            if(!release){target.z-=.16f;target.y=Mathf.Max(1.17f,target.y);}
            arm.target.SetPositionAndRotation(target,Quaternion.identity);
            arm.leftFinger.localPosition=new Vector3(visuals.leftJaw.localPosition.x,0,.04f);
            arm.rightFinger.localPosition=new Vector3(visuals.rightJaw.localPosition.x,0,.04f);
            var start=release?visuals.mainCamera.transform.TransformPoint(new Vector3(.80f,-.15f,.12f)):
                new Vector3(1.65f,1.35f,-1.85f);
            var end=arm.target.TransformPoint(arm.wristOffset);
            var bend=Vector3.Lerp(start,end,.5f)+new Vector3(.18f,.12f,-.15f);
            if(!release){bend.y=Mathf.Max(1.30f,bend.y);bend.z=Mathf.Min(-1.48f,bend.z);}
            arm.baseJoint.position=start;arm.elbow.position=bend;
            Aim(arm.upperLink,start,bend);Aim(arm.forearm,bend,end);
            arm.baseJoint.rotation=arm.upperLink.rotation;arm.elbow.rotation=arm.forearm.rotation;
        }
        private static void Aim(Transform link,Vector3 start,Vector3 end)
        {
            link.SetPositionAndRotation(start,Quaternion.LookRotation(end-start,Vector3.up));
            link.localScale=new Vector3(1,1,Vector3.Distance(start,end));
        }

        public void RefreshRotors()
        {
            foreach (var rotor in new[] { bridgeRotorA, releaseRotorA, endingRotorA })
                if (rotor != null) rotor.localRotation = Quaternion.AngleAxis(rotorAngle, Vector3.forward);
            foreach (var rotor in new[] { bridgeRotorB, releaseRotorB, endingRotorB })
                if (rotor != null) rotor.localRotation = Quaternion.AngleAxis(-rotorAngle, Vector3.forward);
        }
    }
}
