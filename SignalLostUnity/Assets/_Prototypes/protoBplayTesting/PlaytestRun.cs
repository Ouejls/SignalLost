using SignalLost.Core.Arm;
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
        public const string Eva = "Assets/_Prototypes/Level4Eva/Level4Eva.unity";
        public const string Exhibition = "Assets/_Prototypes/protoBplayTesting/ArkExhibition.unity";
        public const string Finale = "Assets/_Prototypes/Level6ArkBurn/Level6ArkBurn.unity";
        private bool exhibition, changingScene;
        private ArmInputRouter currentArm;
        private ArmInputRouter.InputSource armSource, lastMobileArm;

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
                    maintenance.Completed += () => Load(Shaft);
                    currentArm = maintenance.Input;
                    if (exhibition) currentArm.SourceChanged += RememberArm;
                    break;
                case Shaft:
                    var shaft = FindFirstObjectByType<ShaftLevel>();
                    shaft.Completed += StartEva;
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
                        currentArm = eva.Input;
                        currentArm.SelectSource(armSource);
                        currentArm.SourceChanged += RememberArm;
                        eva.Completed += StartFinale;
                    }
                    else eva.RestartPlaytest = StartRound;
                    break;
                case Finale when exhibition:
                    var finale = FindFirstObjectByType<ArkBurnLevel>();
                    finale.arm.SelectSource(armSource);
                    finale.ReturnToLobby = ReturnToLobby;
                    break;
                default:
                    Destroy(gameObject);
                    break;
            }
        }

        private void RememberArm()
        {
            armSource = currentArm.Source;
            if (armSource != ArmInputRouter.InputSource.KeyboardMouse) lastMobileArm = armSource;
        }

        private void StartRound() => Load(Maintenance);
        private void StartEva() => Load(Eva);

        private void StartFinale() => Load(Finale);

        private void ReturnToLobby() => Load(Exhibition);

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (!exhibition || keyboard == null) return;
            var path = SceneManager.GetActiveScene().path;
            if (keyboard.f10Key.wasPressedThisFrame) ReturnToLobby();
            else if (keyboard.f8Key.wasPressedThisFrame)
            {
                if (path == Maintenance) Load(Shaft);
                else if (path == Shaft) StartEva();
                else if (path == Eva) StartFinale();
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
