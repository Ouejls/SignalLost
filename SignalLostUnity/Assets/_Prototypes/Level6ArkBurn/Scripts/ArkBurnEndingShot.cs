using UnityEngine;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    /// <summary>Approach against Earth, a close lateral pass, then departure into deep space.</summary>
    public static class ArkBurnEndingShot
    {
        public const float Duration=8.6f;
        // The presentation model is 9.2m long with a 2.41m rotor radius. The
        // observer clears the full rotating envelope by roughly half a metre.
        public static readonly Vector3 Observer=new(-2.90f,.35f,0);
        public static Vector3 StationPosition(float time)
        {
            var t=Mathf.Max(0,time);
            return new Vector3(0,0,-26f+3.5f*t+1.9f*t*t);
        }
        public static Vector3 FocusOffset(float time)
        {
            var turn=Mathf.SmoothStep(0,1,Mathf.InverseLerp(2f,3.8f,time));
            return new Vector3(0,0,Mathf.Lerp(3.8f,-3.8f,turn));
        }
    }
}
