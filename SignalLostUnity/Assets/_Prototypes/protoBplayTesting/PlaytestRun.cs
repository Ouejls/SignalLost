using SignalLost.Core.Arm;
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
        private bool exhibition;
        private ArmInputRouter.InputSource armSource;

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
            switch (scene.path)
            {
                case Maintenance:
                    break; // The maintenance level already continues to the shaft.
                case Shaft:
                    FindFirstObjectByType<ShaftLevel>().Completed += StartEva;
                    break;
                case Eva:
                    var eva = FindFirstObjectByType<EvaLevel>();
                    if (exhibition) eva.Completed += StartFinale;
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

        private void StartRound() => Load(Maintenance);
        private void StartEva() => Load(Eva);

        private void StartFinale()
        {
            var eva = FindFirstObjectByType<EvaLevel>();
            if (eva != null) armSource = eva.Input.Source;
            Load(Finale);
        }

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
            }
        }

        private static void Load(string path)
        {
            Terminal.Instance?.KeepForNextScene();
            Time.timeScale = 1f;
            SceneManager.LoadScene(path);
        }
    }
}
