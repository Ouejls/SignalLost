using SignalLost.Core.Audio;
using UnityEngine;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    public sealed class ArkBurnSounds : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] private float volume = .78f;
        private float lastWarnAt = -10f;
        private bool windowTonePlayed;
        private int trimSide;
        private float previousExteriorDistance = -1f;

        public void CrankTick(float strain01) =>
            StationAudio.Play(StationCue.WheelTick, volume * Mathf.Lerp(.29f, .66f, strain01),
                -.22f, Mathf.Lerp(.83f, 1.12f, strain01), cooldown: .045f);

        public void PinSnapBoom() => StationAudio.Play(StationCue.PinFree, volume, .33f, priority: 2);
        public void JettisonBoom() => StationAudio.Play(StationCue.Jettison, volume, -.12f, priority: 2);
        public void StressOverloadBlow() => StationAudio.Play(StationCue.Overload, volume, .13f, priority: 2);
        public void LatchClunk() => StationAudio.Play(StationCue.LargeLatch, volume * .83f, -.10f);
        public void EngageClick() => StationAudio.Play(StationCue.Seat, volume * .75f);
        public void HardStopClunk() => StationAudio.Play(StationCue.Endstop, volume, priority: 2);
        public void RecoilShiftBang(float side = 1f) =>
            StationAudio.Play(StationCue.Recoil, volume, Mathf.Sign(side) * .48f, priority: 2);
        public void LockChime() => StationAudio.Play(StationCue.PhaseLock, volume * .72f, priority: 2);

        public void RedlineWarning(float interval = .65f)
        {
            if (Time.unscaledTime - lastWarnAt < interval) return;
            lastWarnAt = Time.unscaledTime;
            StationAudio.Play(StationCue.Alert, volume * .45f);
        }

        public void SetFlywheel(float speed, float effort)
        {
            StationAudio.Drive(StationCue.Flywheel, volume * .76f * speed, .66f + .94f * speed, -.07f);
            StationAudio.Drive(StationCue.Hydraulic, volume * .32f * effort, .86f + .26f * effort, -.22f);
        }

        public void SetLoops(float stress01, float resonance01, float engine01, float hydraulic01 = 0f)
        {
            StationAudio.Drive(StationCue.Strain, volume * stress01 * .72f, .85f + .38f * stress01, -.06f);
            StationAudio.Drive(StationCue.Resonance, volume * resonance01 * .48f, .92f + resonance01 * .15f);
            StationAudio.Drive(StationCue.Turbine, volume * engine01 * .83f, .74f + engine01 * .68f);
            StationAudio.Drive(StationCue.Hydraulic, volume * hydraulic01 * .55f, .79f + hydraulic01 * .41f, .17f);
        }

        public void SetSlewWindow(float lockProgress)
        {
            if (lockProgress <= 0f) windowTonePlayed = false;
            if (windowTonePlayed || lockProgress < .12f) return;
            windowTonePlayed = true;
            StationAudio.Play(StationCue.WindowIn, volume * .41f, cooldown: .80f);
        }

        public void SetTrim(float offset, float limit, float load)
        {
            // A narrow deadband around the HUD boundary prevents chatter on a moving phone.
            float distance = Mathf.Abs(offset);
            int side = trimSide;
            if (distance > limit + .035f) side = offset < 0 ? -1 : 1;
            else if (distance < limit - .045f) side = 0;

            if (side == trimSide)
            {
                if (side != 0) RedlineWarning(Mathf.Lerp(1.45f, .88f, load));
                return;
            }

            trimSide = side;
            lastWarnAt = Time.unscaledTime;
            if (side == 0) StationAudio.Play(StationCue.TrimHome, volume * .52f, cooldown: .45f);
            else StationAudio.Play(StationCue.TrimEdge, volume * .74f, side * .56f,
                side < 0 ? .87f : 1.12f, priority: 2, cooldown: .30f);
        }

        public void SetExteriorShot(Transform observer, Transform station, float dt)
        {
            Vector3 offset = station.position - observer.position;
            float distance = offset.magnitude;
            if (distance < .01f || dt <= 0f) return;
            float radialSpeed = previousExteriorDistance < 0f ? 0f : (distance - previousExteriorDistance) / dt;
            previousExteriorDistance = distance;
            float relativeDistance = distance / 7f;
            float gain = volume * .80f / (1f + relativeDistance * relativeDistance);
            float pan = Vector3.Dot(observer.right, offset / distance);
            StationAudio.ExteriorPass(gain, Mathf.Clamp(1.06f - radialSpeed * .017f, .68f, 1.43f), pan);
        }

        public void EnterDeadSilence()
        {
            previousExteriorDistance = -1f;
            StationAudio.ScheduleIgnition(volume);
        }
        public void RestoreAudio()
        {
            lastWarnAt = -10f;
            windowTonePlayed = false;
            trimSide = 0;
            previousExteriorDistance = -1f;
            StationAudio.RestartRoom();
        }
    }
}
