# Signal Lost

单人科幻解谜游戏。PC 上的 Unity 是游戏本体和 WebSocket 服务器；玩家的 Android 手机通过 Expo App 充当"终端"（仪表盘、陀螺仪、触摸、震动）。

## 目录结构

- `SignalLostUnity/`：Unity 工程（PC 端，服务器，唯一的状态来源）
- `SignalLostApp/`：Expo 手机端（客户端）
- `protocol/`：`PROTOCOL.md` 通信协议，以及之后的 mock-pc / mock-phone 模拟器
- `docs/`：策划文档、海报、草图等资料
- 各子目录有自己的 `AGENTS.md`，进入子目录工作时以它为准

## 协议规则

- `protocol/PROTOCOL.md` 是两端通信的唯一依据
- 改协议：先改文档，再同时改两端
- 不要在任一端自行发明文档里没有的消息类型或字段；需要新消息时先提出修改文档

## 协作规则

- 两个人分别主要负责 Unity 端和 App 端；各自的 agent 只改自己负责的子目录，除非任务明确要求跨端
- 不要修改 `docs/` 里的二进制文件（docx、pptx、图片）

## Git

- 提交前先看 `git status`，不要提交 `Library/`、`Temp/`、`node_modules/`、`*.csproj` 等生成内容
- 图片等二进制资源走 Git LFS（规则在根目录 `.gitattributes`）
- 不要 push，除非用户明确要求
