# TrainCrew CCTV

为 **TRAIN CREW** ワンマン（单人运转）模式设计的站台监控伴生工具。

在列车停靠站台时，于车厢侧上方生成三路虚拟摄像头，通过 HTTP 以 MJPEG 形式提供实时画面，
便于确认**关门后是否有人被夹**——这正是单司机运转时最需要目视确认、却又最难兼顾的位置。

> 本项目不修改游戏本体，不读取或改写官方 `TrainCrewInput.dll`，仅通过 BepInEx 插件读取
> 公开的运行时状态并在内存中渲染画面。

## 二次创作声明 / 二次創作である事の明記

**本作品是 TRAIN CREW 的二次创作（ファン制作の MOD / 二次創作ツール）。**

TRAIN CREW 及其相关素材的著作权归 **溝月レイル / Acty** 所有。本项目与著作权人无隶属或
背书关系，按官方指引在此注明二次创作属性。

本仓库保证：

- 不包含游戏本体、游戏素材或官方 SDK 文件
- 不修改游戏本体文件
- 未分析或修改 `TrainCrewInput.dll`，遵循官方 SDK 使用条款
- 不转载官方 MOD 开发包（`TrainCrewInputEn`）的整个文件夹

依官方说明，本工具不得用于违反公序良俗、违法或政治主张的用途。

---

## 特性

- **固定三路机位**，不随编组数量重新分配
  - 通道 1：2/3 车连接处，覆盖 1–2 车
  - 通道 2：4/5 车连接处，覆盖 3–4 车
  - 通道 3：列车尾端，覆盖 5–6 车
- **车站固定视角**：摄像头是站台设备，发车后画面停留在站台，不会跟着列车移动
- **关门后持续监控**：会话一旦开始，关门不会中断画面，直到车速超过 10 km/h 才释放摄像头
- **多客户端支持**
  - 浏览器直接观看（无需安装客户端）
  - WPF 客户端（现代系统，支持多显示器、全屏、黑屏联动）
  - WinForms 兼容客户端（.NET Framework 4.5.2，可在 Windows Vista 上运行）
- **断线自动重连**、暂停/驾驶状态联动黑屏

---

## 系统要求

| 组件 | 要求 |
| --- | --- |
| 游戏 | TRAIN CREW（Steam） |
| 插件运行时 | [BepInEx 6.0.0-be.793](https://github.com/BepInEx/BepInEx) Unity IL2CPP x64 |
| 游戏内 .NET | 6.0（BepInEx 自带） |
| 主客户端 | Windows 10 及以上，.NET 8 Desktop Runtime |
| 兼容客户端 | Windows Vista SP2 及以上，.NET Framework 4.5.2 |
| 浏览器观看 | 任意支持 MJPEG 的浏览器（Firefox 52+ / Chrome 49+ / Supermium） |

> IE 不支持 `multipart/x-mixed-replace`，请勿使用。

---

## 安装

### 1. 安装 BepInEx

将 BepInEx 6 IL2CPP x64 解压到游戏根目录（与 `TrainCrew.exe` 同级）：

```
TRAIN_CREW_Prologue\
├─ TrainCrew.exe
├─ BepInEx\
│  ├─ core\
│  ├─ plugins\
│  └─ config\
```

启动游戏一次，BepInEx 会自动生成 `BepInEx\interop` 代理程序集。看到
`Chainloader startup complete` 即成功，然后退出游戏。

### 2. 安装插件

**推荐：双击 `install.bat`（无需 Visual Studio，也无需编译）**

脚本会自动完成：

1. 在 Steam 库中定位 `TRAIN_CREW_Prologue`
2. 检查 BepInEx 6 IL2CPP 是否已安装
3. 把插件复制到 `BepInEx\plugins\TrainCrewCCTV\`
4. 检查 .NET 8 Desktop Runtime

如果尚未安装 BepInEx，脚本会提示下载地址；也可以把 BepInEx 压缩包放在同一目录后执行：

```powershell
.\install-all.ps1 -BepInExZip ".\BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793.zip"
```

手动安装也可以，只需把这两个文件放入 `BepInEx\plugins\TrainCrewCCTV\`：

```
TrainCrewCCTV.Server.Plugin.dll
TrainCrewCCTV.Server.Http.dll
```

### 3. 启动

启动游戏。日志出现下面这行即表示服务已就绪：

```
[Info :TrainCrew CCTV Server] CCTV HTTP server listening on 127.0.0.1:50310
```

---

## 使用

### 本机观看

浏览器打开 <http://127.0.0.1:50310/>

三路画面横向平分窗口，底部显示 `1-2` / `3-4` / `5-6`，按 `F11` 全屏。

### 副屏 / 另算机观看

1. 编辑 `BepInEx\config\traincrew.cctv.server.cfg`：

   ```ini
   [Server]
   Port = 50310
   BindAddress = 0.0.0.0
   ```

2. 以管理员身份放行端口：

   ```powershell
   netsh advfirewall firewall add rule name="TrainCrew CCTV 50310" dir=in action=allow protocol=TCP localport=50310
   ```

3. 在副屏浏览器打开 `http://<主机IP>:50310/`

### WPF 客户端

运行 `TrainCrewCCTV.Client.exe`，支持：

- 选择输出显示器、全屏
- 三路画面宽度比例与水平偏移微调
- 驾驶时自动黑屏 / 最小化
- 托盘常驻

### 兼容客户端（旧系统）

```powershell
TrainCrewCCTV.LegacyClient.exe http://192.168.1.5:50310
```

单文件、无附加依赖，按 `F11` 全屏、`Esc` 退出全屏。

---

## 配置

`BepInEx\config\traincrew.cctv.server.cfg`

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `Server/Port` | `50310` | HTTP 监听端口 |
| `Server/BindAddress` | `127.0.0.1` | `0.0.0.0` 可供局域网访问 |
| `Capture/Width` | `600` | 采集宽度 |
| `Capture/Height` | `800` | 采集高度（竖向，提供裁剪冗余） |
| `Capture/IntervalFrames` | `2` | 每多少帧采集一次，每路帧率 ≈ `FPS ÷ 该值 ÷ 3` |
| `Capture/EnableVirtualCameras` | `true` | 启用虚拟摄像头 |

画面比例说明：三路横向平分后每格都是竖长的，因此采集使用竖向分辨率并配合 `cover`
裁剪，能在 5:4 / 16:9 / 21:9 等不同屏幕上填满，不出现黑边。若觉得左右视野不足，降低
`Height` 可减少裁剪量。

---

## HTTP API

| 端点 | 说明 |
| --- | --- |
| `GET /` | 自包含查看页（三路 MJPEG + 标签） |
| `GET /status` | 状态 JSON |
| `GET /stream/1..3` | 单路 MJPEG 流 |
| `GET /frame/1..3.jpg` | 单帧 JPEG（供轮询），无画面时 404 |

`/status` 主要字段：

```jsonc
{
  "connected": true,          // HTTP 服务在线
  "stateAvailable": true,     // 已绑定游戏状态
  "gameScreen": "MainGame",
  "isOneman": true,           // ワンマン模式
  "speedKph": 0,
  "isStopped": true,          // 监控会话进行中
  "stopPosName": "駅名",
  "doorDir": "Umi",           // 站台侧
  "carCount": 6,
  "stopNow": true,            // 原始状态，诊断用
  "doorUmi": true,
  "doorYama": false,
  "cameraAvailable": [true, true, true],
  "cameraFrames": [402, 401, 401]   // 各路累计发布帧数
}
```

---

## 构建

需要 .NET 8 SDK、Windows x64，并已安装游戏与 BepInEx（用于引用 Interop 程序集）。

```powershell
.\scripts\build-release.ps1 -GamePath "D:\SteamLibrary\steamapps\common\TRAIN_CREW_Prologue"
```

产物位于 `dist\`。

手动构建：

```powershell
dotnet build .\TrainCrewCCTV.sln -c Release `
  -p:EnableWindowsTargeting=true `
  -p:BepInExDir="<游戏目录>\BepInEx" `
  -p:InteropDir="<游戏目录>\BepInEx\interop"
```

---

## 工作原理

1. **状态读取**：通过 BepInEx 读取 `DriveMain`、`Train`、`Sta`、`TrainCar`、`DoorEngine`
   等运行时对象，判断游戏画面、ワンマン状态、车速、停靠站与开门侧。
2. **停靠会话**：列车停稳且具备站台上下文时开启会话并锁定站台侧与站名；关门、
   `stopNow` 清除都不会中断；车速超过 10 km/h 或上下文消失才释放。
3. **机位计算**：以车厢实时 `Transform` 计算连接点与外侧法向，仅在车速 < 0.5 km/h 时
   校准，之后冻结，使画面保持“站台视角”。
4. **采集**：每个 tick 只渲染一路（三路轮转），降低主线程压力，避免掉帧。
5. **分发**：JPEG 帧写入内存槽位，HTTP 服务以 MJPEG 或单帧形式提供给客户端。

---

## 已知限制

- 机位与构图基于实机停车样本调校，**尚未覆盖所有线路、编组与车型**；
  2/3/4 辆短编组的通道 3 会固定在列车尾端，覆盖范围与长编组不同。
- 画面仅供辅助确认，**不能替代司机的直接目视与安全操作判断**。
- 游戏状态字段依赖游戏版本；升级游戏或 BepInEx 后可能需要重新适配。
- 采集在 Unity 主线程执行，分辨率与帧率过高会影响游戏帧率，可按配置项调整。

---

## 目录结构

```
TrainCrewCCTV/
├─ TrainCrewCCTV.Server/
│  ├─ Http/                 # 独立 HTTP/MJPEG 服务
│  └─ Plugin/               # BepInEx IL2CPP 插件
│     ├─ Runtime/           # 状态适配、相机采集、主线程轮询
│     ├─ TrainState.cs      # 状态模型与共享策略
│     └─ CAMERA-TUNING.md   # 机位标定记录
├─ TrainCrewCCTV.Client/    # WPF 客户端（.NET 8）
├─ TrainCrewCCTV.LegacyClient/  # 兼容客户端（.NET Framework 4.5.2）
└─ scripts/                 # 构建与安装脚本
```

---

## 免责声明

- 本项目是 TRAIN CREW 的**二次创作**，与开发者（溝月レイル / Acty）无关，未获其背书。
- 不包含、不修改、不分发任何游戏本体文件或官方 SDK。
- 开源许可证仅约束本仓库的代码，**不构成任何游戏使用授权**；使用前请自行确认游戏方条款。
- 使用者需自行拥有正版游戏，并自行承担使用风险。

## 许可证

本仓库源代码以 **GNU Lesser General Public License v3.0（LGPL-3.0）** 发布。

```
Copyright (C) 2025 TrainCrew CCTV contributors

This program is free software: you can redistribute it and/or modify it under
the terms of the GNU Lesser General Public License as published by the Free
Software Foundation, either version 3 of the License, or (at your option) any
later version.

This program is distributed in the hope that it will be useful, but WITHOUT ANY
WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
PARTICULAR PURPOSE. See the GNU Lesser General Public License for more details.

You should have received a copy of the GNU Lesser General Public License along
with this program. If not, see <https://www.gnu.org/licenses/>.
```

许可证全文见 [LICENSE](LICENSE)，官方文本见
<https://www.gnu.org/licenses/lgpl-3.0.html>。
