# L3 舱外通信维修 · P1-1 美术

按 `docs/空间站设定与结构.md` 的 SL-1 固定通信模块位置制作。原型目录仍保留 `Level4Eva`，对应展演 L3。

## 产物与重建

在仓库根目录运行：

```powershell
& 'C:/blender-5.2.3-windows-x64/blender.exe' --background --factory-startup --python 'SignalLostUnity/Assets/_Prototypes/Level4Eva/Editor/Art~/build_eva.py'
```

- `Meshes/SM_EvaKit.fbx`：82 个模块，包括主干检修柜、短安装鞋、保护总管、全尺寸备用 B 收纳舱、双片舱盖、伸缩桅杆、前伸臂、12 瓣反射面、回转云台、工作灯及完整站体。二进制按根目录规则走 Git LFS。
- `Meshes/eva_layout.json`：米制位置、角色/状态灯绑定和旋转环原点。
- `ArtSource/Level3Eva/L3_Communications.blend`：可编辑组装源文件，按项目规则被 Git 忽略，需要单独同步。
- `ArtSource/Level3Eva/geometry.json`：导出几何统计。

背景使用新建的 SL-1 概念站体，没有复用 Corridor 舱外网格。站体基础坐标映射为 `(站体X-218, 站体Z-10, 站体Y+10)`。两个居住环以自身中心为原点烘焙，环平面位于局部 YZ，法线为局部 X；转动使用基准朝向乘局部 X 轴旋转，父级的取景朝向不会造成翻滚。导出前必须切到载入的站体 Scene 并更新依赖图，再读取世界矩阵；脚本和 Unity 验收都检查环的薄轴与直径，防止未求值的平移/旋转被错误烘焙。

L3 导入完整 SL-1，保留 660m 全长、346m 环外径、55m 双环中心距和其他关卡位置。维修锚点降到主脊柱侧上方 `(218,-10,10)`，整站仅绕该点统一偏转 65°。柜体用短安装鞋直接固定在主脊柱，天线鞍座贴合主干上弦杆；独立维修平台、格栅通道、长支柱和高架气闸通道均移除。

通信区只保留两台大天线：左侧 A 的缺损反射面和弯曲馈源保持；右侧改为同样 34m 的备用 B，原第三台小备用 C 删除。B 采用 12 瓣反射面，折叠进全尺寸收纳舱。`comms_layout.py` 同时提供总装与 L3 的固定件和可动件几何；导入时排除 `l3_replaceable`，再接入同坐标的精细/可动资产，右侧不再重复保留静态大碟。共享文件 SHA-256、版本和每个替换顶点的坐标均检查一致；折叠分瓣按真实顶点验证收纳净空。

地球和星空沿用既有天空。镜头 65°、近景面板的抓取位置、行程、输入和推进参数保持不变。

若概念源文件不存在或早于共享布局/总装脚本，会通过已追踪的 `docs/space-station/build_station.py` 自动重建；版本和共享文件 SHA-256 必须一致，所有替换顶点通过坐标往返一致性检查。

共享机械臂直接使用已有 `FirstPersonArm` 资产，只在 L3 中绑定视觉目标和肩部锚点。克隆的 L3 Volume 及外部材质均位于本关目录，不改 Corridor 材质或后处理。

## 应用

Unity 菜单 **SignalLost / 关卡 3 / P1-1 升级舱外美术** 升级并保存现有场景。原白模生成菜单在有导出清单时也会自动应用美术。

旧白模网格隐藏；原枢轴、抓取点、行程、拾取半径、面板正面深度与飞行/反作用参数不变。站体固定部分、旋转环、柜体、收纳舱和可动天线增加 MeshCollider，保留环孔和桁架间隙。`EvaRobot` 仍自行积分运动，通过半径 0.35m 的球体扫掠阻挡推进、反作用、绕抓握点旋转及机械臂限位纠正，并保留沿面的滑动；不增加刚体、吸附或自动回正。不更改协议或手机 App。展演与开发模式都保留弹性释放挡板，不能跳过该关的天线出舱步骤。

`EvaStructure` 的主体提示按材质槽缓存与还原，防止高亮结束后抹掉一个网格中的橙漆、金属和凹槽色。抓取把手、状态灯、12 盏进度灯分别绑定。旋转卡口与滑动天线主轴继续共用同一把手；旋钮状态灯随盖板移动。

`EvaArtPresentation` 按备用天线的真实启用顺序表现：

| 操作 | 外部结果 |
| --- | --- |
| 旋钮、盖板 | 打开柜内机械检修通道，不启动天线 |
| 电源滑块到位 | 约 1.15 秒启动柜顶灯带、区域工作灯和收纳舱母线灯，结束低功耗状态 |
| 弹性挡板推到头并锁定 | 舱盖向外下翻，折叠的大天线 B 沿桅杆升出 20m，在末段前伸 4m 留出净空；约 3 秒的展演动画完成 |
| 锁定环从 0° 转到 360° | 12 瓣反射面随进度从折叠逐步展开至 34m；此步骤明确保留连续机械传动 |
| 主轴滑入卡口 | 馈源接头归位，不提前校准 |
| 卡口锁死 | 展开完成后，云台用 2.6 秒扫描、转动并校准指向，完成后链路灯转绿 |

区域上电后视频仍来自低带宽应急链路。`EvaLevel` 等待天线 `LinkReady` 及噪点恢复，再触发完成/切关；校准时手机状态仍显示校准中。校准和链路恢复只来自右侧备用 B；左侧 A 不会因为备用启用而自动修复。

暂停冻结动画，整关重置恢复低功耗、收纳、未展开、未校准状态。双环继续正确自转，中远景不添加交互碰撞。`Exhibition` 不再预先完成挡板或绕过该步骤；工作人员跳步也按同样的顺序推进。

## 验收

```powershell
& 'C:/Program Files/Unity/Hub/Editor/6000.3.27f1/Editor/Unity.exe' -batchmode -quit -projectPath './SignalLostUnity' -executeMethod SignalLost.Prototypes.Level4Eva.Editor.EvaArtValidation.UpgradeAndValidate -logFile './SignalLostUnity/Logs/L3-art.log'
```

Play 验收自行退出，不传 `-quit`：

```powershell
& 'C:/Program Files/Unity/Hub/Editor/6000.3.27f1/Editor/Unity.exe' -batchmode -projectPath './SignalLostUnity' -executeMethod SignalLost.Prototypes.Level4Eva.Editor.EvaArtValidation.ValidatePlayMode -logFile './SignalLostUnity/Logs/L3-play.log'
```

`Logs/L3Art/validation.json` 与 `play-validation.json` 保存结果。编辑器 URP 截图覆盖低功耗、柜门打开、区域上电、天线伸出、半展开、全展开、校准完成、环转动、贴主干通信区全貌与整站总览；Play 截图覆盖实际 HUD 和全套启用过程。用户工程打开时，在 `Temp/L3LayoutValidationProject` 中复制 Assets/Packages/ProjectSettings 后运行验收，完成后回填场景，保留 `.meta`。

检查包括重复应用不叠加、交互参数不变与 65° 镜头、FBX 米制/轴向、八个结构的前进/完成/复位、材质槽高亮还原、共用把手、12 盏进度灯、12 个机械臂边界姿态、资产引用及实际站体碰撞。新增五个旋转相位的法线/中心恒定检查、完整站体尺寸、相对位置、共享通信模块来源与主干面板安装检查，以及未上电不伸出、挡板未锁不伸出、环角与展开比例、卡口未锁不校准、校准前不清晰、不提前通关、暂停和低功耗重置检查；碰撞覆盖大位移防穿透、贴墙滑动、推进停止及速度消除、绕抓握点旋转、机械臂纠正、真实舱壁命中与环孔保持可通行。当前约 22.4 万三角面、100 个启用 MeshRenderer。场景及 Play 检查已通过。截图拍摄和机构推进均为临时状态，不写回场景。自动检查不替代展位电脑上的手机/手势真机试玩。

若共享 FBX 或天空贴图仍是 Git LFS 指针，先恢复 LFS 文件再导入，不能以空模型完成验收。真空音效解释见空间站设定；本次不替换声音资源。
