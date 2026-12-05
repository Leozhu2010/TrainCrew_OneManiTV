using System;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace TrainCrewCCTV.Server.Plugin.Runtime
{
    internal readonly struct CaptureSettings
    {
        internal readonly int Width, Height, Interval;
        internal readonly bool Enabled;
        internal CaptureSettings(int width, int height, int interval, bool enabled) { Width = width; Height = height; Interval = interval; Enabled = enabled; }
    }

    /// <summary>Unity main-thread scene polling and three-channel camera capture.</summary>
    public sealed class CaptureBehaviour : MonoBehaviour
    {
        internal static TrainCrewCCTVPlugin? Plugin;
        internal static CaptureSettings Settings;
        private TrainCrewCCTVPlugin? _plugin;
        private Camera?[] _cameras = new Camera?[3];
        private RenderTexture?[] _targets = new RenderTexture?[3];
        private Texture2D? _readback;
        private int _frameInterval = 5;
        private int _width = 640, _height = 360, _frame;
        private int _slot;
        private bool _enabled;

        static CaptureBehaviour() => ClassInjector.RegisterTypeInIl2Cpp<CaptureBehaviour>();
        public CaptureBehaviour(IntPtr ptr) : base(ptr)
        {
            _plugin = Plugin;
            _width = Math.Max(1, Settings.Width);
            _height = Math.Max(1, Settings.Height);
            _frameInterval = Math.Max(1, Settings.Interval);
            _enabled = Settings.Enabled;
            if (_plugin != null) _readback = new Texture2D(_width, _height, TextureFormat.RGB24, false);
        }

        private void Update()
        {
            // This is the sole Unity entry point: scene enumeration and ReadPixels stay on the Unity thread.
            if (_plugin == null) _plugin = Plugin;
            if (_plugin == null) return;
            if (_readback == null) _readback = new Texture2D(_width, _height, TextureFormat.RGB24, false);
            if (!_plugin.IsSceneReady) { ReleaseTargets(); return; }
            if (!_plugin.CanCapture || !_plugin.CameraPoseAdapterReady) { ReleaseTargets(); return; }
            if (!_enabled || ++_frame % _frameInterval != 0) return;
            EnsureCameras();
            if (!_plugin.UpdateCameraPoses(_cameras, out bool[] available)) { ReleaseTargets(); return; }
            for (int i = 0; i < 3; i++)
            {
                if (!available[i]) _plugin.Server?.ClearFrame(i + 1);
            }
            // Render a single channel per tick and rotate. Rendering all three cameras plus
            // JPEG encoding in one frame is what dropped the game from 60 to 40 FPS; the cost
            // was main-thread submission, so it did not show up as CPU/GPU saturation.
            int channel = _slot;
            _slot = (_slot + 1) % 3;
            if (available[channel]) Capture(channel);
        }

        private void EnsureCameras()
        {
            for (int i = 0; i < 3; i++)
            {
                if (_cameras[i] != null) continue;
                var go = new GameObject("TrainCrewCCTV.VirtualCamera." + (i + 1));
                go.hideFlags = HideFlags.HideAndDontSave;
                var camera = go.AddComponent<Camera>();
                camera.enabled = false;
                camera.fieldOfView = 60f;
                // Keep the offscreen pass cheap: no HDR/MSAA, flat clear, no shadows.
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.depth = -100f;
                var texture = new RenderTexture(_width, _height, 16, RenderTextureFormat.ARGB32);
                texture.Create();
                camera.targetTexture = texture;
                _cameras[i] = camera;
                _targets[i] = texture;
            }
            // The TrainCrew adapter updates camera position, side, and lens from live DoorEngine transforms.
        }

        private void Capture(int channel)
        {
            Camera? camera = _cameras[channel];
            RenderTexture? target = _targets[channel];
            if (camera == null || target == null || _readback == null) return;
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                _readback.ReadPixels(new Rect(0, 0, _width, _height), 0, 0, false);
                _readback.Apply(false, false);
                byte[] jpeg = ImageConversion.EncodeToJPG(_readback, 75);
                _plugin?.Server?.PublishFrame(channel + 1, jpeg);
            }
            catch (Exception ex) { _plugin?.Log.LogWarning("Capture channel " + (channel + 1) + " failed: " + ex.Message); }
            finally { RenderTexture.active = previous; }
        }

        private void ReleaseTargets()
        {
            for (int i = 0; i < 3; i++)
            {
                if (_cameras[i] != null) { UnityEngine.Object.Destroy(_cameras[i]!.gameObject); _cameras[i] = null; }
                if (_targets[i] != null) { _targets[i]!.Release(); UnityEngine.Object.Destroy(_targets[i]); _targets[i] = null; }
                _plugin?.Server?.ClearFrame(i + 1);
            }
        }

        internal void Shutdown()
        {
            ReleaseTargets();
            if (_readback != null) { UnityEngine.Object.Destroy(_readback); _readback = null; }
        }
    }
}
