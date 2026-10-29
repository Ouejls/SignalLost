# Signal Lost

单人科幻解谜游戏。PC 上的 Unity 是游戏本体和 WebSocket 服务器；玩家的 Android 手机通过 Expo App 充当"终端"（仪表盘、陀螺仪、触摸、震动）；PC 本机上的手势网页读外接摄像头，驱动机器人的机械臂。

## 目录结构

- `SignalLostUnity/`：Unity 工程（PC 端，服务器，唯一的状态来源）
- `SignalLostApp/`：Expo 手机端（客户端）
- `SignalLostHand/`：手势网页（客户端，MediaPipe，运行在 PC 本机的 Chrome 里）
- `protocol/`：`PROTOCOL.md` 通信协议，以及之后的 mock-pc / mock-phone 模拟器
- `docs/`：策划文档、海报、草图等资料
- 各子目录有自己的 `AGENTS.md`，进入子目录工作时以它为准

## 协议规则

- `protocol/PROTOCOL.md` 是各端通信的唯一依据
- 改协议：先改文档，再同时改涉及的各端
- 不要在任一端自行发明文档里没有的消息类型或字段；需要新消息时先提出修改文档

## 协作规则

- 两个人分别主要负责 Unity 端和 App 端；各自的 agent 只改自己负责的子目录，除非任务明确要求跨端
- 手势部分由负责手势的同学负责：`SignalLostHand/` 整个目录，以及 Unity 端的手势相关代码（机械臂 Arm 模块、`/hand` 连接的处理）
- Unity 的网络层（`SocketServer`、`Protocol.cs`）由两边共用：为 `/hand` 加路由、加静态文件服务这类改动，改之前先和对方确认，不要顺手重构手机那一侧的逻辑
- 不要修改 `docs/` 里的二进制文件（docx、pptx、图片）

## Git

- 提交前先看 `git status`，不要提交 `Library/`、`Temp/`、`node_modules/`、`*.csproj` 等生成内容
- 图片等二进制资源走 Git LFS（规则在根目录 `.gitattributes`）
- 不要 push，除非用户明确要求
