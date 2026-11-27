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

## 展演试玩（前三关＋方舟终局）

打开 Unity 的 **SignalLost → 展演 → 从待机大厅试玩**。手机终端扫码后，点「开始试玩」，依次进入例行检修、竖井接线、舱外维修和方舟转向与点火。结局按 **Enter** 回到大厅，下一位玩家可以沿用手机连接。

要单独试玩终局，选 **SignalLost → 终局关（方舟转向与点火）→ 立即试玩**。持续同向摇小手轮，让重飞轮蓄速抛离桁架。倾斜手机给空间站加速，接近逃逸点时提前反向倾斜刹车，在准星内稳住 1.8 秒。

点火时下拉安全闸，立起手机啮合推杆，再向前压平。推力到 **60%** 会撞上机械限位，这时用右手抓住红销向右拔出。继续压平手机，将偏航光点保持在绿区。**80%** 时喷口偏向翻转，跟着光点换边配平，推满后进入结局。

现场操作按 **H** 显示或收起工作人员提示。

| 操作 | 按键 |
| --- | --- |
| 下一关，终局中直接进入结局演出 | **F8** |
| 从任意关回到扫码大厅 | **F10** |
| 跳过当前机关 | **Shift+K** |
| 切换手势 → 键鼠 → 手机触屏，竖井中切换手机倾斜与方向键 | **Tab** |
| 重新校准 | **C**（第一关机械臂，其余关手机），第三关与终局可用 **Shift+C** 重校机械臂 |

竖井接线开场有 3 秒手机倾斜示意。到达插座阶段后，停留 22 秒或发生三次相互独立的撞管、入槽失败，才会浮现对应的摆动轨迹。舱外维修的展演路线中，挡板预先锁在开启位置，复位模块后直接操作锁定环。每一步遇到困难时，推进器会更容易刹停，机械臂的反推减弱，对准和锁定范围逐步放宽。

终局键鼠模式用左键拖动手轮、安全闸和红销，方向键转向，点火时 **S / ↓** 立起、**W / ↑** 前压、**A / D** 配平。Windows 版从 **SignalLost → 展演 → 构建 Windows 展演版** 导出。

三关短试玩仍从 `protoBplayTesting` 进入，在舱外维修结束。原手动对接、反应堆换棒和旧点火可以通过 **SignalLost → 远航准备** 试玩。

## 第一关：例行检修

在 Unity 打开 Assets/_Prototypes/Level1Maintenance/Level1Maintenance.unity 并进入 Play。
第一关已设为构建入口，完成后会进入竖井关卡并保留手机连接。

- 默认手势控制台：http://localhost:8765/hand/，进入 Play 后自动用 Chrome 打开。
- 右下角「输入设置」可选择手势、手机触摸降级或键鼠调试。
- 操作与验收说明见 [第一关开发与验收](docs/第一关开发与验收.md)。
- 手势网页的开发、构建和测试命令见 [SignalLostHand/README.md](SignalLostHand/README.md)。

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

### Windows 防火墙（开发机，一次性设置）

PC 是服务器，手机主动连进来，Windows 防火墙默认会拦。症状：App 填对了 IP 和端口仍然连不上，而 `adb reverse tcp:8765 tcp:8765` 后连 `127.0.0.1` 能通。

1. 检查有没有遗留的阻止规则：「高级安全 Windows Defender 防火墙 → 入站规则」里找 `Unity 6000.3.xx Editor`。第一次启动 Editor 时防火墙弹窗被取消或没勾某类网络，就会留下一条红色的阻止规则。阻止规则优先于允许规则，但它只在对应的网络类型上生效：公用网络上的阻止可以保留，下面的做法不受它影响
2. 把手机热点（以及 USB 网络共享，如果用的话）标成专用网络：设置 → 网络和 Internet → 点开该网络 → 网络配置文件类型 → 专用。Windows 按网络名分别记住，每个热点设一次
3. 管理员 PowerShell 里加一条只放行 8765 端口、只允许同网段设备的规则（Unity 路径按本机版本改）：

   ```powershell
   New-NetFirewallRule -DisplayName 'SignalLost dev: Unity Editor 8765' -Direction Inbound -Action Allow -Program 'C:\Program Files\Unity\Hub\Editor\6000.3.27f1\Editor\Unity.exe' -Protocol TCP -LocalPort 8765 -RemoteAddress LocalSubnet -Profile Private
   ```

- 升级 Unity 后 `Unity.exe` 路径会变，规则要按新路径重加
- 用 `protocol/mock-pc` 配合真机时，`node.exe` 同理
- 验证：Unity 进入 Play 后，`adb shell "toybox nc -z -w 3 <PC 的 IP> 8765 && echo OK"`。超时既可能是被拦，也可能是端口上没有程序在监听（没进 Play，或端口不对），两种情况看起来一样。先在 PC 上用 `Get-NetTCPConnection -LocalPort 8765` 确认 Unity 在监听，再排查防火墙

## 打包发布（Windows）

打包后的游戏同样要监听 8765 端口等手机连入，防火墙问题会在玩家的电脑上重现。目标是装好就能玩，玩家不用碰防火墙设置。

- **用安装程序加规则（推荐）**：安装程序本来就以管理员权限运行，安装时顺手给游戏 exe 加一条入站规则，卸载时删掉。以 Inno Setup 为例：

  ```
  [Run]
  Filename: "netsh"; Parameters: "advfirewall firewall add rule name=""Signal Lost"" dir=in action=allow program=""{app}\SignalLost.exe"" protocol=TCP localport=8765 remoteip=localsubnet profile=private,public"; Flags: runhidden

  [UninstallRun]
  Filename: "netsh"; Parameters: "advfirewall firewall delete rule name=""Signal Lost"""; Flags: runhidden; RunOnceId: "RemoveFirewallRule"
  ```

  - 要包含 `public`：手机热点第一次连上时 Windows 往往把它识别成公用网络，只放行专用网络的话玩家还得自己改网络类型。用 `localport=8765` + `remoteip=localsubnet` + 限定 exe 把范围收窄：只有同网段设备能连这一个端口
  - 规则绑定的是 exe 的绝对路径：exe 改名或安装目录被移动，规则就失效
  - 在 Terminal 组件上改了端口的话，规则里的端口要一起改
- **不做安装包（直接发 zip）**：游戏 exe 第一次监听端口时，Windows 会弹「允许访问」窗口，必须点允许，而且要勾上当前网络对应的类型（不确定就专用、公用都勾）。点了取消会留下阻止规则，之后再也不弹窗，只能去防火墙设置里删掉。建议在连接界面（`TerminalOverlay`）上写一句提示，告诉玩家这种情况怎么处理
- **发布前自测**：在一台干净的 Windows 上（或先删掉本机针对游戏 exe 的所有规则），用手机热点按玩家流程走一遍：安装 → 启动 → 手机扫码，确认不用碰防火墙就能连上
- 手势网页走 `localhost`，本机回环连接不经过防火墙，不受上面这些影响

## Git

仓库使用 Git LFS 管理图片等二进制文件，克隆前请先运行 `git lfs install`。
