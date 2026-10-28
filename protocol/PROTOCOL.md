# Signal Lost 通信协议 v1

Oct 27, 2026 · @leo

## 概览

PC 上的 Unity 游戏是服务器和唯一的状态来源；手机上的 Expo App 是“终端”，只负责采集输入、显示仪表盘、执行震动。两端在同一局域网内通过 WebSocket 传 JSON 文本消息。

| 角色 | 技术 | 负责 |
| --- | --- | --- |
| PC（服务端） | Unity 6.3，C# | 游戏逻辑、关卡状态、决定手机显示什么和何时震动 |
| 手机（客户端） | Expo dev build，TypeScript | 陀螺仪与触摸采集、仪表盘渲染、震动播放 |

设计原则：

- **手机不写游戏逻辑**：仪表盘布局、数值、震动都由 PC 下发。改关卡只改 Unity，手机 App 不用重新打包。
- **延迟敏感的交互在手机本地闭环**：如果黑暗关卡里手指滑到哪就震到哪，PC 提前把“触感地图”发给手机，由手机本地计算，不走网络往返。
- **单玩家、单连接**：同一时间只接受一台手机；新连接会顶替旧连接。
- **断线可恢复**：重连后 PC 重发完整状态，手机不需要记住任何东西。

## 连接与发现

手机扫描游戏画面上的二维码连接 PC，地址固定为 `ws://<PC局域网IP>:8765/terminal`。

| 项 | 约定 |
| --- | --- |
| 协议 | WebSocket，文本帧，UTF-8 JSON |
| 端口 | 8765（写在 Unity 配置里，可改） |
| 路径 | `/terminal` |
| 连接数 | 1；新连接顺利握手后，旧连接被关闭 |

二维码内容是一个 URL：

```
signallost://connect?host=192.168.1.23&port=8765&code=K7QX
```

- `host`：PC 的局域网 IPv4，由 Unity 启动时自动取得（多网卡时优先 Wi‑Fi 或热点网卡）
- `code`：4 位随机配对码，每次启动游戏重新生成。手机在 `hello` 里带上，防止连错电脑（演示现场可能有好几组在跑）
- 二维码下方同时显示 IP 和配对码文字，手机提供手动输入作为备用
- 手机成功连接后保存最近一次的地址，重启 App 时先尝试自动重连

网络环境：演示时用手机热点或自带路由器，避开校园 Wi‑Fi 的客户端隔离；Windows 防火墙需放行 Unity 编辑器和打包后的游戏在专用网络上的访问。

## 消息格式

每条消息都是一个 JSON 对象，只有三个顶层字段：

```json
{ "t": "motion", "s": 1024, "d": { "g": [0.12, -9.71, 0.83] } }
```

| 字段 | 类型 | 含义 |
| --- | --- | --- |
| `t` | string | 消息类型，见后文两张消息表 |
| `s` | int | 发送方自增序号，每条连接从 1 开始；用于丢弃乱序的高频数据和排查问题 |
| `d` | object | 消息内容，可省略 |

约定：

- 字段名一律小写驼峰；高频消息（`motion`、`touch`）用短字段名和数组，其余消息用可读的字段名
- 时间一律毫秒（ms），强度、比例一律 0–1 的浮点数，屏幕坐标一律归一化到 0–1（左上角为原点）
- 收到未知的 `t` 或未知字段时忽略并打一条警告日志，不要崩溃；这样一端先加新功能不会弄坏另一端
- 协议版本号只在握手时交换，当前为 `1`；不兼容的改动才升版本

## 握手、心跳与重连

连上后手机先发 `hello`，PC 校验通过回 `welcome` 并紧接着发一次完整状态；之前双方都不发其他消息。

**握手**

```json
// 手机 → PC
{ "t": "hello", "s": 1, "d": {
  "proto": 1,
  "code": "K7QX",
  "device": { "model": "Pixel 7", "os": "android 14", "amplitude": true },
  "screen": { "w": 1080, "h": 2400 }
} }

// PC → 手机
{ "t": "welcome", "s": 1, "d": { "proto": 1, "motionHz": 30, "touchHz": 30 } }
```

- `amplitude`：手机马达是否支持调强度（Android `Vibrator.hasAmplitudeControl()`）。为 `false` 的手机暂不支持：PC 照常发震动，但强度会被系统当作开 / 关
- 配对码错或版本不兼容：PC 回 `error` 后关闭连接

**心跳**

- 手机每 2 秒发 `ping`，`d.t` 为手机本地时间；PC 立即回 `pong`，原样带回 `d.t`
- 手机用 `当前时间 − d.t` 得到往返延迟，显示在调试叠加层上
- 任一方 6 秒没收到任何消息即判定断线

**断线与重连**

- 手机断线后自动重连，间隔 0.5 → 1 → 2 → 4 秒，之后每 5 秒一次；期间屏幕显示“信号丢失”界面（正好呼应标题）
- PC 发现终端断线时暂停游戏并提示玩家；重连握手成功后重发 `screen` 和全量 `set`，再恢复游戏
- 手机切到后台时发 `lifecycle`（见下文），PC 同样暂停

## 手机 → PC 消息

手机只发五类消息：原始传感器数据、触摸、控件操作、前后台状态和心跳。所有解释（重力怎么转、哪个按钮干什么）都在 PC 端做。

| `t` | 频率 | `d` 内容 | 说明 |
| --- | --- | --- | --- |
| `motion` | `motionHz`，默认 30Hz | `{ "g": [x,y,z], "r": [α,β,γ] }` | `g` 含重力的加速度（m/s²），`r` 姿态角（弧度）；原样转发 `expo-sensors` 的 DeviceMotion 读数，不做换算 |
| `touch` | 按下/抬起立即发，移动按 `touchHz` 节流 | `{ "id": 0, "p": 1, "x": 0.42, "y": 0.77 }` | `p`：0 按下、1 移动、2 抬起；只在当前屏幕有触摸区（`screen.touch` 为 `true`，或有 `pad` 控件）时发送，`x`/`y` 是相对触摸区的 0–1 坐标 |
| `input` | 操作时 | `{ "w": "valve2", "v": 1 }` | `w` 为控件 id；`v` 的含义见「仪表盘控件规范」 |
| `lifecycle` | 状态变化时 | `{ "state": "background" }` | `active` 或 `background` |
| `ping` | 每 2 秒 | `{ "t": 1730000000000 }` | 见心跳 |

关于 `motion`：

- 坐标系按 Android 设备坐标原样发送，**换算到 Unity 坐标系、滤波、校准都在 PC 做**。第一周先做一个测试场景：把 `g` 画成一个箭头，翻转手机核对各轴方向和正负号
- “旋转重力”直接用 `g` 的方向即可；`g` 也包含晃动产生的加速度，PC 端做一次低通滤波去抖
- 校准：PC 把玩家按下“校准”控件那一刻的 `g` 记为中立姿态，不需要单独的消息类型
- PC 不需要姿态数据时可以通过 `config` 把 `motionHz` 设为 0 关掉

## PC → 手机 消息

PC 通过 `screen` 决定手机显示什么、用 `set` 更新数值、用 `vibrate` 和 `haptic` 控制触感。

| `t` | 何时发 | `d` 内容 | 说明 |
| --- | --- | --- | --- |
| `welcome` | 握手成功 | 见握手 |  |
| `error` | 出错时 | `{ "code": "badCode", "msg": "..." }` | `code`：`badCode`、`badProto`、`replaced`（被新连接顶替） |
| `pong` | 收到 `ping` | 原样带回 `t` |  |
| `screen` | 进入新关卡、切换界面、重连后 | `{ "id": "maint", "theme": "normal", "widgets": [...], "touch": false }` | 整屏替换；控件定义见「仪表盘控件规范」 |
| `set` | 数值变化时，合并后最多 15Hz | `{ "o2": 0.62, "hullLed": "warn" }` | 控件 id → 新值；一条消息可改多个控件 |
| `vibrate` | 任意时刻 | 见「震动规范」 |  |
| `haptic` | 进入触感关卡时 | 见「震动规范」 | 触感地图，手机本地按手指位置震动 |
| `fx` | 任意时刻 | `{ "kind": "glitch", "ms": 600 }` | 屏幕特效：`glitch`、`flash`、`blackout`、`shake`；`ms` 为 0 表示持续到下一条 `fx` |
| `config` | 需要时 | `{ "motionHz": 0, "touchHz": 60 }` | 只带要改的字段 |

`theme` 控制整体氛围：`normal`、`alert`（红色告警）、`dark`（全黑，只留触摸区）、`incoming`（来电界面）。具体长什么样由手机端自己设计，协议只约定名字。

## 震动规范

震动分两种：`vibrate` 是 PC 说“现在震一下”，`haptic` 是 PC 给手机一张触感地图、由手机按手指位置自己震。

**`vibrate`：三种写法，任选其一**

```json
{ "t": "vibrate", "d": { "preset": "alarm", "prio": 2 } }
{ "t": "vibrate", "d": { "wave": [[80, 1.0], [120, 0], [80, 0.4]], "repeat": -1, "prio": 1 } }
{ "t": "vibrate", "d": { "stop": true } }
```

- `wave`：若干段 `[持续毫秒, 强度 0–1]`，强度 0 即停顿。对应 Android `VibrationEffect.createWaveform(timings, amplitudes, repeat)`，手机按感知曲线把强度换成马达值：0 不震，非 0 至少能感觉到，0.5 约为中等，1 最强（具体曲线由手机端真机调）
- `repeat`：-1 播一次；≥ 0 表示播完后从第几段开始循环，直到收到 `stop` 或更高优先级的震动
- `prio`：0 环境、1 普通（默认）、2 告警。新震动优先级 ≥ 正在播的才打断它，否则丢弃；`stop` 不论优先级一律生效
- 手机用 Kotlin 原生模块播放；马达不能调强度的手机暂不支持（见握手的 `amplitude`）

**预设**（名字写死在协议里，具体波形由手机端真机调）

| `preset` | 用途 | 手感方向 |
| --- | --- | --- |
| `ring` | 开场来电 | 类似手机来电的长震动，循环 |
| `tick` | 控件反馈、旋钮刻度 | 极短、清脆 |
| `confirm` | 操作成功、修复完成 | 两下轻快 |
| `warn` | 数值异常 | 三下中等强度 |
| `alarm` | 严重故障 | 强、急促，循环 |
| `impact` | 站体撞击、爆炸 | 一下重击后衰减 |

**`haptic`：触感地图**

用于黑暗关卡一类“用手摸索”的玩法。手机在手指按下或移动时本地计算强度，延迟只取决于手机自身。

```json
{ "t": "haptic", "d": {
  "base": 0,
  "zones": [
    { "id": "core", "x": 0.5, "y": 0.3, "r": 0.06, "fall": 0.15, "amp": 1.0, "pulse": 0 },
    { "id": "wire", "x": 0.2, "y": 0.7, "r": 0.04, "fall": 0.05, "amp": 0.5, "pulse": 140 }
  ]
} }
```

- 强度：手指在半径 `r` 内为 `amp`，之后在 `fall` 距离内线性降到 0；多个区域重叠取最大值，再与 `base` 取最大
- `pulse`：0 为持续震动；> 0 为按这个毫秒周期一开一关，用来区分不同“材质”
- 距离按屏幕短边归一化，圆形在手机上不会变成椭圆
- 手指抬起即停止震动；`zones` 为空数组即关闭触感地图
- 触感地图生效期间仍照常发 `touch`，PC 自己判断玩家是否在目标区域停留或点击
- `vibrate` 优先级 ≥ 1 时临时盖过触感地图，播完后恢复

## 仪表盘控件规范

仪表盘由 PC 用数据描述、手机按类型渲染，所以做新关卡只需在 Unity 里写一份控件列表。手机固定横屏，把 `widgets` 按顺序排进四列网格，一行排满换下一行，超出一屏时上下滚动。

```json
{ "t": "screen", "d": {
  "id": "maint", "theme": "normal", "touch": false,
  "widgets": [
    { "id": "o2", "type": "gauge", "label": "氧气循环", "unit": "%", "min": 0, "max": 100, "warn": 40, "crit": 20, "value": 82 },
    { "id": "hullLed", "type": "led", "label": "舱体完整性", "value": "ok" },
    { "id": "valve2", "type": "button", "label": "关闭 2 号阀门", "span": 2 },
    { "id": "comms", "type": "log", "label": "通讯", "span": 4, "value": "SL-1 已接入" }
  ]
} }
```

**通用字段**：`id`（必填，全屏唯一）、`type`（必填）、`label`、`span`（占 1–4 列，默认 1）、`value`（初始值）、`enabled`（默认 true）。

| `type` | 显示 | 专有字段 | `value` / `set` | 发出的 `input.v` |
| --- | --- | --- | --- | --- |
| `gauge` | 圆形表盘 | `min` `max` `unit` `warn` `crit` | 数字 | — |
| `bar` | 横向进度条 | 同 `gauge` | 数字 | — |
| `wave` | 滚动波形（示波器） | `min` `max` | 数字，每次 `set` 追加一个点 | — |
| `led` | 指示灯 | — | `off` `ok` `warn` `crit` `blink` | — |
| `text` | 大号读数或标题 | `mono` | 字符串 | — |
| `log` | 滚动日志 | `lines`（保留行数，默认 6） | 字符串，每次 `set` 追加一行 | — |
| `button` | 按钮 | `hold`（是否需要长按，毫秒） | — | 按下 `1`，松开 `0` |
| `switch` | 拨动开关 | — | `true` / `false` | `true` / `false` |
| `slider` | 滑杆 | `steps`（0 为连续） | 0–1 | 0–1，拖动中最多 10Hz，松手时再发一次 |
| `knob` | 旋钮 | `steps` | 0–1 | 同 `slider` |
| `pad` | 触摸板 | — | — | —（触摸时发 `touch`） |

规则：

- `set` 里的值是普通数字、字符串或布尔时，更新 `value`；是对象时，当作属性补丁，例如 `{ "valve2": { "enabled": false, "label": "阀门已卡死" } }`
- 用户操作控件时，手机先在本地立即更新显示并播 `tick`，再发 `input`；PC 若不同意（例如开关卡死），用 `set` 把值改回去
- `enabled: false` 的控件显示为灰色，不发 `input`
- `screen.touch` 为 `true` 时屏幕变成全屏触摸区，不显示控件，开始发 `touch`
- 一屏最多一个触摸区：全屏触摸区（`screen.touch`）和 `pad` 控件二选一
- `pad`：手指在区域内按下才发 `touch`，移出区域后坐标限制在 0–1；`enabled: false` 时不发
- 文字由 PC 下发，手机端不写死任何剧情文案

## 典型时序：开场来电

下面是从启动游戏到进入第一关的完整消息顺序，两端可以拿它做第一个联调测试。

1. PC 启动 WebSocket 服务，屏幕显示二维码和配对码
2. 手机扫码、连接 → `hello`
3. PC → `welcome { motionHz: 0 }`（开场不需要姿态数据）
4. PC → `screen { id: "incoming", theme: "incoming" }`，控件为一个 `text`（“未知来电 · SL-1”）和一个 `button`（“接听”）
5. PC → `vibrate { preset: "ring", prio: 1 }`，循环响铃
6. 玩家按下接听 → `input { w: "answer", v: 1 }`
7. PC → `vibrate { stop: true }`、`fx { kind: "flash", ms: 300 }`
8. PC → `screen { id: "maint", theme: "normal" }`，带上第一关的仪表和 `log`
9. PC → `set { comms: "例行维护任务已下发" }`、`config { motionHz: 30 }`，手机开始发 `motion`，进入正式游戏

之后每一关都是同样的套路：一条 `screen` 切界面，若干 `set` 和 `vibrate` 推进剧情，玩家通过 `input`、`motion`、`touch` 回应。

## 实现约定与开发工具

这份文档是唯一的协议来源：导出为 Markdown 放进仓库，两端的 agent 都对着它写代码；要改协议，先改文档，再改两端。

**仓库结构（建议）**

- `SignalLostUnity/`：SignalLost Unity 工程
- `SignalLostApp/`：Expo 手机端
- `protocol/`：本文档的 `PROTOCOL.md` 和两个模拟器

**Unity 端**

- 用一个 C# WebSocket 服务器库（例如 websocket-sharp 的 `WebSocketServer`），只在 Windows 上跑，不涉及移动端编译
- 网络回调在后台线程：收到的消息先放进 `ConcurrentQueue`，在 `Update()` 里取出处理；**不要在回调里直接调 Unity API**
- JSON 用 Newtonsoft（`com.unity.nuget.newtonsoft-json`），因为 `JsonUtility` 处理不了动态的 `d` 和嵌套数组
- 所有消息类型集中在一个 `Protocol.cs`，对外暴露 `Terminal.Vibrate(...)`、`Terminal.Set(...)` 这样的方法，关卡代码不直接拼 JSON

**手机端**

- 所有消息的 TypeScript 类型集中在 `protocol.ts`
- 传感器、触摸的节流在发送层统一做，不分散在各个组件里
- 用 `expo-keep-awake` 保持屏幕常亮

**模拟器（第一周就做，让两端能并行开发）**

| 工具 | 做什么 | 谁用 |
| --- | --- | --- |
| `mock-pc` | Node 脚本，启动一个同协议的 WebSocket 服务器，按剧本发 `screen` / `set` / `vibrate`，打印收到的消息 | 做手机端的人，不用开 Unity |
| `mock-phone` | Node 脚本，连上 PC 发假的 `motion`、`input`、`touch`，打印收到的消息 | 做 Unity 端的人，不用拿手机 |

**调试**

- 两端都做一个可开关的调试叠加层：连接状态、往返延迟、最近 20 条收发消息
- 日志统一格式 `[NET] → t s` / `[NET] ← t s`，方便对照两端日志，也方便丢给 agent 分析；高频的 `motion` 只每秒打一条摘要
