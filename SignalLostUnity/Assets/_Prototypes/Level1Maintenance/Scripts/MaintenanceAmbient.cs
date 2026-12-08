using SignalLost.Core.Audio;
using UnityEngine;

namespace SignalLost.Prototypes.Level1Maintenance
{
    public sealed class MaintenanceAmbient : MonoBehaviour
    {
        private MaintenanceLevel level;
        private void Awake() => level = GetComponent<MaintenanceLevel>();

        private void Update()
        {
            bool powered = level != null && level.Current >= MaintenanceLevel.Stage.PowerUp;
            StationAudio.Drive(StationCue.Cabin, powered ? .23f : .16f, powered ? 1.07f : .88f, -.19f, true);
        }
    }
}
