using UnityEditor;

namespace SignalLost.Editor.Audio
{
    // The bank is small on PC. PCM preserves the loop boundaries and the scheduled cut before ignition.
    internal sealed class StationClipImporter : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/_Core/Audio/Resources/StationAudio/", System.StringComparison.Ordinal) &&
                !assetPath.StartsWith("Assets/_Core/Audio/Resources/Voice/", System.StringComparison.Ordinal)) return;
            var importer = (AudioImporter)assetImporter;
            var settings = importer.defaultSampleSettings;
            settings.loadType = UnityEngine.AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = UnityEngine.AudioCompressionFormat.PCM;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            settings.preloadAudioData = true;
            importer.defaultSampleSettings = settings;
        }
    }
}
