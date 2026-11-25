using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.Level4Eva;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SignalLost.Prototypes.ProtoB
{
    public sealed class PlaytestRun : MonoBehaviour
    {
        public const string Entry = "Assets/_Prototypes/protoBplayTesting/protoBplayTesting.unity";
        public const string Maintenance = "Assets/_Prototypes/Level1Maintenance/Level1Maintenance.unity";
        public const string Shaft = "Assets/_Prototypes/Level2Shaft/Level2Shaft.unity";
        public const string Eva = "Assets/_Prototypes/Level4Eva/Level4Eva.unity";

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
                    FindFirstObjectByType<EvaLevel>().RestartPlaytest = StartRound;
                    break;
                default:
                    Destroy(gameObject);
                    break;
            }
        }

        private void StartRound() => Load(Maintenance);
        private void StartEva() => Load(Eva);

        private static void Load(string path)
        {
            Terminal.Instance?.KeepForNextScene();
            Time.timeScale = 1f;
            SceneManager.LoadScene(path);
        }
    }
}
