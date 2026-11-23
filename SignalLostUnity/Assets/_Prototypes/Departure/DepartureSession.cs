using SignalLost.Prototypes.PhoneTerminal;
using UnityEngine;

namespace SignalLost.Prototypes.Departure
{
    // Each scene can start on its own. When arriving with a paired terminal,
    // keep its server, hand transport and connection overlay together.
    [DefaultExecutionOrder(-200)]
    public sealed class DepartureSession : MonoBehaviour
    {
        private void Awake()
        {
            if (Terminal.Instance == null || Terminal.Instance.gameObject == gameObject) return;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
