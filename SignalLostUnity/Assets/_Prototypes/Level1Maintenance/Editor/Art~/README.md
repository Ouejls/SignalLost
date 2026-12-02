# L1 与共享第一人称机械臂 · P1-1

依据 `docs/展演冲刺规划.md` P1-1、`docs/关卡设计.md` 第 1 节和 `docs/Signal_Lost_Visual_Design_Brief.md` v0.2。

## 重建

在仓库根目录运行，Blender 路径按本机调整：

```powershell
& 'C:/blender-5.2.3-windows-x64/blender.exe' --background --factory-startup --python 'SignalLostUnity/Assets/_Prototypes/Level1Maintenance/Editor/Art~/build_maintenance.py'
```

生成：

- `ArtSource/Level1Maintenance/L1_Maintenance.blend`：米制可编辑源场景，按仓库规则忽略，需单独同步；本目录 Python 是纳入版本管理的制作源。
- `Level1Maintenance/Meshes/SM_MaintenanceKit.fbx`：12 个检修设备共享网格。
- `_Core/Art/FirstPersonArm/Meshes/SM_FirstPersonArm.fbx`：7 个机械臂共享网格。
- `Level1Maintenance/Meshes/maintenance_layout.json`：交互节点、部件角色、米制原点与摆放清单。

Unity 菜单 `SignalLost / 第一关 / P1-1 升级精模` 升级现有 L1 并保存。原有 `生成检修舱` 在搭好玩法骨架后也会应用精模。升级保留场景 GUID，重复执行替换本次生成的视觉层。

## 设备与交互

- 配电柜采用有厚度的开放壳体、密封框、安装导轨、汇流排和固定件；盖板仍绕原左侧铰链开启 105°。
- A/B/C 使用相同的可抽换模块网格：正面可抓握把手、后部散热片与四针接口、橙色防呆键和独立状态灯。故障 B 没有特殊外观，以保留诊断玩法。
- 三颗螺栓具有真实凹入六角驱动孔、法兰、金属杆和螺纹环；沿原节点转动、退出、掉落。
- 工作台有承力脚架、落地垫、托盘区和安全边条；备件架有托板、导轨和支架。
- 原白模渲染器关闭，碰撞体、刚体、抓取范围、拾取阈值、旋拧判定、插槽与初始角度保留。原有世界文字与插入方向虚影继续使用。
- `MaintenancePart` 的把手高亮、主体高亮和状态灯数组重新指向精模；原玩法代码不需要知道 FBX 内部结构。
- 共享材质按 FBX 实际材质名映射至 Corridor 原材质，不依赖子网格顺序。仅增加共享凹槽材质 `M_Maintenance_Recess`，不修改 Corridor 材质。

## 机械臂复用

生成的 `_Core/Art/FirstPersonArm/FirstPersonManipulator.prefab` 包含完整的双指爪、腕部法兰、旋转关节、两段伸缩执行器与线缆。它只提供视觉表现，不读取网络，不增加刚体或碰撞。

`FirstPersonArmVisual` 的 `target` 是末端执行器。其他关卡实例化 prefab 后，把末端位置/旋转与双指局部位置接入自己的表现更新即可。`leftFinger` / `rightFinger` 的 X 从 ±0.14m 收至 ±0.07m，Y=0、Z=0.1m。夹爪本地 +Z 指向操作物；后部腕部接口在 `(0,0,-0.39)`。两段执行器本地 +Z 为长度轴，关节独立不随长度缩放。`anchor` 是 prefab 根坐标中的安装点；根节点保持单位缩放。

L1 由原 `MaintenanceLevel.UpdateGripper` 驱动末端和爪指，`LateUpdate` 更新连杆。伸缩臂在下方弯折，跟随整个工作范围和手腕旋转。没有增加人类呼吸晃动、骨骼动画或新输入消息。其他关卡没有在本任务内更换模型。

## 验证

```powershell
& 'C:/Program Files/Unity/Hub/Editor/6000.3.27f1/Editor/Unity.exe' -batchmode -quit -projectPath './SignalLostUnity' -executeMethod SignalLost.Prototypes.Level1Maintenance.Editor.MaintenanceArtValidation.UpgradeAndValidate -logFile './SignalLostUnity/Logs/L1-art.log'
```

输出位于忽略目录 `SignalLostUnity/Logs/L1Art/`：JSON 验收结果与关盖、开盖、抽件、上电、模块／螺栓／机械臂近景的实际 URP 渲染。

检查玩法与物理参数保持、重复升级无叠加、米制轴向、七个部件的高亮/灯引用、螺栓正反旋与退出、20 组工作区边界/腕部旋转组合、prefab 内部引用。测试拍摄姿态不保存进交付场景。摄像头手势识别与手机真机手感仍需展位设备验收。

真实 Play 模式验收（工作人员键鼠回退流程）：

```powershell
& 'C:/Program Files/Unity/Hub/Editor/6000.3.27f1/Editor/Unity.exe' -batchmode -projectPath './SignalLostUnity' -executeMethod SignalLost.Prototypes.Level1Maintenance.Editor.MaintenanceArtValidation.ValidatePlayMode -logFile './SignalLostUnity/Logs/L1-play.log'
```

该命令不加 `-quit`，完成后自动退出。`play-validation.json` 记录逐材质槽的实际自发光高亮、三颗螺栓、105° 开盖动画、换件上电及整关复位结果，并输出带 HUD 的运行画面。本机检查均通过；Unity 6000.3 的批处理启动搜索索引抛出一次 `UnityEditor.Search.SearchDatabase` 越界诊断，单独记录在 `editorSearchDiagnostics`，游戏代码错误为零。

当前导出 19 个共享模块，设备与机械臂的精模实例合计约 9.94 万三角面；检修站保留 14 个原碰撞体，机械臂不增加碰撞。实际展位帧率需在目标电脑确认。

## L1 高亮与灯光亮度

`MaintenanceLighting` 在升级精模时生成并绑定 L1 专用的 `MaintenanceVolume.asset` 和三份灯管材质，不改 Corridor 原材质或其他关卡。Bloom 强度由 0.35 降至 0.15，阈值为 1.2，输入上限为 4；对比度由 +10 降至 +6，曝光保持 0。白色灯面自发光峰值为 1.8，隐藏灯带为 2.2；顶灯强度从 11 调至 8.5。

工作灯的待机／上电亮度统一使用 `MaintenanceLevel.WorkLightIdleIntensity`（1.5）和 `WorkLightPoweredIntensity`（3.5），场景生成、运行、复位与验收都引用同一组常量。提示保留原有闪烁频率和青／橙语义，降低自发光峰值，状态灯不再向白色提亮；主体高亮仍保留金属阴影和倒角。插入方向虚影同步减弱。

Play 验收另输出 `11-play-highlight-peak.png`，检查最亮的提示状态以及各材质槽的自发光上限。原版截图保留在忽略目录 `Logs/L1ArtBeforeLighting/` 供对照。

FBX 按根 `.gitattributes` 使用 Git LFS；生成的 `.meta` 与资产一同保留。
