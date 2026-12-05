using System.Text.Json;
using System.IO;
namespace TrainCrewCCTV.Client;
public sealed class ClientConfig
{
    public string StatusUrl { get; set; } = "http://127.0.0.1:50310/status";
    public int StatusPollSeconds { get; set; } = 1;
    public string[] CameraUrls { get; set; } = ["http://127.0.0.1:50310/stream/1", "http://127.0.0.1:50310/stream/2", "http://127.0.0.1:50310/stream/3"];
    public string FitMode { get; set; } = "UniformToFill";
    public double[] HorizontalOffsets { get; set; } = [0, 0, 0];
    public double[] Widths { get; set; } = [1, 1, 1];
    public int DisplayIndex { get; set; }
    public bool Fullscreen { get; set; } = true;
    public bool DrivingBlackout { get; set; } = true;
    public bool MinimizeWhenDriving { get; set; }
    public static string ConfigDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrainCrewCCTV.Client");
    public static string PathName => Path.Combine(ConfigDirectory, "config.json");
    public static ClientConfig Load() { try { return JsonSerializer.Deserialize<ClientConfig>(File.ReadAllText(PathName)) ?? new(); } catch { return new(); } }
    public void Save() { Directory.CreateDirectory(ConfigDirectory); File.WriteAllText(PathName, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
}
public sealed class ServerStatus
{
    public bool Connected { get; set; }
    public bool StateAvailable { get; set; }
    public string? GameScreen { get; set; }
    public bool? IsOneman { get; set; }
    public double SpeedKph { get; set; }
    public bool? IsStopped { get; set; }
    public string? NextStaName { get; set; }
    public string? StopPosName { get; set; }
    public string? DoorDir { get; set; }
    public int CarCount { get; set; }
    public bool AllClose { get; set; }
    public bool[] CameraAvailable { get; set; } = new bool[3];
    public string? LastError { get; set; }
    public bool IsDriving => IsStopped == false || (SpeedKph > 0.1 && IsStopped != true);
}
