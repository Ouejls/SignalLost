# SignalLostHand（手势端）

PC 本机 Chrome 里运行的网页：用 MediaPipe 读外接摄像头，把手部几何量通过 WebSocket 发给 Unity，驱动机器人的机械臂。通用规则见仓库根目录 `AGENTS.md`，协议见 `../protocol/PROTOCOL.md` 的「手势端」一节。

## 环境

- Vite + TypeScript，Node 用 LTS 版本
- 手部识别：`@mediapipe/tasks-vision` 的 `HandLandmarker`，`runningMode: "VIDEO"`，`numHands: 2`
- 目标浏览器：桌面版 Chrome；摄像头为外接 USB 摄像头，放在大屏下方正对坐着的玩家

## 职责边界

- 只做两件事：对每只检测到的手，从关键点算出 `x`、`y`、`size`、`pinch`、`grip`、`roll`，按协议放进 `hands` 数组发给 Unity
- 不挑选手、不做校准、不做平滑、阈值、“抓 / 拧”判断，这些都在 Unity 的机械臂模块里做
- 不在页面里写任何剧情、关卡相关的东西
- 不要自行增加协议里没有的消息或字段；需要时先提出修改 `PROTOCOL.md`

## 代码约定

- 所有消息类型集中在 `src/protocol.ts`
- 几何量的计算放在独立的纯函数模块里（输入 21 个关键点，输出几何量），方便单独测试
- 连接地址默认 `ws://localhost:8765/hand`，可用 URL 参数 `?ws=` 覆盖
- 鼠标模拟模式 `?sim=mouse`：不开摄像头，模拟一只手：鼠标位置当手掌位置，按住左键 `pinch` 为 1，滚轮改变 `roll`；按住 Shift 时额外模拟一只固定位置的“旁观者”手，用来测 Unity 的选手逻辑
- 调试叠加层（`config.debug` 控制）：摄像头画面、手部骨架、当前几何量数值、连接状态、往返延迟、帧率
- 摄像头打不开（被占用、未授权）时在页面上显示原因，并每 2 秒重试
- 日志格式与其他端一致：`[NET] → t s` / `[NET] ← t s`；高频的 `hand` 只每秒打一条摘要

## 构建与部署

- 开发：`npm run dev`，同时开着 Unity（或用鼠标模拟模式先单独调页面）
- 打包：`npm run build`，把 `dist/` 的内容复制到 `../SignalLostUnity/Assets/StreamingAssets/hand/`；Vite 的 `base` 设为 `/hand/`
- 部署方式（双屏、Chrome 启动参数等）见 `PROTOCOL.md`「手势端 · 部署」
- 不要提交 `node_modules/`、`dist/`
