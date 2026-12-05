using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using TrainCrewCCTV.Server.Http;
using UnityEngine;

namespace TrainCrewCCTV.Server.Plugin.Runtime
{
    [BepInPlugin("traincrew.cctv.server", "TrainCrew CCTV Server", "0.1.0")]
    public sealed class TrainCrewCCTVPlugin : BasePlugin
    {
        private ConfigEntry<int> _port = null!;
        private ConfigEntry<string> _bindAddress = null!;
        private ConfigEntry<int> _width = null!;
        private ConfigEntry<int> _height = null!;
        private ConfigEntry<int> _interval = null!;
        private ConfigEntry<bool> _virtualCameras = null!;
        private CaptureBehaviour? _capture;
        private MjpegHttpServer? _server;
        private ReflectionTrainAdapter _adapter = new ReflectionTrainAdapter();        private volatile TrainState _snapshot = new TrainState { Error = "State adapter has not been sampled yet.", SampledAtUtc = DateTimeOffset.UtcNow };

        public override void Load()
        {
            _port = Config.Bind("Server", "Port", 50310, "HTTP port for /status and /stream/1..3.");
            _bindAddress = Config.Bind("Server", "BindAddress", "127.0.0.1", "Bind address; use 0.0.0.0 to expose on the LAN.");
            _width = Config.Bind("Capture", "Width", 600, "Virtual camera output width. A portrait frame gives vertical headroom that clients can crop to fill panels of different aspect ratios.");
            _height = Config.Bind("Capture", "Height", 800, "Virtual camera output height.");
            _interval = Config.Bind("Capture", "IntervalFrames", 2, "Ticks between captures; each tick renders exactly one channel, so the per-channel rate is gameFPS / IntervalFrames / 3.");
            _virtualCameras = Config.Bind("Capture", "EnableVirtualCameras", true, "Enable dynamic cameras based on generated TrainCrew interop door transforms.");

            CaptureBehaviour.Settings = new CaptureSettings(Math.Max(1, _width.Value), Math.Max(1, _height.Value), Math.Max(1, _interval.Value), _virtualCameras.Value);
            _capture = AddComponent<CaptureBehaviour>();
            CaptureBehaviour.Plugin = this;
            try
            {
                var address = System.Net.IPAddress.Parse(_bindAddress.Value);
                _server = new MjpegHttpServer(_port.Value, BuildStatusJson, address);
                _server.Start();
                Log.LogInfo("CCTV HTTP server listening on " + address + ":" + _server.Port);
            }
            catch (Exception ex) { Log.LogError("Could not start HTTP server: " + ex); }
            _adapter.Log = message => Log.LogInfo(message);
            _adapter.TryBind(out string bindingDiagnostic);
            Log.LogInfo("Train adapter: " + bindingDiagnostic);
            Log.LogInfo("Camera capture enabled: " + _virtualCameras.Value + ". Camera poses use runtime DoorEngine transforms; validate actual framing in-game.");
            AddComponent<StatePollBehaviour>();
            StatePollBehaviour.Plugin = this;
        }

        internal MjpegHttpServer? Server => _server;
        internal IGameAdapter Adapter => _adapter;
        internal bool IsSceneReady => _adapter.IsSceneReady;
        internal bool CameraPoseAdapterReady => _adapter.CameraPoseAdapterReady;
        internal bool UpdateCameraPoses(Camera?[] cameras, out bool[] available)
        {
            bool ok = _adapter.UpdateCameraPoses(cameras, out available);
            var updated = _snapshot;
            updated.CameraAvailable = available;
            _snapshot = updated;
            return ok;
        }
        internal TrainState ReadSnapshot() => _snapshot;
        internal void PollState()
        {
            try { _snapshot = _adapter.ReadSnapshot(); }
            catch (Exception ex) { _snapshot = new TrainState { Error = ex.GetType().Name + ": " + ex.Message, SampledAtUtc = DateTimeOffset.UtcNow }; }
        }
        internal bool CanCapture
        {
            get
            {
                TrainState state = ReadSnapshot();
                bool scene = string.Equals(state.GameScreen, "MainGame", StringComparison.OrdinalIgnoreCase);
                bool oneman = state.IsOneman == true;
                bool slowEnough = state.IsStopped == true && state.SpeedKph.HasValue
                                  && Math.Abs(state.SpeedKph.Value) < CctvPolicy.MonitorSpeedLimitKph;
                return state.IsAvailable && _adapter.IsSceneReady && scene && oneman && slowEnough;
            }
        }

        private string BuildStatusJson()
        {
            TrainState state;
            try { state = ReadSnapshot(); }
            catch (Exception ex) { state = new TrainState { Error = ex.GetType().Name + ": " + ex.Message, SampledAtUtc = DateTimeOffset.UtcNow }; }
            // Avoid a serializer dependency in the IL2CPP plugin assembly.
            string esc(string? s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
            string speed = state.SpeedKph.HasValue ? state.SpeedKph.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null";
            string nullableBool(bool? value) => value.HasValue ? (value.Value ? "true" : "false") : "null";
            string nullableInt(int? value) => value.HasValue ? value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null";
            string screen = state.GameScreen == null ? "null" : "\"" + esc(state.GameScreen) + "\"";
            string next = state.NextStaName == null ? "null" : "\"" + esc(state.NextStaName) + "\"";
            string stopPos = state.StopPosName == null ? "null" : "\"" + esc(state.StopPosName) + "\"";
            string doorDir = state.DoorDir == null ? "null" : "\"" + esc(state.DoorDir) + "\"";
            string cameras = "[" + (state.CameraAvailable.Length > 0 && state.CameraAvailable[0] ? "true" : "false") + "," + (state.CameraAvailable.Length > 1 && state.CameraAvailable[1] ? "true" : "false") + "," + (state.CameraAvailable.Length > 2 && state.CameraAvailable[2] ? "true" : "false") + "]";
            string cameraFrames = _server == null ? "[0,0,0]" :
                "[" + _server.PublishedFrames(1) + "," + _server.PublishedFrames(2) + "," + _server.PublishedFrames(3) + "]";
            return "{\"connected\":true,\"stateAvailable\":" + (state.IsAvailable ? "true" : "false") + ",\"gameScreen\":" + screen + ",\"isOneman\":" + nullableBool(state.IsOneman) + ",\"speedKph\":" + speed + ",\"isStopped\":" + nullableBool(state.IsStopped) + ",\"nextStaName\":" + next + ",\"stopPosName\":" + stopPos + ",\"doorDir\":" + doorDir + ",\"carCount\":" + nullableInt(state.CarCount) + ",\"allClose\":" + nullableBool(state.AllClose) + ",\"stopNow\":" + nullableBool(state.StopNow) + ",\"doorUmi\":" + nullableBool(state.DoorOpenUmi) + ",\"doorYama\":" + nullableBool(state.DoorOpenYama) + ",\"cameraAvailable\":" + cameras + ",\"cameraFrames\":" + cameraFrames + ",\"lastError\":\"" + esc(state.Error) + "\",\"source\":\"" + esc(state.Source) + "\",\"sampledAtUtc\":\"" + state.SampledAtUtc.ToString("O") + "\"}";
        }

        public override bool Unload()
        {
            _capture?.Shutdown();
            _server?.Dispose();
            _server = null;
            return true;
        }
    }
}
