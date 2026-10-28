# mock-pc

模拟 Unity 端的 WebSocket 服务器，让做手机端的人不开 Unity 也能联调。只实现 [`../PROTOCOL.md`](../PROTOCOL.md) 里写到的内容。默认剧本是元件测试台，`--opening` 跑文档里的「典型时序：开场来电」。

## 运行

需要 Node.js 22 或更高版本。

```bash
cd protocol/mock-pc
npm install
npm start
```

跑开场来电流程而不是元件测试台：

```bash
npm start -- --opening
```

固定配对码（方便测试，配对码为 4 位字母或数字）：

```bash
npm start -- --code K7QX
```

自动选的 IP 不对时（多网卡、开着代理或虚拟机），用 `--host` 指定二维码里的地址：

```bash
npm start -- --host 192.168.1.23
```

启动后终端里会打印二维码（`signallost://connect?host=…&port=8765&code=…`）、IP、端口和配对码。二维码按深色背景的终端绘制，浅色背景的终端里颜色会反过来，可能扫不出来。按 `Ctrl+C` 退出。

## 连接

- **Android 模拟器**：在 App 里手动输入 IP `10.0.2.2`（模拟器访问本机用的地址）和配对码。
- **真机**：手机和电脑连同一个网络（建议手机热点或独立路由器），在 App 里扫码，或手动输入终端里打印的 IP 和配对码。第一次运行时 Windows 防火墙会询问是否允许 Node.js 通信，选「专用网络」。
- **真机走 USB（没有可用的无线网时）**：先运行 `adb reverse tcp:8765 tcp:8765`，再 `npm start -- --host 127.0.0.1`，扫码或手动输入 IP `127.0.0.1`。终端里「不是本机网卡上的地址」的警告可以忽略；拔线重插后要重新运行 `adb reverse`。

## 剧本

**元件测试台（默认）**：握手成功后（`welcome { motionHz: 30 }`）直接下发一屏测试界面 `screen bench`，回传的值合并后按 10Hz 用 `set` 发出：

- 震动：拖「震动强度」滑杆（协议值 0–1）、拨「持续震动」开关、按六个预设按钮或「停止震动」，手机发 `input`，mock-pc 回 `vibrate`。持续震动是 `wave: [[1000, 强度]]`、`repeat: 0`，开着时拖滑杆会用新强度重发；按预设会打断持续震动并把开关关掉。「震动 · 回传」显示最近发出的震动
- 陀螺仪：手机发的 `motion` 换算成角度，显示在「俯仰 β」「横滚 γ」两个表盘和「方位 α」「|g|」两个读数上
- 触摸：在「触摸板」（`pad` 控件）里触摸，手机发 `touch`，「触摸 · 回传」显示阶段、手指 id 和坐标

**开场来电（`npm start -- --opening`）**：文档里的「典型时序：开场来电」

1. 握手成功 → `welcome { motionHz: 0 }`
2. 来电界面 `screen incoming`（一个 `text` 和一个「接听」`button`）+ `vibrate { preset: "ring" }`
3. 收到 `input { w: "answer", v: 1 }` → `vibrate { stop: true }`、`fx { kind: "flash", ms: 300 }`
4. 维护界面 `screen maint` → `set { comms: "例行维护任务已下发" }`、`config { motionHz: 30 }`
5. 之后每秒一条 `set`：氧气表盘缓慢起伏（90 秒一个周期，会穿过 warn 和 crit 阈值），`comms` 追加一行；生命维持指示灯随氧气变化
6. 按「关闭 2 号阀门」→ 用对象补丁把按钮改成灰色，并播 `confirm`

其他行为：

- 校验 `hello` 的配对码和协议版本，不对就回 `error`（`badCode` / `badProto`）并断开
- 同一时间只保留一个终端：新连接握手成功后，旧连接收到 `error { code: "replaced" }` 并被关闭
- 回应 `ping`；6 秒收不到任何消息判定断线
- 终端断线或切到后台时暂停剧本；重连握手成功后按当前阶段重发 `screen` 和全量 `set`
- 未知消息类型、无法解析的 JSON、未知字段：打印警告并忽略，不会崩溃

## 日志

和手机端格式一致，后面附上截断的 `d`：

```
[NET] → screen 2 {"id":"incoming","theme":"incoming",…}
[NET] ← input 5 {"w":"answer","v":1}
[NET] ← motion 1230 ×30/s g=[0.12,-9.71,0.83] r=[0.01,0.02,0.03]
[NET] ← touch 1240 {"id":0,"p":0,"x":0.42,"y":0.77}
[NET] ← touch 移动 1268 ×27/s 最近 #0 0.513,0.640
```

`motion` 和 `touch` 的移动每秒只打印一条摘要（最后一条的序号、这一秒收到的条数和最后一次读数）；`touch` 的按下和抬起照常逐条打印。测试区的回传 `set` 也合并成每秒一条 `[NET] → set 回传 … ×10/s`。

## 文件

- `src/protocol.ts`：所有消息的类型定义，和 `SignalLostApp/src/net/protocol.ts` 保持完全一致
- `src/index.ts`：命令行参数、服务器、握手校验、单连接
- `src/session.ts`：单条连接的收发、心跳超时、日志
- `src/test-bench.ts`：元件测试台（默认剧本）
- `src/script.ts`：开场来电剧本和游戏状态（`--opening`）
- `src/lan.ts`：选择局域网 IPv4
