# TrainCrew CCTV BepInEx 6 IL2CPP 插件

此目录包含 HTTP 服务、BepInEx IL2CPP `BasePlugin`、Unity 主线程采集组件与 Train Crew 游戏适配器。HTTP 实现在 `../Http`。

## 本机安装与验证

已安装 BepInEx **6.0.0-be.793 Unity IL2CPP x64** 到 `D:\SteamLibrary\steamapps\common\TRAIN_CREW_Prologue`。首次启动成功运行 Chainloader，并生成 `BepInEx\interop`。

插件 DLL 与 HTTP 依赖已部署到 `BepInEx\plugins\TrainCrewCCTV\`。启动日志显示插件成功加载，`CaptureBehaviour` 与 `StatePollBehaviour` 均注册成功；修正注入签名后，没有此前报告“unsupported parameter”的警告。

当前实际驾驶实测：

- `GET http://127.0.0.1:50310/status` 返回 `connected=true`、`stateAvailable=true`、`gameScreen=MainGame`、`isOneman=true`、`speedKph=0`、`isStopped=true`、`nextStaName=浜園`、`stopPosName=浜園駅下り`、`doorDir=Umi`、`carCount=6`、`cameraAvailable=[true,true,true]`。
- 三路 `/stream/1..3` 都返回 `multipart/x-mixed-replace` 与有效的 480×360 JFIF JPEG；实测首帧大小约 28–31 KB。
- 三路实画面都包含列车侧面和站台地面/盲道及边缘标记；画面仍需用户按实际驾驶观察习惯微调取景参数。

样本帧保存在 `BepInEx\plugins\TrainCrewCCTV\diagnostics\channel-1.jpg`、`channel-2.jpg`、`channel-3.jpg`。它们是这次 Umi 侧浜園停车样本，不代表其他站点/方向均已校准。

## 构建

目标机器需提供游戏 Interop 和 BepInEx 引用：

```powershell
dotnet build .\TrainCrewCCTV.Server\Plugin\TrainCrewCCTV.Server.Plugin.csproj `
  -p:BepInExDir="D:\SteamLibrary\steamapps\common\TRAIN_CREW_Prologue\BepInEx" `
  -p:InteropDir="D:\SteamLibrary\steamapps\common\TRAIN_CREW_Prologue\BepInEx\interop"
```

插件项目在引用目录存在时以 `net6.0` 构建；无引用时只构建 `netstandard2.1` 状态 core。真实 IL2CPP 入口和客户端、HTTP 库均已用本机目标引用成功编译。

## 运行时绑定和机位

`ReflectionTrainAdapter` 使用生成的游戏互操作成员：

- `DriveMain.Instance`、`DriveMain.DriveTrain`、静态 `DriveMain.nextSta/isPause`（`stopNow` 已不再用于画面判定）。
- `Mgr.gameScreen/isOneman`；`Train.Speed/isOneman/AllClose/NextStopPos/lstCar/DoorOpnUmi/DoorOpnYama`。
- `TrainCar.doorUmi/doorYama`、`DoorEngine.doorL/doorR` 与其真实世界变换。

画面输出使用**停靠会话**状态机：开始条件是 `MainGame`、ワンマン、有效站台上下文、`stopNow` 且速度 `< 10 km/h`（`stopNow` 用于排除存车线等非营业停车）；会话开始后锁定站台侧与站名，关门或 `stopNow` 转 false 都不会中断，只有速度超过 10 km/h 或上下文消失才释放。锁定站台侧同时避免发车后 `nextSta` 指向下一站导致的画面左右翻转。机位按车站固定设备处理：仅在车速 `< 0.5 km/h` 时重新校准，起步后沿用冻结位姿，不会跟着列车移动。采集为单通道轮转，每个 tick 只渲染一路，避免同帧渲染三路造成的主线程卡顿。隔帧数由 `IntervalFrames` 控制，阈值为 `CctvPolicy.MonitorSpeedLimitKph`。Interop 中 `StationInfo.doorDir` 提供 `Left/Right/Both`，但它属于 `TrainState.stationList` 记录；目前 `DriveMain/Train` 活动对象未暴露可验证的当前 `TrainState` 实例，故不据此推断当前停靠侧。机位固定为通道1 2/3车、通道2 4/5车、通道3 实际尾端；通道3无论编组长短都锚在尾端，通道1/2短编组缺少接头时沿编组边界外推且不重排其它通道。所有坐标由实时Transform和车长计算，不写死站台坐标。

已实测过 Umi 侧浜園 6 辆车和 Yama 侧四辆车的旧机位输出；用户指出 Yama 侧仍有方向反转、位置偏离和 Client 缺少车厢标签。最新版已改用门 Transform 相对车厢中心的实际外侧向量，Client 固定显示 `1-2`、`3-4`、`5-6`；新版需在实际驾驶停车场景重新复查。2/3/4/6 辆编组、Yama/Umi 方向和不同车型仍需逐项验证。

## HTTP API 与配置

- 默认仅监听 `127.0.0.1:50310`；LAN 访问需用户主动修改 BepInEx 配置。
- `GET /status`：含 `connected`（HTTP 服务在线）、`stateAvailable`、`gameScreen`、`isOneman`、`speedKph`、`isStopped`、`nextStaName`、`stopPosName`、`doorDir`、`carCount`、`allClose`、`cameraAvailable` 三元素数组和 `lastError`。
- `GET /stream/1`、`/stream/2`、`/stream/3`：multipart MJPEG。
- BepInEx config 可设置端口、监听地址、采集分辨率/间隔和 `EnableVirtualCameras`。
