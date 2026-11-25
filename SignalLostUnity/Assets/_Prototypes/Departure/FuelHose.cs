using UnityEngine;

namespace SignalLost.Prototypes.Departure
{
    public sealed class FuelHose
    {
        public enum State { Waiting, Swinging, Flying, Connected }
        public enum ThrowResult { InProgress, Missed, TooFast, Connected }
        public State Current {get; private set;}
        public static readonly Vector3 RestAnchor=new(-1.8f,1.3f,0);
        public static readonly Vector3 Socket=new(.44f,-.12f,0);
        public const float Length=2.1f;
        public const float CaptureRadius=.42f;
        private const float CaptureSpeed=6f;
        public Vector3 Anchor {get; private set;}
        public Vector3 Position {get; private set;}
        public Vector3 Velocity {get; private set;}
        public Vector3 Gravity {get; private set;}
        float flight;
        public FuelHose() => Reset();
        public void Reset()
        {
            Current=State.Waiting; Anchor=RestAnchor; Position=Anchor+Vector3.down*Length; Velocity=Vector3.zero; flight=0;
        }
        public void Grab() { if(Current==State.Waiting) Current=State.Swinging; }
        public void Throw() { if(Current==State.Swinging) Current=State.Flying; }
        public Vector3 PredictedPosition(float seconds) => Position + Velocity*seconds + Gravity*(.5f*seconds*seconds);

        // Assumes the player keeps the current tilt after releasing.
        public bool CanRelease()
        {
            if (Current != State.Swinging) return false;
            for (int i=1; i<=60; i++)
            {
                float t = i / 60f;
                if ((PredictedPosition(t)-Socket).sqrMagnitude < CaptureRadius*CaptureRadius)
                    return (Velocity+Gravity*t).sqrMagnitude <= CaptureSpeed*CaptureSpeed;
            }
            return false;
        }

        public ThrowResult Advance(float dt,Vector2 lean,Vector2 handOffset)
        {
            if(Current==State.Waiting || Current==State.Connected) return ThrowResult.InProgress;
            var tilt=Vector2.ClampMagnitude(lean,1)*.57735f;
            Gravity=new Vector3(tilt.x,-1,tilt.y).normalized*(4*Mathf.PI*Mathf.PI*Length/(1.8f*1.8f));
            if (Current==State.Swinging) Anchor=RestAnchor+(Vector3)Vector2.ClampMagnitude(handOffset*.15f,.32f);
            int steps=Mathf.Max(1,Mathf.CeilToInt(dt*180));
            float h=dt/steps;
            for(int i=0;i<steps;i++)
            {
                Velocity+=Gravity*h;
                Position+=Velocity*h;
                if(Current==State.Swinging)
                {
                    var n=(Position-Anchor).normalized;
                    Position=Anchor+n*Length;
                    Velocity=Vector3.ProjectOnPlane(Velocity,n)*Mathf.Exp(-.07f*h);
                }
                else
                {
                    flight+=h;
                    if(Vector3.Distance(Position,Socket)<CaptureRadius)
                    {
                        if(Velocity.magnitude>CaptureSpeed) { Reset(); return ThrowResult.TooFast; }
                        Current=State.Connected;
                        Position=Socket;
                        return ThrowResult.Connected;
                    }
                    if(Position.y < -3.8f || flight>2) { Reset(); return ThrowResult.Missed; }
                }
            }
            return ThrowResult.InProgress;
        }
    }
}
