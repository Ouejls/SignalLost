# Signal Lost

单人科幻解谜游戏。PC 上的 Unity 程序是游戏本体，同时作为 WebSocket 服务器；玩家的 Android 手机运行配套的 Expo App，充当飞船的"终端"：显示仪表盘，采集陀螺仪和触摸输入，并按游戏指令震动。两端在同一局域网内通信，协议见 [protocol/PROTOCOL.md](protocol/PROTOCOL.md)。

## 目录结构

```
SignalLost/
├─ SignalLostUnity/   Unity 6.3 工程（PC 端）
├─ SignalLostApp/     Expo / React Native 手机端
├─ protocol/          通信协议文档（两端唯一依据）
└─ docs/              策划文档、海报、草图
```

## PC 端（Unity）

1. 安装 Unity 6.3 LTS（6000.3）
2. Unity Hub → Add → Add project from disk → 选择 `SignalLostUnity/` 文件夹（不是仓库根目录）
3. 首次打开会重新生成 `Library/`，需要等几分钟

## 手机端（Expo）

需要 Node.js、Android SDK（adb），以及一台打开了 USB 调试的 Android 手机。本项目使用 dev build，不能用 Expo Go。

```bash
cd SignalLostApp
npm install
npx expo run:android
```

查看手机日志：`adb logcat`

## 联调

PC 和手机连同一个网络（建议用手机热点或独立路由器，避开校园 Wi‑Fi 的客户端隔离），在手机 App 里扫描游戏画面上的二维码连接。Windows 防火墙需要允许 Unity 在专用网络上通信。

## Git

仓库使用 Git LFS 管理图片等二进制文件，克隆前请先运行 `git lfs install`。
