using System.Globalization;
using System.Windows;
using MessageBox = System.Windows.MessageBox;
using System.Windows.Controls;
using TextBox = System.Windows.Controls.TextBox;
namespace TrainCrewCCTV.Client;
public partial class SettingsWindow : Window
{
    public ClientConfig Result { get; private set; }
    public SettingsWindow(ClientConfig config, string[] displays)
    {
        InitializeComponent(); Result = config;
        StatusUrl.Text = config.StatusUrl; PollSeconds.Text = config.StatusPollSeconds.ToString();
        Url0.Text = At(config.CameraUrls, 0); Url1.Text = At(config.CameraUrls, 1); Url2.Text = At(config.CameraUrls, 2);
        FitMode.SelectedIndex = config.FitMode.Equals("Stretch", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        Display.ItemsSource = displays; if (displays.Length > 0) Display.SelectedIndex = Math.Clamp(config.DisplayIndex, 0, displays.Length - 1);
        Fullscreen.IsChecked = config.Fullscreen; Blackout.IsChecked = config.DrivingBlackout; Minimize.IsChecked = config.MinimizeWhenDriving;
        Offset0.Text = Num(config.HorizontalOffsets, 0); Offset1.Text = Num(config.HorizontalOffsets, 1); Offset2.Text = Num(config.HorizontalOffsets, 2);
        Width0.Text = Num(config.Widths, 0, "1"); Width1.Text = Num(config.Widths, 1, "1"); Width2.Text = Num(config.Widths, 2, "1");
    }
    static string At(string[] a, int i) => i < a.Length ? a[i] : "";
    static string Num(double[] a, int i, string fallback = "0") => (i < a.Length ? a[i] : double.Parse(fallback, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture);
    static double Parse(TextBox box, double fallback) => double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : fallback;
    void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!Uri.TryCreate(StatusUrl.Text.Trim(), UriKind.Absolute, out var statusUri) || (statusUri.Scheme != "http" && statusUri.Scheme != "https")) { MessageBox.Show("状态地址必须是有效的 HTTP/HTTPS URL。"); return; }
        if (!int.TryParse(PollSeconds.Text, out var seconds) || seconds < 1 || seconds > 30) { MessageBox.Show("轮询间隔必须为 1 到 30 秒。"); return; }
        Result = new ClientConfig { StatusUrl = statusUri.ToString(), StatusPollSeconds = seconds, CameraUrls = [Url0.Text.Trim(), Url1.Text.Trim(), Url2.Text.Trim()], FitMode = (FitMode.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "UniformToFill", HorizontalOffsets = [Parse(Offset0, 0), Parse(Offset1, 0), Parse(Offset2, 0)], Widths = [Math.Clamp(Parse(Width0, 1), .1, 10), Math.Clamp(Parse(Width1, 1), .1, 10), Math.Clamp(Parse(Width2, 1), .1, 10)], DisplayIndex = Math.Max(0, Display.SelectedIndex), Fullscreen = Fullscreen.IsChecked == true, DrivingBlackout = Blackout.IsChecked == true, MinimizeWhenDriving = Minimize.IsChecked == true };
        DialogResult = true;
    }
}
