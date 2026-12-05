# 终局关 · P1-1 机械释放与主推进控制

主展流 L4，工程目录沿用 `Level6ArkBurn`。保留飞轮、二阶惯性转向、下拉总闸、竖起啮合、60% 右拔限位销、80% 换边配平及全部手机/手势参数。

## 产物

- `Meshes/SM_ArkBurnKit.fbx`：21 个米制模块，驾驶室实际承压舱体、窗框、单块玻璃、贴窗控制台、开关/限位销机构与 SL-1 固定站体、双转子和独立工程架；约 21.1 万三角面（资产唯一网格之和，场景中有复用实例）。
- `Meshes/ark_layout.json`：模块归属、共享外部结构 SHA-256、材料和站体锚点。
- `ArtSource/Level4ArkBurn/L4_ReleaseAndBurn.blend`：独立新 Scene 的可编辑源文件；同时保留整站总装 Scene。`ArtSource` 按根目录规则忽略，需另行同步。
- `docs/space-station/finale_layout.py`：总装与终局共同使用的固定主控舱、释放鞍座及可抛离工程架几何。通信区继续由 `comms_layout.py` 定义。

## 设计

第一分镜为固定主轴旁的机器人检修位，机器人锁在底盘/扶轨上。手轮通过减速齿轮箱带动储能飞轮；飞轮达到阈值触发机械释放，两个可视锁爪撤回，预载分离器把已断开管线的空工程架推向站体外侧。近景护圈、轴承座、齿轮箱、传动管与隔离指示建立操作因果。主承力脊柱不参与抛离。

第二分镜位于前端固定主控舱，使用一整块约 5.0×1.7m 的观测窗、厚边框和周边压圈螺栓，移除三小窗与中间立柱。控制台前沿 Z=-.20m 与窗下缘法兰相接。舱壁、窗、控制台和系统架直接由 `finale_layout.command_parts()` 生成，同时用于总装与 Unity 的驾驶室/结局，位置与尺寸完全相同。旧的大号外壳代理已移除；后部通行颈段连接主轴交通管，四条承力支架将舱体接到主桁架。

总开关含固定外壳、两条滑轨、上下止挡和可下拉把手；安全栓含固定销座、钢制销杆与红色拉环。原白模把手的 Transform 保留，导入子网格补偿其 primitive localScale，避免再次缩小；抓取点、轴向和行程保持原值。总闸、安全栓与推杆采用 L1 的抓取高亮：保留各材质原色，待操作时叠加 `Cyan*(.85*flash)` 的自发光，闪烁曲线为 `0.08+0.92*(0.5+0.5*sin(t*6.5))²`；悬停为 `Hover*.85` 常亮，抓住为橙色 `Grip*.95`。所有材质槽启用发光，结束时还原，不再把整体表面染为青白色或绿色。

机械臂为终局独立的视觉腕部与双指，逻辑抓取点仍由原输入控制。桌前手腕保持在台面上方，重型壳体向机器人方向退让；肘部走台前上方，避免原来偏低的肩部/下垂肘线穿过控制台前板。逐顶点检查二十个桌前姿态不进入台面；共享 L1/L3 机械臂脚本未改动。

手机转向、推进与配平阶段镜头向前移动 2.85m，到控制台和玻璃前方，不再看见控制台。手势总闸和安全栓仍退回原机位；手机转向和配平参数保持原值。投影目标十字仍保持屏幕映射与大小。

总装采用 station XYZ；Unity 站体坐标为 `(-stationY, stationZ, stationX-297)`，双环中心 Z=-222/-167，绕局部 Z 轴反向旋转。释放分镜以 `(253,-17,-12)` 为锚点刚性转换为朝 -stationY 的视线，尺寸和相对位置不做缩放。工程架独立于 `spaceWorld`，以分离推杆方向缓慢向外漂移；切主控舱后隐藏释放分镜。两个分镜的近景尺寸沿用原交互空间，省略实际转场路程。

结局按最新确认的分镜细化为 **迎面接近 → 贴镜掠过 → 跟随远去**。单独的 `ArkBurnEndingShot` 定义镜头：站体从 Z=-26 沿 +Z 飞来，背后地球位于 `(11,-8,-100)`；观察点位于 `(-2.90,.35,0)`，与旋转环最大包络保持约 .5m 净空，近裁面 .035m。48° 镜头先跟随舰首，2.0–3.8 秒平滑把跟随点移至舰尾；站体约 3 秒贴近镜头侧边通过，镜头连续转向，地球留在镜头身后，最后面向纯星空看着四台引擎和整站缩小远去。

演出总长 8.6 秒，白光约 .65 秒内退去，信号噪声从 6.6 秒开始增强，7.6 秒后渐黑并进入标题。精模继续以 `9.2/660` 的展示尺度演出，主关卡米制尺寸不变。此改动仅影响结局镜头和对应的断联节拍，控制台、机械手、高亮及输入不变。

## 重建和应用

仓库根目录：

```powershell
& 'C:/blender-5.2.3-windows-x64/blender.exe' --background --factory-startup --python 'SignalLostUnity/Assets/_Prototypes/Level6ArkBurn/Editor/Art~/build_ark.py'
```

Unity 菜单 **SignalLost / 终局关（方舟转向与点火）/ P1-1 升级终局美术**。原生成白模菜单检测到清单后也自动应用。脚本只替换美术节点，旧交互物体保留，旧占位 Renderer 隐藏。更新材质时不改共享 Corridor 材质；近景高亮逐材质槽叠加，保留各部件原色。

## 验证

```powershell
& 'C:/Program Files/Unity/Hub/Editor/6000.3.27f1/Editor/Unity.exe' -batchmode -quit -projectPath './SignalLostUnity' -executeMethod SignalLost.Prototypes.Level6ArkBurn.Editor.ArkBurnArtValidation.UpgradeAndValidate -logFile './SignalLostUnity/Logs/L4-art.log'
& 'C:/Program Files/Unity/Hub/Editor/6000.3.27f1/Editor/Unity.exe' -batchmode -projectPath './SignalLostUnity' -executeMethod SignalLost.Prototypes.Level6ArkBurn.Editor.ArkBurnArtValidation.ValidatePlayMode -logFile './SignalLostUnity/Logs/L4-play.log'
```

结果位于 `SignalLostUnity/Logs/L4Art/`：`validation.json`、`play-validation.json` 与阶段截图。新增 `08-integrated-cabin.png`（驾驶室接入主轴的外景）、`09-main-switch.png`（主开关）与 `10-console-clean.png`（无 HUD 操作台）、`13/14-arm-*.png`（实际抓握姿态）、`15/16-pin-*-L1.png`（L1 悬停/抓握高亮）。检查玩法参数/抓取枢轴/机位不变、重复升级不叠加、FBX 米制轴向、双环尺度/间距、资产引用、原飞轮容错、分镜切换、向外抛离、锁爪撤回、四喷流、艺术化掠过远去及重置；新增单块窗尺寸、控制台贴窗、把手实际尺寸、安全栓所有材质槽按 L1 四种状态发光、飞行镜头越过控制台和玻璃、整个控制台处于相机后方、驾驶室内外和结局共用相同网格检查。Blender 导出前逐顶点验证总装驾驶室与游戏模块在站体坐标中一致。截图使用运行时临时状态，不保存演出中途姿态。验收不替代展位手机与摄像头手势试玩。
