using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TrainCrewCCTV.Server.Plugin.Runtime
{
    /// <summary>TrainCrew-specific adapter based on the generated Assembly-CSharp interop.</summary>
    internal sealed class ReflectionTrainAdapter : IGameAdapter
    {
        private DriveMain? _driveMain;
        private Train? _train;
        private float _nextBindAttempt;
        private float _nextGeometryLog;
        private string _diagnostic = "not bound";

        // Docking session state. A session starts once the train actually stops at a station
        // and then keeps the platform side fixed until the speed limit releases it. Reading
        // nextSta every frame made the cameras flip to the opposite side after departure,
        // because nextSta switches to the following station as soon as the train moves.
        private bool _dockingActive;
        private UmiYama _lockedPlatformSide;
        private string? _lockedStationName;
        private string? _lockedStopPosition;

        // Platform CCTV is fixed hardware: it must not travel with the train. The pose is
        // recomputed only while the train is essentially stationary, then frozen until the
        // session ends.
        private readonly Vector3[] _frozenPosition = new Vector3[3];
        private readonly Quaternion[] _frozenRotation = new Quaternion[3];
        private readonly bool[] _frozenValid = new bool[3];

        /// <summary>Optional sink for runtime geometry diagnostics (wired to the BepInEx log).</summary>
        internal Action<string>? Log { get; set; }

        public bool IsSceneReady => _driveMain != null && _train != null && UnityEngine.SceneManagement.SceneManager.GetActiveScene().IsValid();
        public bool CameraPoseAdapterReady => _driveMain != null && _train != null;

        public bool TryBind(out string diagnostic)
        {
            try
            {
                _driveMain = DriveMain.Instance ?? UnityEngine.Object.FindObjectOfType<DriveMain>();
                Train? previousTrain = _train;
                _train = _driveMain != null ? DriveMain.DriveTrain : null;
                // A new train instance means a scene/duty change; drop any leftover session.
                if (!ReferenceEquals(previousTrain, _train))
                {
                    _dockingActive = false;
                    _lockedStationName = null;
                    _lockedStopPosition = null;
                }
                _diagnostic = _driveMain == null ? "DriveMain.Instance not present yet; retrying."
                    : _train == null ? "DriveMain.DriveTrain is null; retrying."
                    : "Bound to DriveMain.DriveTrain and generated Train/TrainCar/DoorEngine interop.";
            }
            catch (Exception ex) { _diagnostic = "Binding failed: " + ex.GetType().Name + ": " + ex.Message; }
            diagnostic = _diagnostic;
            return _driveMain != null && _train != null;
        }

        public TrainState ReadSnapshot()
        {
            try
            {
                if (_driveMain == null || _train == null || DriveMain.DriveTrain == null)
                {
                    if (Time.unscaledTime >= _nextBindAttempt) { TryBind(out _); _nextBindAttempt = Time.unscaledTime + 1f; }
                    if (_driveMain == null || _train == null) return Unavailable(_diagnostic);
                }
                _train = DriveMain.DriveTrain;
                if (_train == null) return Unavailable("DriveMain.DriveTrain is null.");
                string screen = Mgr.gameScreen.ToString();
                float speed = _train.Speed;
                bool oneMan = _train.isOneman && Mgr.isOneman;
                bool paused = DriveMain.isPause || screen != "MainGame";
                Sta? stop = DriveMain.nextSta;
                string? stationName = stop != null ? stop.Name?.ToString() : null;
                string? stopPosition = stop != null ? stop.StopPosName?.ToString() : _train.NextStopPos?.ToString();
                string? side = stop != null ? stop.umiYama.ToString() : null;
                string stopType = stop != null ? stop.stopType.ToString() : "";
                bool hasPlatformContext = stop != null && !IsPassing(stopType) && !string.IsNullOrWhiteSpace(stopPosition);
                bool slowEnough = Math.Abs(speed) < (float)CctvPolicy.MonitorSpeedLimitKph;

                // nextSta is null once the stop has been completed (observed at 赤山町), so it
                // cannot be the only source of platform context. Fall back to the train's own
                // stop-position string, and derive the side from the doors that are actually open.
                bool hasStopPosition = !string.IsNullOrWhiteSpace(stopPosition);
                bool doorUmi = _train.DoorOpnUmi;
                bool doorYama = _train.DoorOpnYama;
                bool sideKnown = false;
                UmiYama resolvedSide = default;
                if (stop != null && !IsPassing(stopType))
                {
                    resolvedSide = stop.umiYama;
                    sideKnown = true;
                }
                else if (hasStopPosition && doorUmi != doorYama)
                {
                    resolvedSide = doorUmi ? UmiYama.Umi : UmiYama.Yama;
                    sideKnown = true;
                }
                bool platformContext = hasStopPosition &&
                    (stop != null ? !IsPassing(stopType) : true);

                // Start a docking session on a real station stop. stopNow alone is too strict
                // (it clears as soon as the stop completes), so also accept a resolved platform
                // side while the train is stationary.
                if (!_dockingActive && slowEnough && platformContext && sideKnown &&
                    (_driveMain.stopNow || doorUmi || doorYama || stop != null))
                {
                    _dockingActive = true;
                    _lockedPlatformSide = resolvedSide;
                    _lockedStationName = stationName;
                    _lockedStopPosition = stopPosition;
                    for (int i = 0; i < 3; i++) _frozenValid[i] = false;
                    Log?.Invoke("[docking] started at " + (stationName ?? stopPosition ?? "?") + " side=" + _lockedPlatformSide);
                }

                // Release only when the train is actually rolling away or the stop context is
                // gone; a closed door or a cleared stopNow flag must NOT end the session.
                if (_dockingActive && (!slowEnough || !platformContext))
                {
                    _dockingActive = false;
                    Log?.Invoke("[docking] released at " + (_lockedStopPosition ?? "?"));
                    _lockedStationName = null;
                    _lockedStopPosition = null;
                    for (int i = 0; i < 3; i++) _frozenValid[i] = false;
                }

                bool canShow = _dockingActive && oneMan && !paused;

                // While a session is active keep reporting the locked station so /status does
                // not jump to the next stop after departure.
                if (_dockingActive)
                {
                    stationName = _lockedStationName ?? stationName;
                    stopPosition = _lockedStopPosition ?? stopPosition;
                    side = _lockedPlatformSide.ToString();
                }

                int count = _train.lstCar != null ? _train.lstCar.Count : 0;
                return new TrainState
                {
                    IsAvailable = true,
                    GameScreen = screen,
                    IsOneman = oneMan,
                    SpeedKph = speed,
                    IsStopped = canShow,
                    NextStaName = stationName,
                    StopPosName = stopPosition,
                    DoorDir = side,
                    CarCount = count,
                    AllClose = _train.AllClose,
                    StopNow = _driveMain.stopNow,
                    DoorOpenUmi = doorUmi,
                    DoorOpenYama = doorYama,
                    Source = "TrainCrew generated IL2CPP interop",
                    Error = !oneMan && hasPlatformContext && slowEnough ? "Stopped, but one-man operation is not active." : null,
                    SampledAtUtc = DateTimeOffset.UtcNow
                };
            }
            catch (Exception ex) { return Unavailable("State read failed: " + ex.GetType().Name + ": " + ex.Message); }
        }

        private static bool IsPassing(string stopType) => stopType.Contains("通過", StringComparison.Ordinal) || stopType.Contains("Passing", StringComparison.OrdinalIgnoreCase);

        private static TrainState Unavailable(string error) => new TrainState
        {
            IsAvailable = false, Source = "TrainCrew generated IL2CPP interop", Error = error, SampledAtUtc = DateTimeOffset.UtcNow
        };

        public bool UpdateCameraPoses(Camera?[] cameras, out bool[] available)
        {
            available = new bool[3];
            try
            {
                if (_train == null || _driveMain == null || _train.lstCar == null) return false;
                // Use the platform side captured when the stop happened. Reading nextSta here
                // made the view jump to the opposite platform right after departure.
                if (!_dockingActive)
                {
                    _diagnostic = "No active docking session; cameras released.";
                    return false;
                }
                bool umi = _lockedPlatformSide == UmiYama.Umi;
                bool yama = _lockedPlatformSide == UmiYama.Yama;
                if (umi == yama) return false;

                var anchors = new List<(Transform transform, int car)>();
                for (int carIndex = 0; carIndex < _train.lstCar.Count; carIndex++)
                {
                    TrainCar? car = _train.lstCar[carIndex];
                    if (car == null) continue;
                    var doors = umi ? car.doorUmi : car.doorYama;
                    if (doors == null) continue;
                    foreach (DoorEngine? door in doors)
                    {
                        if (door == null) continue;
                        Transform? anchor = umi ? door.doorL : door.doorR;
                        if (anchor != null) anchors.Add((anchor, carIndex));
                    }
                }
                if (anchors.Count == 0) { _diagnostic = "No DoorEngine transforms found on the active platform side."; return false; }

                int carCount = _train.lstCar.Count;
                var carCenters = new Vector3[carCount];
                var hasCarCenter = new bool[carCount];
                foreach (var groupByCar in anchors.GroupBy(a => a.car))
                {
                    Vector3 sum = Vector3.zero;
                    int n = 0;
                    foreach (var item in groupByCar) { sum += item.transform.position; n++; }
                    if (n == 0) continue;
                    carCenters[groupByCar.Key] = sum / n;
                    hasCarCenter[groupByCar.Key] = true;
                }

                // These station CCTV positions are fixed in car-number space for every formation:
                // channel 1 is at the 2/3 coupling (target cars 1-2), channel 2 at 4/5
                // (target cars 3-4), and channel 3 at the actual consist tail (target cars 5-6).
                // Never redistribute camera positions to thirds of a shorter consist.
                int[] firstCars = { 0, 2, 4 };
                int[] lastCars = { 1, 3, 5 };
                int[] targetCar = { 0, 2, 4 };
                int[] jointAfterCar = { 1, 3, -1 }; // zero-based: after car 2, after car 4

                Vector3 consistDirection = Vector3.zero;
                if (carCount > 1)
                {
                    consistDirection = _train.lstCar[carCount - 1]!.transform.position - _train.lstCar[0]!.transform.position;
                    consistDirection.y = 0;
                }
                if (consistDirection.sqrMagnitude < 0.001f) consistDirection = _train.lstCar[0]!.transform.forward;
                consistDirection.Normalize();

                Vector3[] carWorld = new Vector3[carCount];
                bool[] hasCarTransform = new bool[carCount];
                for (int c = 0; c < carCount; c++)
                {
                    TrainCar? car = _train.lstCar[c];
                    if (car == null) continue;
                    carWorld[c] = car.transform.position;
                    hasCarTransform[c] = true;
                }

                Vector3 FixedBoundary(int channel)
                {
                    int afterCarIndex = jointAfterCar[channel];
                    int tailIndex = carCount - 1;
                    TrainCar tail = _train.lstCar[tailIndex]!;

                    // Channel 3 always sits at the physical tail of the actual formation.
                    if (afterCarIndex < 0)
                    {
                        Vector3 tailDirection = consistDirection;
                        if (tailIndex > 0)
                        {
                            Vector3 adjacent = tail.transform.position - _train.lstCar[tailIndex - 1]!.transform.position;
                            adjacent.y = 0;
                            if (adjacent.sqrMagnitude > 0.001f) tailDirection = adjacent.normalized;
                        }
                        return tail.transform.position + tailDirection * (tail.Length * 0.5f);
                    }

                    int nextCarIndex = afterCarIndex + 1;
                    if (nextCarIndex < carCount && hasCarTransform[afterCarIndex] && hasCarTransform[nextCarIndex])
                        return (carWorld[afterCarIndex] + carWorld[nextCarIndex]) * 0.5f;

                    // The requested joint is beyond a short consist. Fall back to the near-side
                    // coupling of the same car group so this channel does not collapse onto the
                    // tail channel and produce an identical picture (observed with 4 cars).
                    int nearA = afterCarIndex - 1, nearB = afterCarIndex;
                    if (nearA >= 0 && nearB < carCount && hasCarTransform[nearA] && hasCarTransform[nearB])
                        return (carWorld[nearA] + carWorld[nearB]) * 0.5f;

                    // Otherwise use the real formation end instead of inventing coordinates.
                    Vector3 endDirection = consistDirection;
                    if (tailIndex > 0)
                    {
                        Vector3 adjacent = tail.transform.position - _train.lstCar[tailIndex - 1]!.transform.position;
                        adjacent.y = 0;
                        if (adjacent.sqrMagnitude > 0.001f) endDirection = adjacent.normalized;
                    }
                    return tail.transform.position + endDirection * (tail.Length * 0.5f);
                }

                for (int channel = 0; channel < 3; channel++)
                {
                    if (cameras[channel] == null)
                    {
                        _diagnostic = "Channel " + (channel + 1) + " has no Camera instance.";
                        Log?.Invoke("[pose] channel " + (channel + 1) + " skipped: no Camera object");
                        continue;
                    }
                    if (carCount == 0) continue;
                    // Channel 3 is always the physical consist tail, even for a 4-car set;
                    // channels 1/2 retain their fixed car-number roles and do not redistribute.
                    if (channel < 2 && carCount <= firstCars[channel])
                    {
                        Log?.Invoke("[pose] channel " + (channel + 1) + " skipped: consist too short");
                        continue;
                    }
                    int first = Math.Min(firstCars[channel], carCount - 1);
                    int last = Math.Min(lastCars[channel], carCount - 1);
                    int lookCar = Math.Min(targetCar[channel], carCount - 1);
                    if (!hasCarCenter[lookCar]) lookCar = carCount - 1;
                    if (!hasCarCenter[lookCar]) continue;
                    Vector3 groupCenter = Vector3.zero;
                    int n = 0;
                    for (int c = first; c <= last; c++)
                    {
                        if (!hasCarCenter[c]) continue;
                        groupCenter += carCenters[c];
                        n++;
                    }
                    if (n == 0) continue;
                    groupCenter /= n;
                    Vector3 boundary = FixedBoundary(channel);
                    int anchorCar = Math.Min(jointAfterCar[channel] >= 0 ? jointAfterCar[channel] : carCount - 1, carCount - 1);
                    var sideDoor = anchors.FirstOrDefault(a => a.car == anchorCar);
                    if (sideDoor.transform == null) sideDoor = anchors.FirstOrDefault(a => a.car == lookCar);
                    if (sideDoor.transform == null) continue;
                    Transform sideAnchor = sideDoor.transform;
                    // Subtract the center of the SAME car as the door anchor. Using the target
                    // camera group's center injects the along-train offset into this vector and
                    // incorrectly points the camera down the train or inside the carriage.
                    // Door anchors sit on the platform-facing exterior. Move from the train
                    // toward that anchor to keep the virtual camera outside the carriage.
                    // Measured: doorAnchor - carCenter is dominated by the ALONG-train offset,
                    // so it is not a lateral vector. Build the lateral axis explicitly from the
                    // consist direction, then orient it toward the measured door side.
                    Vector3 lateral = Vector3.Cross(Vector3.up, consistDirection);
                    lateral.y = 0;
                    if (lateral.sqrMagnitude < 0.001f) continue;
                    lateral.Normalize();
                    TrainCar doorCar = _train.lstCar[sideDoor.car]!;
                    Vector3 doorOffset = sideAnchor.position - doorCar.transform.position;
                    doorOffset.y = 0;
                    float sideProjection = Vector3.Dot(doorOffset, lateral);
                    Vector3 platformSide = Math.Abs(sideProjection) > 0.05f
                        ? lateral * Math.Sign(sideProjection)
                        : lateral * (umi ? 1f : -1f);
                    // The generated car list is ordered opposite to the world direction used
                    // by the door anchors in this build. Reverse the target vector so each
                    // fixed camera looks along the side of its assigned car group, not at an end.
                    // Look from each fixed boundary back into its assigned car group. Looking
                    // beyond the boundary produces the observed end-on cab/track view.
                    Vector3 lookDirection = carCenters[lookCar] - boundary;
                    lookDirection.y = 0;
                    if (lookDirection.sqrMagnitude < 0.001f) lookDirection = -consistDirection;
                    lookDirection.Normalize();

                    // Ceiling-mounted and parallel with the train. Aim into the train side
                    // while looking along the selected fixed car group.
                    // Ceiling-mounted: outside the car body, about 3 m above rail level, with an
                    // optic axis parallel to the train and only a slight downward tilt so the
                    // doors and the platform edge both stay in frame.
                    Vector3 cameraPos = boundary + platformSide * 2.0f + Vector3.up * 3.0f;
                    Vector3 target = cameraPos + lookDirection * 18f - Vector3.up * 0.5f;
                    Camera cam = cameras[channel]!;

                    // Recalibrate only while the train is essentially stopped, then keep the
                    // pose fixed so the monitor does not start travelling with the train.
                    bool recalibrate = !_frozenValid[channel] || Math.Abs(_train.Speed) < 0.5f;
                    if (recalibrate)
                    {
                        _frozenPosition[channel] = cameraPos;
                        _frozenRotation[channel] = Quaternion.LookRotation(target - cameraPos, Vector3.up);
                        _frozenValid[channel] = true;
                    }
                    cam.transform.SetPositionAndRotation(_frozenPosition[channel], _frozenRotation[channel]);
                    // Portrait capture (aspect < 1) needs a wider vertical FOV to keep a usable
                    // horizontal field of view; this also yields the vertical headroom that the
                    // viewer crops when filling panels of different aspect ratios.
                    cam.fieldOfView = 72f;
                    cam.nearClipPlane = 0.2f;
                    cam.farClipPlane = 100f;
                    cam.cullingMask = LayerMask.GetMask("Default", "Train", "Passenger", "Ground", "Station", "Scenery");
                    if (cam.cullingMask == 0) cam.cullingMask = ~0;
                    available[channel] = true;

                    if (Log != null && Time.unscaledTime >= _nextGeometryLog)
                    {
                        string f(Vector3 v) => "(" + v.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "," +
                            v.y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "," +
                            v.z.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + ")";
                        Log("[pos] ch=" + (channel + 1) + " cars=" + carCount
                            + " lookCar=" + lookCar + " sideCar=" + sideDoor.car
                            + " consist=" + f(consistDirection)
                            + " boundary=" + f(boundary)
                            + " carCenter=" + f(carCenters[lookCar])
                            + " doorAnchor=" + f(sideAnchor.position)
                            + " doorRoot=" + f(doorCar.transform.position)
                            + " lateral=" + f(lateral)
                            + " sideProjection=" + sideProjection.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                            + " platformSide=" + f(platformSide)
                            + " lookDir=" + f(lookDirection)
                            + " camPos=" + f(cameraPos)
                            + " target=" + f(target));
                    }
                }
                if (Log != null && Time.unscaledTime >= _nextGeometryLog) _nextGeometryLog = Time.unscaledTime + 5f;
                return available.Any(value => value);
            }
            catch (Exception ex)
            {
                _diagnostic = "Camera pose update failed: " + ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }
    }
}
