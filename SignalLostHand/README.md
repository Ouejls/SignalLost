# Signal Lost 手势控制台

实现依据：../protocol/PROTOCOL.md 的「手势端」与本目录 AGENTS.md。
网页负责检测最多两只手、计算几何量和传输；校准、选手、滤波、抓取判断和关卡逻辑都在 Unity。

## 使用

1. 在 Unity 打开 Assets/_Prototypes/Level1Maintenance/Level1Maintenance.unity 并进入 Play。
2. 游戏会用独立 Chrome 配置打开 http://localhost:8765/hand/。
3. 点击「启动摄像头」，允许摄像头访问；在游戏内保持一只手不动 1 秒完成校准。
4. 移动张开的手定位，握拳或捏合抓取，像拧旋钮一样转动手腕。螺栓可松手回位后继续拧。

摄像头画面在本机 Web Worker 中处理，只有协议规定的六个几何量被发送给 Unity。
GPU 不可用或推理长时间未返回时，会退回 CPU 工作线程，连接心跳和页面交互不被推理阻塞。

## 开发与部署

在仓库根目录先执行 git lfs pull，确保模型文件不是 LFS 指针，然后：

    cd SignalLostHand
    npm ci
    npm run dev

开发页地址为 http://127.0.0.1:5173/hand/，Unity 仍需监听 8765。

    npm run build

build 会进行 TypeScript 检查、准备固定版本的 MediaPipe 运行库、构建 Vite 页面，
然后把产物部署到 ../SignalLostUnity/Assets/StreamingAssets/hand/。
模型和 WASM 由 Git LFS 管理；不提交 node_modules、dist、public/wasm 和 test-results。

## 鼠标模拟

http://localhost:8765/hand/?sim=mouse

- 鼠标位置：手掌位置。
- 按住左键：pinch 和 grip 为 1。
- 滚轮向上：逆时针；向下：顺时针，每步 15°。
- Shift：增加一只固定的框外“旁观者”手。数组顺序会交换，用于验证 Unity 没有按数组下标选手。
- 鼠标离开画面：发送空 hands，模拟丢手。

连接地址可用 ?ws=ws://localhost:8765/hand 覆盖。?delegate=cpu 用于兼容性诊断。
这些 URL 参数不增加线上协议字段。

## 检查

    npm test
    npm run typecheck
    npm run test:browser
    npm run test:unity

前两项可以独立执行。浏览器和 Unity 联调检查要求 Unity 正在运行第一关。
浏览器检查使用 Chrome 的假视频设备，不会采集真实摄像头画面。
整关联调检查通过实际 WebSocket 发手势、触摸、陀螺仪和生命周期消息，结果与截图保存在 test-results/。
它会操作当前第一关测试会话，并在结束时进入第二关。

真实设备仍需按协议中的位置、光线和距离要求现场校准；假视频与协议测试不能替代实际手感验收。

## 文件

- src/geometry.ts：21 个关键点到 x/y/size/pinch/grip/roll 的纯函数。
- src/connection.ts：握手、配置、心跳、自动重连。
- src/vision-worker.ts：本地 MediaPipe 推理。
- src/main.ts：摄像头与控制台、帧调度、鼠标模拟。
- scripts/deploy.mjs：只清理上次部署清单中的过期文件，并保留 Unity .meta 对应关系。
- tests/：几何、浏览器与 Unity 实际输入链路检查。
