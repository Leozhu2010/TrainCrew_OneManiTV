using System.Net.Http;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Forms;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;
using Image = System.Windows.Controls.Image;
namespace TrainCrewCCTV.Client;
public partial class MainWindow : Window
{
    readonly HttpClient http = new() { Timeout = Timeout.InfiniteTimeSpan };
    readonly CancellationTokenSource stop = new();
    readonly Image[] images;
    ClientConfig config = ClientConfig.Load();
    NotifyIcon? tray;
    bool isDriving, suppressState;
    public MainWindow() { InitializeComponent(); images = [Cam0, Cam1, Cam2]; }
    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        ApplyConfig(); SetupTray();
        for (int i = 0; i < 3; i++) { int n = i; _ = Task.Run(() => CameraLoop(n, stop.Token)); }
        _ = Task.Run(() => StatusLoop(stop.Token));
    }
    void ApplyConfig()
    {
        var columns = VideoGrid.ColumnDefinitions;
        double[] weights = Enumerable.Range(0, 3).Select(i => i < config.Widths.Length && double.IsFinite(config.Widths[i]) ? Math.Clamp(config.Widths[i], .1, 10) : 1).ToArray();
        for (int i = 0; i < 3; i++) { images[i].Stretch = config.FitMode.Equals("Stretch", StringComparison.OrdinalIgnoreCase) ? Stretch.Fill : Stretch.UniformToFill; images[i].RenderTransform = new TranslateTransform(i < config.HorizontalOffsets.Length ? config.HorizontalOffsets[i] : 0, 0); columns[i].Width = new GridLength(weights[i], GridUnitType.Star); }
        var screens = Screen.AllScreens; if (screens.Length > 0 && config.DisplayIndex >= 0 && config.DisplayIndex < screens.Length) { var b = screens[config.DisplayIndex].Bounds; Left = b.Left; Top = b.Top; Width = b.Width; Height = b.Height; }
        if (config.Fullscreen) EnterFullscreen();
    }
    async Task StatusLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested) { try { var text = await http.GetStringAsync(config.StatusUrl, token); var status = JsonSerializer.Deserialize<ServerStatus>(text, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new(); bool drive = !status.StateAvailable || !status.IsStopped.HasValue || !status.IsStopped.Value || Math.Abs(status.SpeedKph) > 10.0; await Dispatcher.InvokeAsync(() => { if (drive != isDriving) { isDriving = drive; SetDriving(drive); } StatusText.Text = $"{(status.Connected ? "HTTP在线" : "服务离线")} | {(status.StateAvailable ? "状态已绑定" : "游戏状态不可用")} | {status.GameScreen ?? "状态未知"} | {(status.IsOneman == true ? "ワンマン" : status.IsOneman == false ? "非ワンマン" : "模式未知")} | {status.SpeedKph:0.0} km/h | {status.NextStaName ?? ""} | {status.LastError ?? ""}"; }); }
            catch (OperationCanceledException) { break; } catch (Exception ex) { isDriving = true; await Dispatcher.InvokeAsync(() => { SetFrame(0, null); SetFrame(1, null); SetFrame(2, null); SetDriving(true); StatusText.Text = "状态连接中断，已黑屏并重试"; }); System.Diagnostics.Debug.WriteLine(ex.Message); }
            try { await Task.Delay(Math.Clamp(config.StatusPollSeconds, 1, 30) * 1000, token); } catch (OperationCanceledException) { break; }
        }
    }
    async Task CameraLoop(int index, CancellationToken token)
    {
        while (!token.IsCancellationRequested) { try { var url = index < config.CameraUrls.Length ? config.CameraUrls[index] : ""; if (string.IsNullOrWhiteSpace(url)) throw new InvalidOperationException("摄像头地址未配置"); using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token); response.EnsureSuccessStatusCode(); await using var stream = await response.Content.ReadAsStreamAsync(token); await ParseMjpeg(stream, index, token); }
            catch (OperationCanceledException) { break; } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Camera {index}: {ex.Message}"); await Dispatcher.InvokeAsync(() => SetFrame(index, null)); try { await Task.Delay(2000, token); } catch (OperationCanceledException) { break; } }
        }
    }
    async Task ParseMjpeg(Stream stream, int index, CancellationToken token)
    {
        var buffer = new byte[8192]; var frame = new MemoryStream(); bool jpeg = false, previousFf = false;
        while (!token.IsCancellationRequested) { int count = await stream.ReadAsync(buffer, token); if (count == 0) throw new EndOfStreamException("MJPEG流结束"); for (int n = 0; n < count; n++) { byte b = buffer[n]; if (!jpeg) { if (previousFf && b == 0xD8) { frame.SetLength(0); frame.WriteByte(0xFF); frame.WriteByte(0xD8); jpeg = true; } previousFf = b == 0xFF; continue; } frame.WriteByte(b); if (previousFf && b == 0xD9) { var bytes = frame.ToArray(); await Dispatcher.InvokeAsync(() => SetFrame(index, bytes)); jpeg = false; previousFf = false; continue; } previousFf = b == 0xFF; if (frame.Length > 12_000_000) { jpeg = false; frame.SetLength(0); } } }
    }
    void SetFrame(int i, byte[]? bytes)
    { if (bytes == null) { images[i].Source = null; return; } try { using var ms = new MemoryStream(bytes); var bmp = new BitmapImage(); bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = ms; bmp.EndInit(); bmp.Freeze(); images[i].Source = bmp; } catch { images[i].Source = null; } }
    void SetDriving(bool value)
    {
        Blackout.Visibility = value && config.DrivingBlackout ? Visibility.Visible : Visibility.Collapsed;
        if (!config.MinimizeWhenDriving) return;
        if (value) { suppressState = true; WindowState = WindowState.Minimized; }
        else if (suppressState) { suppressState = false; Show(); WindowState = WindowState.Normal; Activate(); }
    }
    void SetupTray()
    { tray = new NotifyIcon { Text = "TrainCrew CCTV", Icon = System.Drawing.SystemIcons.Application, Visible = true }; var menu = new ContextMenuStrip(); menu.Items.Add("显示", null, (_, _) => Dispatcher.Invoke(() => { Show(); WindowState = WindowState.Normal; Activate(); })); menu.Items.Add("退出", null, (_, _) => Dispatcher.Invoke(Close)); tray.ContextMenuStrip = menu; tray.DoubleClick += (_, _) => Dispatcher.Invoke(() => { Show(); WindowState = WindowState.Normal; Activate(); }); }
    void EnterFullscreen() { WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized; }
    void ExitFullscreen() { WindowStyle = WindowStyle.SingleBorderWindow; WindowState = WindowState.Normal; }
    void Fullscreen_Click(object s, RoutedEventArgs e) { config.Fullscreen = !config.Fullscreen; if (config.Fullscreen) EnterFullscreen(); else ExitFullscreen(); }
    void Minimize_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Window_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.F11) Fullscreen_Click(s, e); if (e.Key == Key.Escape && WindowStyle == WindowStyle.None) { config.Fullscreen = false; ExitFullscreen(); } }
    void Settings_Click(object s, RoutedEventArgs e) { var w = new SettingsWindow(config, Screen.AllScreens.Select((x, i) => $"{i}: {x.DeviceName} ({x.Bounds.Width}×{x.Bounds.Height})").ToArray()) { Owner = this }; if (w.ShowDialog() == true) { config = w.Result; try { config.Save(); ApplyConfig(); } catch (Exception ex) { MessageBox.Show($"保存配置失败：{ex.Message}"); } } }
    void Window_Closing(object? s, System.ComponentModel.CancelEventArgs e) { stop.Cancel(); tray?.Dispose(); http.Dispose(); }
}
