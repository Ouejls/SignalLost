using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SignalLost.Prototypes.Departure
{
    // Each scene can start on its own. When arriving with a paired terminal,
    // keep its server, hand transport and connection overlay together.
    [DefaultExecutionOrder(-200)]
    public sealed class DepartureSession : MonoBehaviour
    {
        public static bool KeyboardMode { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetInputMode() => KeyboardMode = false;

        public static void Load(string scene)
        {
            Terminal.Instance?.KeepForNextScene();
            SceneManager.LoadScene(scene);
        }

        private void Awake()
        {
            if (Terminal.Instance == null || Terminal.Instance.gameObject == gameObject) return;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
