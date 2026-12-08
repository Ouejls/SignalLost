using System;
using System.Collections.Generic;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SignalLost.Core.Audio
{
    public enum StationCue
    {
        Grip, Release, Tooth, BoltFree, DropBolt, DropModule, Wall, Pipe, Knockback, EvaClick,
        Endstop, PinFree, WheelTick, Recoil, RodTray, TitleLatch, Join, Reply, Lost, Cut,
        Calibrate, ReadBoth, ReadInput, ReadEmpty, Hinge, Extract, Arc, Reject, Seat, Power,
        Tension, Spring, EvaLock, Link, Jettison, Overload, LargeLatch, Alert, PhaseLock,
        Ignite, Dock, Chute, HissOff, Cabin, ShaftAir, Hull, CableAir, Thruster, Strain,
        Rail, Flywheel, Turbine, Hydraulic, Resonance, Leak, Reactor, Cooler,
        Beacon, StartRelay, LinkBreak, EmptyJaw, BusRelay, GravityCatch, Reroute, WindowIn,
        TrimEdge, TrimHome, ExteriorPass, DebrisPass, Transfer, GrateStep
    }

    /// <summary>Station foley, acoustic perspective and the sample-timed ignition cut.</summary>
    public sealed class StationAudio : MonoBehaviour
    {
        private const int VoiceCount = 16;
        private const float MasterGain = .82f;
        private static StationAudio active;
        private readonly Dictionary<StationCue, List<AudioClip>> clips = new();
        private readonly Dictionary<StationCue, int> lastTake = new();
        private readonly Dictionary<StationCue, double> nextAllowed = new();
        private readonly Dictionary<StationCue, MovingVoice> motion = new();
        private readonly AudioSource[] shots = new AudioSource[VoiceCount];
        private readonly double[] occupiedUntil = new double[VoiceCount];
        private readonly int[] importance = new int[VoiceCount];
        private readonly System.Random choices = new(136071);
        private string room;
        private bool quietEnding;
        private double ignitionAt = -1, duckUntil;
        private float bedGain = 1f;

        private sealed class MovingVoice
        {
            public AudioSource Source;
            public float Level, Pitch = 1f, Pan;
            public int Frame;
            public bool Bed;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            active = null;
            SceneManager.sceneLoaded -= SceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ListenForScenes() => SceneManager.sceneLoaded += SceneLoaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartInCurrentRoom()
        {
            var scene = SceneManager.GetActiveScene();
            if (active == null || active.room != scene.name) SceneLoaded(scene, LoadSceneMode.Single);
        }

        internal static bool SupportsRoom(string name) =>
            name is "ArkExhibition" or "protoBplayTesting" or "Level1Maintenance" or "Level2Shaft"
                or "Level6ArkBurn" or "Level4Docking" or "Level5Reactor" or "Level6Ignition" or "Corridor";

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            var name = scene.name;
            if (!SupportsRoom(name))
            {
                if (active != null) active.ChangeRoom(null);
                return;
            }
            if (active == null) new GameObject("Station Audio").AddComponent<StationAudio>();
            active.ChangeRoom(name);
        }

        private void Awake()
        {
            active = this;
            DontDestroyOnLoad(gameObject);
            foreach (var clip in Resources.LoadAll<AudioClip>("StationAudio"))
            {
                var split = clip.name.LastIndexOf('_');
                if (split < 1 || !Enum.TryParse(clip.name.Substring(0, split), out StationCue cue)) continue;
                if (!clips.TryGetValue(cue, out var group)) clips.Add(cue, group = new List<AudioClip>());
                group.Add(clip);
            }
            foreach (var key in Enum.GetValues(typeof(StationCue)))
                if (!clips.ContainsKey((StationCue)key)) Debug.LogError($"[Audio] Missing sound {key}");
            for (int i = 0; i < shots.Length; i++) shots[i] = NewSource("One-shot " + (i + 1));
            Terminal.Connected += Connected;
            Terminal.Disconnected += Disconnected;
        }

        private void OnDestroy()
        {
            Terminal.Connected -= Connected;
            Terminal.Disconnected -= Disconnected;
            if (active == this) active = null;
        }

        private void Connected() => Play(StationCue.Join, .52f, priority: 2);
        private void Disconnected(string reason) => Play(StationCue.LinkBreak, .50f, priority: 2, cooldown: .65f);

        private AudioSource NewSource(string label)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.dopplerLevel = 0;
            source.spatialBlend = 0; // Panning follows the monitor view. A lock remains readable on a single speaker.
            return source;
        }

        private void ChangeRoom(string next)
        {
            string previous = room;
            ResetMix();
            room = next;
            if (next != null) Debug.Log($"[Audio] {next} · {clips.Count} cue families");
            if (next == "ArkExhibition")
                Play(Terminal.IsOnline ? StationCue.Reply : StationCue.Beacon, .33f);
            else if (next == "Level1Maintenance" && (previous is "ArkExhibition" or "protoBplayTesting"))
                Play(StationCue.StartRelay, .51f);
            else if (previous != null && next != null && previous != next)
                Play(StationCue.Cut, .23f);
        }

        private void ResetMix()
        {
            foreach (var source in shots) source.Stop();
            Array.Clear(occupiedUntil, 0, occupiedUntil.Length);
            foreach (var v in motion.Values)
            {
                v.Source.Stop();
                v.Source.volume = 0;
                v.Level = 0;
                v.Frame = -100;
            }
            nextAllowed.Clear();
            ignitionAt = -1;
            quietEnding = false;
            bedGain = 1;
            duckUntil = 0;
        }

        public static void RestartRoom()
        {
            if (active != null) active.ResetMix();
        }

        public static void DuckForVoice(double untilDspTime)
        {
            if (active != null && !active.quietEnding)
                active.duckUntil = Math.Max(active.duckUntil, untilDspTime);
        }

        public static void Play(StationCue cue, float gain = .65f, float pan = 0f, float pitch = 1f,
            int priority = 1, float cooldown = 0f)
        {
            if (active == null || active.room == null || active.quietEnding) return;
            double now = AudioSettings.dspTime;
            if (active.nextAllowed.TryGetValue(cue, out var ready) && now < ready) return;
            if (active.Emit(cue, gain, pan, pitch, priority, now, false) != null && cooldown > 0)
                active.nextAllowed[cue] = now + cooldown;
        }

        private AudioClip Emit(StationCue cue, float gain, float pan, float pitch, int priority, double when, bool schedule)
        {
            if (gain <= 0 || !clips.TryGetValue(cue, out var takes)) return null;
            double now = AudioSettings.dspTime;
            int available = -1;
            for (int i = 0; i < shots.Length; i++)
            {
                if (occupiedUntil[i] <= now) { available = i; break; }
                if (importance[i] > priority) continue;
                if (available < 0 || importance[i] < importance[available] ||
                    (importance[i] == importance[available] && occupiedUntil[i] < occupiedUntil[available])) available = i;
            }
            if (available < 0) return null;
            int take = 0;
            if (takes.Count > 1)
            {
                if (lastTake.TryGetValue(cue, out var previous))
                    take = (previous + 1 + choices.Next(takes.Count - 1)) % takes.Count;
                else take = choices.Next(takes.Count);
                lastTake[cue] = take;
            }
            var clip = takes[take];
            var source = shots[available];
            source.Stop();
            source.clip = clip;
            source.pitch = Mathf.Clamp(pitch, .4f, 2.1f);
            source.panStereo = Mathf.Clamp(pan, -.85f, .85f);
            source.volume = Mathf.Clamp01(gain) * MasterGain;
            source.priority = priority >= 2 ? 30 : priority == 1 ? 96 : 150;
            if (schedule) source.PlayScheduled(when); else source.Play();
            occupiedUntil[available] = when + (double)clip.samples / clip.frequency / source.pitch;
            importance[available] = priority;
            if (priority >= 2) duckUntil = Math.Max(duckUntil, when + .34);
            return clip;
        }

        public static void Drive(StationCue cue, float level, float pitch = 1f, float pan = 0f, bool bed = false)
        {
            if (active == null || active.room == null || active.quietEnding) return;
            active.SetMotion(cue, level, pitch, pan, bed);
        }

        // Only the exterior camera owns this voice after the ignition cut.
        public static void ExteriorPass(float gain, float pitch, float pan)
        {
            if (active != null && active.quietEnding && active.room == "Level6ArkBurn")
                active.SetMotion(StationCue.ExteriorPass, gain, pitch, pan, false);
        }

        private void SetMotion(StationCue cue, float level, float pitch, float pan, bool bed)
        {
            if (!motion.TryGetValue(cue, out var v))
            {
                if (level <= .001f || !clips.TryGetValue(cue, out var group)) return;
                var source = NewSource(cue.ToString());
                source.clip = group[0];
                source.loop = true;
                source.volume = 0;
                source.priority = bed ? 180 : 115;
                motion.Add(cue, v = new MovingVoice { Source = source });
            }
            v.Level = Mathf.Clamp01(level);
            v.Pan = Mathf.Clamp(pan, -.8f, .8f);
            v.Pitch = Mathf.Clamp(pitch, .4f, 2.1f);
            v.Frame = Time.frameCount;
            v.Bed = bed;
        }

        private void LateUpdate()
        {
            if (room == null) return;
            switch (quietEnding ? null : room)
            {
                case "ArkExhibition": case "protoBplayTesting": case "Corridor": Drive(StationCue.Cabin, .19f, .92f, -.16f, true); break;
                case "Level2Shaft": Drive(StationCue.ShaftAir, .19f, .90f, -.16f, true); break;
                case "Level6ArkBurn": Drive(StationCue.Hull, .13f, .92f, .07f, true); break;
                case "Level4Docking": case "Level5Reactor": case "Level6Ignition": Drive(StationCue.Hull, .12f, 1f, 0, true); break;
            }
            float dt = Mathf.Min(Time.unscaledDeltaTime, .15f);
            float follow = 1f - Mathf.Exp(-dt * 12f);
            bedGain = Mathf.Lerp(bedGain, AudioSettings.dspTime < duckUntil ? .49f : 1f, follow);
            foreach (var v in motion.Values)
            {
                var src = v.Source;
                float gain = v.Frame == Time.frameCount ? v.Level * MasterGain * (v.Bed ? bedGain : 1f) : 0;
                if (gain <= 0 && !src.isPlaying) continue;
                if (!src.isPlaying) { src.pitch = v.Pitch; src.panStereo = v.Pan; src.Play(); }
                src.volume = Mathf.Lerp(src.volume, gain, follow);
                src.pitch = Mathf.Lerp(src.pitch, v.Pitch, follow);
                src.panStereo = Mathf.Lerp(src.panStereo, v.Pan, follow);
                if (gain <= 0 && src.volume < .0008f) { src.volume = 0; src.Stop(); }
            }
        }

        public static void ScheduleIgnition(float gain)
        {
            if (active == null) return;
            active.ResetMix();
            active.quietEnding = true;
            AudioSettings.GetDSPBufferSize(out var buffer, out _);
            double start = AudioSettings.dspTime + Math.Max(.035, 2.0 * buffer / Math.Max(1, AudioSettings.outputSampleRate));
            var latch = active.Emit(StationCue.TitleLatch, .80f*gain, 0, 1, 3, start, true);
            double duration = latch == null ? 0 : (double)latch.samples / latch.frequency;
            active.ignitionAt = start + duration + .5;
            active.Emit(StationCue.Ignite, gain, 0, 1, 3, active.ignitionAt, true);
        }

        public static bool IgnitionDue(float elapsed)
        {
            if (active == null || active.ignitionAt < 0) return elapsed >= .5f;
            // A disabled or suspended audio device must not stall the exhibition.
            return AudioSettings.dspTime >= active.ignitionAt || elapsed >= .85f;
        }

        public static void EndTexture(StationCue cue, float gain)
        {
            if (active != null && active.quietEnding)
                active.Emit(cue, gain, 0, 1, 2, AudioSettings.dspTime, false);
        }
    }
}
