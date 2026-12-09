using System.Collections;
using SignalLost.Core.Arm;
using SignalLost.Core.Narrative;
using SignalLost.Prototypes.Level1Maintenance;
using SignalLost.Prototypes.Level6ArkBurn;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.Level4Eva;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace SignalLost.Prototypes.ProtoB
{
    public sealed class PlaytestRun : MonoBehaviour
    {
        public const string Entry = "Assets/_Prototypes/protoBplayTesting/protoBplayTesting.unity";
        public const string Maintenance = "Assets/_Prototypes/Level1Maintenance/Level1Maintenance.unity";
        public const string Shaft = "Assets/_Prototypes/Level2Shaft/Level2Shaft.unity";
        public const string Corridor = ExhibitionCutscene.CorridorScenePath;
        public const string Eva = "Assets/_Prototypes/Level4Eva/Level4Eva.unity";
        public const string Exhibition = "Assets/_Prototypes/protoBplayTesting/ArkExhibition.unity";
        public const string Finale = "Assets/_Prototypes/Level6ArkBurn/Level6ArkBurn.unity";
        private bool exhibition, changingScene;
        private readonly HandInputFilter exhibitionHand = new();
        private ArmInputRouter currentArm;
        private ArmInputRouter.InputSource armSource, lastMobileArm;
        private Coroutine pendingTransition;

        public void BeginExhibition() => exhibition = true;

        private void Start()
        {
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
            StartRound();
        }

        private void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            changingScene = false;
            currentArm = null;
            switch (scene.path)
            {
                case Maintenance:
                    var maintenance = FindFirstObjectByType<MaintenanceLevel>();
                    maintenance.Completed += () =>
                    {
                        if (exhibition) PlayCutscene(CutsceneId.CorridorImpact, Shaft);
                        else Load(Shaft);
                    };
                    if (exhibition) BindExhibitionArm(maintenance.Input);
                    break;
                case Shaft:
                    var shaft = FindFirstObjectByType<ShaftLevel>();
                    shaft.Completed += () =>
                    {
                        if (exhibition) StartTransitionAfterVoice("SYS_L2_DONE", 2.2f, 6.0f, () => PlayCutscene(CutsceneId.AirlockDepressurize, Eva));
                        else StartEva();
                    };
                    if (exhibition)
                    {
                        shaft.KeyboardTakeover = armSource == ArmInputRouter.InputSource.KeyboardMouse;
                        shaft.TakeoverChanged += keyboard => armSource = keyboard ? ArmInputRouter.InputSource.KeyboardMouse : lastMobileArm;
                    }
                    break;
                case Eva:
                    var eva = FindFirstObjectByType<EvaLevel>();
                    if (exhibition)
                    {
                        eva.Exhibition = true;
                        eva.Input.SelectSource(armSource);
                        BindExhibitionArm(eva.Input);
                        eva.Completed += () => StartTransitionAfterVoice("SYS_L3_DONE", 2.4f, 6.0f, () => PlayCutscene(CutsceneId.RedAlertDeparture, Finale));
                    }
                    else eva.RestartPlaytest = StartRound;
                    break;
                case Corridor when exhibition && ExhibitionCutscene.IsActive:
                    break;
                case Finale when exhibition:
                    var finale = FindFirstObjectByType<ArkBurnLevel>();
                    finale.arm.SelectSource(armSource);
                    BindExhibitionArm(finale.arm);
                    finale.ReturnToLobby = ReturnToLobby;
                    break;
                default:
                    Destroy(gameObject);
                    break;
            }
        }

        private void BindExhibitionArm(ArmInputRouter arm)
        {
            currentArm = arm;
            arm.UseExhibitionHand(exhibitionHand);
            RememberArm();
            arm.SourceChanged += RememberArm;
        }

        private void RememberArm()
        {
            armSource = currentArm.Source;
            if (armSource != ArmInputRouter.InputSource.KeyboardMouse) lastMobileArm = armSource;
        }

        private void StartRound() => Load(Maintenance);
        private void StartEva() => Load(Eva);

        private void StartFinale() => Load(Finale);

        private void ReturnToLobby()
        {
            CancelPendingTransition();
            ExhibitionCutscene.Cancel();
            NarrativeDirector.StopAll();
            Load(Exhibition);
        }

        private void PlayCutscene(CutsceneId id, string nextScenePath)
        {
            if (changingScene) return;
            CancelPendingTransition();
            changingScene = true;
            ExhibitionCutscene.Start(id, () => Load(nextScenePath));
        }

        private void StartTransitionAfterVoice(string voiceId, float postDelay, float maxWait, System.Action next)
        {
            CancelPendingTransition();
            pendingTransition = StartCoroutine(WaitVoiceThenRun(voiceId, postDelay, maxWait, next));
        }

        private IEnumerator WaitVoiceThenRun(string voiceId, float postDelay, float maxWait, System.Action next)
        {
            float waited = 0f;
            while (NarrativeDirector.IsPlayingId(voiceId) && waited < maxWait)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            if (postDelay > 0f) yield return new WaitForSecondsRealtime(postDelay);
            pendingTransition = null;
            next?.Invoke();
        }

        private void CancelPendingTransition()
        {
            if (pendingTransition == null) return;
            StopCoroutine(pendingTransition);
            pendingTransition = null;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (!exhibition || keyboard == null) return;
            var path = SceneManager.GetActiveScene().path;
            if (keyboard.f10Key.wasPressedThisFrame) ReturnToLobby();
            else if (keyboard.f8Key.wasPressedThisFrame)
            {
                CancelPendingTransition();
                NarrativeDirector.StopAll();
                if (path == Corridor && ExhibitionCutscene.IsActive) ExhibitionCutscene.SkipCurrent();
                else if (path == Maintenance) PlayCutscene(CutsceneId.CorridorImpact, Shaft);
                else if (path == Shaft) PlayCutscene(CutsceneId.AirlockDepressurize, Eva);
                else if (path == Eva) PlayCutscene(CutsceneId.RedAlertDeparture, Finale);
                else if (path == Finale) FindFirstObjectByType<ArkBurnLevel>().SkipToEnding();
            }
        }

        private void Load(string path)
        {
            if (changingScene) return;
            changingScene = true;
            Terminal.Instance?.KeepForNextScene();
            Time.timeScale = 1f;
            SceneManager.LoadScene(path);
        }
    }
}
