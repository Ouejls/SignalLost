# SignalLostUnity（PC 端）

Unity 工程，游戏本体 + WebSocket 服务器。通用规则见仓库根目录 `AGENTS.md`，协议见 `../protocol/PROTOCOL.md`。

## 环境

- Unity 6.3 LTS（6000.3），Windows 11
- 可用 Unity CLI（例如 batchmode 跑编译、测试或 Editor 脚本）

## 目录结构

- `Assets/_Prototypes/<原型名>/`：每个原型一个文件夹，场景、脚本、素材都放在里面，命名空间 `SignalLost.Prototypes.<原型名>`
- `Assets/_Core/`：真正确定要用的东西再从原型里迁过来，命名空间 `SignalLost.Core`

## 资源编辑

- 场景、prefab、材质等 YAML 资源尽量不要手写编辑；需要批量改动时写 Editor 脚本
- 新建、移动、重命名、删除资源时，`.meta` 文件要一起处理（GUID 不能丢）
- `Library/`、`Temp/`、`Logs/`、`UserSettings/`、`*.csproj`、`*.slnx` 是生成文件，不要提交

## 网络

- 网络回调在后台线程：收到的消息放进 `ConcurrentQueue`，在 `Update()` 里取出处理；不要在回调里调用任何 Unity API
- JSON 用 Newtonsoft（`com.unity.nuget.newtonsoft-json`），不用 `JsonUtility`
- 所有消息类型集中在 `Protocol.cs`；关卡代码通过 `Terminal.Set(...)`、`Terminal.Vibrate(...)` 这类封装发送，不直接拼 JSON
- 日志格式：发送 `[NET] → t s`，接收 `[NET] ← t s`；高频的 `motion` 只每秒打一条摘要
- 手机连不上但 `adb reverse` 能通，多半是 Windows 防火墙；开发机设置和打包时的放行方案见根目录 `README.md`「Windows 防火墙」「打包发布」
