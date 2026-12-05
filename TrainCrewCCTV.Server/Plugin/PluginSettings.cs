namespace TrainCrewCCTV.Server.Plugin
{
    /// <summary>Defaults mirrored by the BepInEx ConfigEntry declarations.</summary>
    public sealed class PluginSettings
    {
        public int Port { get; set; } = 50310;
        public string BindAddress { get; set; } = "127.0.0.1";
        public int CaptureWidth { get; set; } = 640;
        public int CaptureHeight { get; set; } = 360;
        public int CaptureIntervalFrames { get; set; } = 5;
        public float CameraFieldOfView { get; set; } = 60f;
        public float CameraDistance { get; set; } = 3f;
        public bool EnableVirtualCameras { get; set; } = true;
        public bool EnableGameStateReflection { get; set; } = false;
    }
}
