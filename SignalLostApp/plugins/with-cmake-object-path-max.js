// Windows 构建修复：Android SDK 自带的 CMake 3.22.1 用的是 ninja 1.10，不支持超过 260 字符的路径。
// react-native-svg、react-native-safe-area-context 的 codegen 目标文件路径会把项目绝对路径嵌两遍，
// 光相对部分就超过 260 字符，报 "Filename longer than 260 characters"。
// 设置 CMAKE_OBJECT_PATH_MAX 后，CMake 会把过长的目标文件路径换成 MD5 短名；在 macOS / Linux 上无副作用。
const { withAppBuildGradle } = require('expo/config-plugins');

const MARKER = '// with-cmake-object-path-max';

module.exports = function withCmakeObjectPathMax(config) {
  return withAppBuildGradle(config, (config) => {
    if (!config.modResults.contents.includes(MARKER)) {
      config.modResults.contents += `
${MARKER}
android {
    defaultConfig {
        externalNativeBuild {
            cmake {
                arguments "-DCMAKE_OBJECT_PATH_MAX=240"
            }
        }
    }
}
`;
    }
    return config;
  });
};
