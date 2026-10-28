const path = require('node:path');
const { getDefaultConfig } = require('expo/metro-config');

const config = getDefaultConfig(__dirname);

function escapeRegExp(text) {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

// 原生构建产物不需要 Metro 看：Gradle 编译时会往这些目录写成千上万个文件，
// 文件监听被拖住后 Metro 会卡死（请求不响应，Ctrl-C 也退不掉）
const nativeBuildOutputs = [
  // App 自己的原生工程（CNG 生成，整个都不需要）
  new RegExp(`^${escapeRegExp(path.join(__dirname, 'android'))}[\\\\/]`),
  // 依赖库和本地模块的 Gradle / CMake 构建目录
  /[\\/]android[\\/](build|\.cxx|\.gradle)[\\/]/,
];

config.resolver.blockList = [...[].concat(config.resolver.blockList ?? []), ...nativeBuildOutputs];

module.exports = config;
