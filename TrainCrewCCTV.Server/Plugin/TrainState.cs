using System;

namespace TrainCrewCCTV.Server.Plugin
{
    /// <summary>
    /// Shared surveillance policy. The monitors exist to confirm that nobody is trapped while
    /// the doors close and the train starts moving, so they must keep running after the door
    /// state flips to closed. Speed is therefore the only release condition.
    /// </summary>
    public static class CctvPolicy
    {
        /// <summary>Cameras stay live at or below this speed, including with all doors closed.</summary>
        public const double MonitorSpeedLimitKph = 10.0;
    }

    /// <summary>Immutable-ish game status snapshot. Missing values stay explicitly unavailable.</summary>
    public sealed class TrainState
    {
        /// <summary>Whether all required status fields were obtained from a verified source.</summary>
        public bool IsAvailable { get; set; }
        /// <summary>Current game screen, for example MainGame.</summary>
        public string? GameScreen { get; set; }
        /// <summary>True only when one-person operation is positively identified.</summary>
        public bool? IsOneman { get; set; }
        /// <summary>Current train speed in kilometres per hour.</summary>
        public double? SpeedKph { get; set; }
        /// <summary>True only when a verified station stop is established.</summary>
        public bool? IsStopped { get; set; }
        /// <summary>Next stopping station name, when available.</summary>
        public string? NextStaName { get; set; }
        /// <summary>Current or next stop position name, when available.</summary>
        public string? StopPosName { get; set; }
        /// <summary>Verified side on which doors open.</summary>
        public string? DoorDir { get; set; }
        /// <summary>Actual current formation size.</summary>
        public int? CarCount { get; set; }
        /// <summary>Whether all doors are closed, when available.</summary>
        public bool? AllClose { get; set; }
        /// <summary>Raw DriveMain.stopNow flag, exposed for diagnostics.</summary>
        public bool? StopNow { get; set; }
        /// <summary>Whether the Umi-side doors are open, exposed for diagnostics.</summary>
        public bool? DoorOpenUmi { get; set; }
        /// <summary>Whether the Yama-side doors are open, exposed for diagnostics.</summary>
        public bool? DoorOpenYama { get; set; }
        /// <summary>Availability of each configured camera channel.</summary>
        public bool[] CameraAvailable { get; set; } = new bool[3];
        /// <summary>Name of the active status source.</summary>
        public string? Source { get; set; }
        /// <summary>Diagnostic explaining unavailable or failed bindings.</summary>
        public string? Error { get; set; }
        /// <summary>UTC sample timestamp.</summary>
        public DateTimeOffset SampledAtUtc { get; set; }
    }

    /// <summary>Reads a framework-neutral game status snapshot.</summary>
    public interface ITrainStateSource
    {
        /// <summary>Read the latest available snapshot on the Unity main thread.</summary>
        TrainState ReadSnapshot();
    }

    /// <summary>Abstracts all game-specific behavior away from the HTTP and capture lifecycle.</summary>
    public interface IGameAdapter : ITrainStateSource
    {
        /// <summary>Attempt safe binding and return a diagnostic instead of throwing on version mismatch.</summary>
        bool TryBind(out string diagnostic);
        /// <summary>Whether the game scene needed for a live capture is available.</summary>
        bool IsSceneReady { get; }
        /// <summary>True only when all dynamic camera pose bindings are verified.</summary>
        bool CameraPoseAdapterReady { get; }
        /// <summary>Update camera positions from actual train and door transforms.</summary>
        bool UpdateCameraPoses(UnityEngine.Camera?[] cameras, out bool[] available);
    }
}
