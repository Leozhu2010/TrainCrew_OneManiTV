# CCTV 相机机位校准记录

本文件记录相机几何的试错历史与诊断方法。**在拿到运行时坐标日志之前，不要再靠"整体翻转符号"猜方向**——这一轮已经因此浪费了多次实机验证。

## 用户明确要求

1. 三路相机挂在**天花板**高度，**光轴接近水平**（不要垂直俯拍地面）。
2. 视线**与列车平行**，沿车身方向观察，能看到车门与站台边缘。
3. 机位固定，不随编组数量重新均分：
   - 通道 1：2/3 车连接处，覆盖 1–2 车
   - 通道 2：4/5 车连接处，覆盖 3–4 车
   - 通道 3：整列车尾端，覆盖 5–6 车
4. Client 三路画面底部显示 `1-2`、`3-4`、`5-6`（已实现）。
5. 速度门槛 `< 5 km/h` 即出画面（原为 `< 2`，已改）。

## 已试过的符号组合与观察结果

运行时编组：4 辆，Yama 侧，停站。

| 尝试 | platformSide | lookDirection | target 侧向分量 | 观察到的画面 |
| --- | --- | --- | --- | --- |
| A | `anchor - center` | `carCenter - boundary` | `+platformSide` | 通道1 进入车厢内部，通道2/3 正对车头端面（5351） |
| B | `center - anchor` | `boundary - carCenter` | `+platformSide` | 三路朝向轨道/车头方向 |
| C | `center - anchor` | `boundary - carCenter` | `-platformSide` | 三路朝向轨道与端面，车体占满画面 |
| D | `anchor - center` | `carCenter - boundary` | `-platformSide` | 三路都显示车厢内部走廊 |

结论：A/C 与 B/D 两组都出现了"车内"和"端面"两种失败态，说明问题**不只是符号**，很可能在于：

- `doorL` / `doorR` 的 `position` 未必在车体外侧（可能是门扇中心或内滑轨）；
- `carCenters` 是由门锚点平均得到的，不是真正的车厢几何中心，纵向会被拉偏；
- `boundary` 用的是 `TrainCar.transform.position`，与门锚点坐标系可能不是同一基准。

## 诊断日志（下一步的核心依据）

`ReflectionTrainAdapter.UpdateCameraPoses` 现在会在停车时每 5 秒向 BepInEx 日志输出每个通道的原始数值，行首标记为 `[pos]`：

```
[pos] ch=1 cars=4 lookCar=1 sideCar=1 consist=(...) boundary=(...)
      carCenter=(...) doorAnchor=(...) platformSide=(...)
      lookDir=(...) camPos=(...) target=(...)
```

日志位置：

`D:\SteamLibrary\steamapps\common\TRAIN_CREW_Prologue\BepInEx\LogOutput.log`

**用法**：停站时抓一次日志，就能直接判断：

1. `platformSide` 是否真的指向站台一侧（对比 `camPos` 与车体是否在轨迹两侧）。
2. `consistDirection` 与 `carCenter` 序列是否一致（判断 lstCar 顺序与世界方向是否同向）。
3. `doorAnchor` 与 `carCenter` 的差值主要由哪个轴构成——若差值主要在纵向，说明该锚点不能用来做侧向推断，需要改用 `TrainCar.transform.right/forward` 合成侧向。

## 实测数据（4 辆编组，运行三站，126 条 `[pos]`）

样本：

```
ch=1 consist=(0.86,0.00,-0.51) boundary=(-4787.41,21.26,-2372.73)
     carCenter=(-4813.21,23.27,-2355.31) doorAnchor=(-4789.63,23.27,-2369.90)
     platformSide=(0.85,0.00,-0.53) lookDir=(-0.83,0.00,0.56)
     camPos=(-4785.03,24.06,-2374.20)
ch=2 boundary=(-4751.60,21.25,-2392.66) camPos=(-4749.11,24.05,-2393.95)
ch=3 boundary=(-4751.60,21.25,-2392.66) camPos=(-4749.11,24.05,-2393.95)
```

### 两个已确认的根因

1. **`platformSide` 不是侧向向量。**
   `platformSide=(0.85,0,-0.53)` 与 `consist=(0.86,0,-0.51)` 几乎同向，说明
   `doorAnchor - carCenter` 主要是**纵向**偏移。于是 `platformSide * 2.8` 实际是把
   相机沿车身方向挪了 2.8 m，相机始终留在列车纵轴线上，所以拍到车顶与端面。
   → 侧向必须由列车方向构造：`lateral = normalize(cross(up, consistDirection))`。

2. **通道 2 与通道 3 的 `boundary`、`camPos` 完全相同。**
   4 辆编组没有 4/5 接头，通道 2 的 `jointAfterCar=3`、`nextCar=4` 不存在，于是退化到
   尾端分支，画面与通道 3 一模一样。
   → 短编组改为退到**同车组近端接头**（3/4 接头），而不是直接跳到车尾。

### 依据数据做的修正

- `lateral = cross(up, consistDirection)`，符号由 `dot(doorAnchor - doorRoot, lateral)`
  的实测投影决定（不再从车厢中心反推）。
- `cameraPos = boundary + platformSide * 2.0 + up * 3.0`（`boundary.y` 为轨面高度）。
- `target = cameraPos + lookDirection * 18 - up * 0.5`，侧向分量为 0，光轴与列车平行、
  仅轻微下俯。
- 诊断行新增 `doorRoot`、`lateral`、`sideProjection`，用于下次自查符号是否正确。

## 下一步建议（有日志后执行）

1. 先取日志，确认 `consistDirection`、`carCenters`、`doorAnchor` 三者的实际几何关系。
2. 用 `TrainCar.transform.forward` 作为纵向基准，而不是由车厢中心差分推导，避免 lstCar 顺序与世界方向不一致。
3. 侧向改用 `transform.right` 并乘以符号常量（该常量由日志一次性标定，之后固定），不再每次从门锚点推导。
4. cameraPos 建议：
   - 纵向：锚点处（连接点 / 尾端）
   - 侧向：站台外侧约 1.5–2.5 m
   - 高度：轨面上方约 2.5–3 m
5. target 建议：`cameraPos + 纵向 * 20 + 向下微调`，侧向分量必须接近 0，避免光轴斜插进车体。
6. 每次只改一个量并立即实机截图对比，不要同时翻符号。
