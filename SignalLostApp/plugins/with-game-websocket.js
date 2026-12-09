const { AndroidConfig, withAndroidManifest } = require('expo/config-plugins');

module.exports = function withGameWebSocket(config) {
  return withAndroidManifest(config, (config) => {
    // The Unity game advertises ws:// on the current Wi-Fi address, which changes with the hotspot.
    const application = AndroidConfig.Manifest.getMainApplicationOrThrow(config.modResults);
    application.$['android:usesCleartextTraffic'] = 'true';
    return config;
  });
};
