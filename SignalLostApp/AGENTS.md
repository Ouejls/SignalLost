# SignalLostApp（手机端）

Expo（React Native）App，作为游戏的"终端"。通用规则见仓库根目录 `AGENTS.md`，协议见 `../protocol/PROTOCOL.md`。

## 环境

- Expo dev build，不用 Expo Go（有原生震动模块）
- TypeScript，目标设备 Android
- Expo 每个 SDK 都有破坏性改动：写 Expo / RN API 前先看 `package.json` 里 `expo` 的主版本，查对应版本文档 `https://docs.expo.dev/versions/v<major>.0.0/`，不要凭记忆
- 加依赖用 `npx expo install <package>`，不要直接 `npm install <package>`
- `android/`、`ios/` 由 CNG 生成，不手改、不提交；原生配置写在 `app.json` 或 config plugin 里
- 原生模块用 Expo Modules API 写在 `modules/` 目录，不要放进 `android/`

## 构建与调试

- 构建运行：`npx expo run:android`
- 看日志：`adb logcat`
- 依赖或配置有问题：`npx expo-doctor`

## 代码约定

- 所有消息类型集中在 `protocol.ts`
- 传感器和触摸的节流统一在发送层做，不分散在各个组件里
- 手机端不写游戏逻辑和剧情文案：显示什么、何时震动都由 PC 下发
- 震动用原生模块 `modules/vibrator`（Kotlin，`VibrationEffect.createWaveform`）；协议强度 0–1 按 `src/vibration/presets.ts` 里的曲线换成马达值 0–255。不能调强度的手机暂不支持
- 用 `expo-keep-awake` 保持屏幕常亮
- 日志格式与 PC 端一致：`[NET] → t s` / `[NET] ← t s`
