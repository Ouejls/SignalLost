// Foreground gravity witnesses. Read the live pendulum's gravity; they never
// apply force or participate in its collision/capture simulation.
using System;
using UnityEngine;

namespace SignalLost.Prototypes.Level2Shaft
{
    public sealed class ShaftGravityCables : MonoBehaviour
    {
        [Serializable]
        public sealed class Strand
        {
            public LineRenderer line;
            public Transform weight;
            public float length;
        }

        [SerializeField] private CablePendulum pendulum;
        [SerializeField] private Strand[] strands = Array.Empty<Strand>();
        private Vector3[] directions;
        private Vector3[] velocities;
        private const int Segments = 24;

        public int Count => strands.Length;
        public Vector3 EndPosition(int index) => strands[index].weight.position;
        public Vector3 AnchorPosition(int index) => strands[index].line.transform.position;
        public float Length(int index) => strands[index].length;

        private void Awake() => ResetCables();

        public void ResetCables()
        {
            directions = new Vector3[strands.Length];
            velocities = new Vector3[strands.Length];
            for (var i=0; i<strands.Length; i++) directions[i]=Vector3.down;
            Draw();
        }

        private void LateUpdate()
        {
            if (pendulum == null || Time.deltaTime<=0f) return;
            Advance(pendulum.Gravity, Time.deltaTime);
        }

        /// <summary>Same path used by runtime and deterministic gravity checks.</summary>
        public void Advance(Vector3 gravity, float deltaTime)
        {
            if (directions == null || directions.Length != strands.Length) ResetCables();
            if (deltaTime<=0f || gravity.sqrMagnitude<1e-6f) return;
            var target=gravity.normalized;
            // Substeps keep spring response stable across exhibition frame rates.
            var remaining=Mathf.Min(deltaTime,.1f);
            while (remaining>1e-6f)
            {
                var dt=Mathf.Min(remaining,1f/120f);
                for (var i=0; i<strands.Length; i++)
                {
                    var frequency=5.7f+i*.25f;
                    var acceleration=(target-directions[i])*(frequency*frequency)-velocities[i]*(frequency*1.15f);
                    velocities[i]+=acceleration*dt;
                    directions[i]=(directions[i]+velocities[i]*dt).normalized;
                    velocities[i]=Vector3.ProjectOnPlane(velocities[i],directions[i]);
                }
                remaining-=dt;
            }
            Draw();
        }

        private void Draw()
        {
            for (var i=0; i<strands.Length; i++)
            {
                var strand=strands[i];
                if (strand.line==null || strand.weight==null) continue;
                strand.line.useWorldSpace=true;
                strand.line.positionCount=Segments+1;
                var point=AnchorPosition(i);
                strand.line.SetPosition(0,point);
                // Integrate equal-length segments: the cable keeps its length.
                // A stiff short neck at the clamp blends into the hanging lead.
                for(var j=1;j<=Segments;j++)
                {
                    var t=(float)j/Segments;
                    var neck=Mathf.Lerp(.6f,1f,Mathf.Clamp01(t*5f));
                    var direction=Vector3.Slerp(Vector3.down,directions[i],neck);
                    point+=direction*(strand.length/Segments);
                    strand.line.SetPosition(j,point);
                }
                strand.weight.SetPositionAndRotation(point,Quaternion.FromToRotation(Vector3.up,-directions[i]));
            }
        }
    }
}
