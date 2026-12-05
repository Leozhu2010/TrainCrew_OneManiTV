using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace TrainCrewCCTV.LegacyClient
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            // Usage: TrainCrewCCTV.LegacyClient.exe [http://server:50310]
            string baseUrl = args.Length > 0 ? args[0] : "http://127.0.0.1:50310";

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Application.Run(new ViewerForm(baseUrl));
            }
            catch (Exception ex)
            {
                MessageBox.Show("启动失败：" + ex.Message, "TrainCrew CCTV",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    /// <summary>
    /// Minimal MJPEG viewer for legacy Windows (Vista and later) running .NET Framework 4.5.2.
    /// It only needs the three /stream/N endpoints; no installable runtime beyond .NET 4.5.2.
    /// </summary>
    internal sealed class ViewerForm : Form
    {
        private static readonly string[] ChannelLabels = { "1-2", "3-4", "5-6" };

        private readonly CoverPanel[] _views = new CoverPanel[3];
        private readonly Label[] _labelControls = new Label[3];
        private readonly string _baseUrl;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private bool _fullscreen;

        internal ViewerForm(string baseUrl)
        {
            _baseUrl = baseUrl.TrimEnd('/');

            SuspendLayout();
            Text = "TrainCrew CCTV (Legacy)";
            BackColor = Color.Black;
            ClientSize = new Size(1440, 720);
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(480, 240);
            KeyPreview = true;

            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Color.Black,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));

            for (int i = 0; i < 3; i++)
            {
                var cell = new Panel
                {
                    Dock = DockStyle.Fill,
                    BackColor = Color.Black,
                    Margin = Padding.Empty,
                    Padding = Padding.Empty
                };

                var view = new CoverPanel
                {
                    Dock = DockStyle.Fill,
                    BackColor = Color.Black,
                    Margin = Padding.Empty
                };

                var label = new Label
                {
                    Text = ChannelLabels[i],
                    AutoSize = true,
                    ForeColor = Color.White,
                    BackColor = Color.Black,
                    Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                    Padding = new Padding(12, 4, 12, 4)
                };

                cell.Controls.Add(view);
                cell.Controls.Add(label);
                label.BringToFront();

                Panel captured = cell;
                Label capturedLabel = label;
                cell.Resize += delegate
                {
                    capturedLabel.Left = Math.Max(0, (captured.ClientSize.Width - capturedLabel.Width) / 2);
                    capturedLabel.Top = Math.Max(0, captured.ClientSize.Height - capturedLabel.Height - 16);
                };

                grid.Controls.Add(cell, i, 0);
                _views[i] = view;
                _labelControls[i] = label;
            }

            Controls.Add(grid);

            KeyDown += OnKeyDown;
            FormClosing += OnFormClosing;
            ResumeLayout(false);

            for (int i = 0; i < 3; i++)
            {
                int index = i;
                var worker = new Thread(new ThreadStart(delegate { RunChannel(index); }));
                worker.IsBackground = true;
                worker.Name = "mjpeg-" + (index + 1);
                worker.Start();
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F11) { ToggleFullscreen(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape && _fullscreen) { ToggleFullscreen(); e.Handled = true; }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            try { _stop.Cancel(); } catch { }
        }

        private void ToggleFullscreen()
        {
            _fullscreen = !_fullscreen;
            if (_fullscreen)
            {
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Maximized;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                WindowState = FormWindowState.Normal;
            }
        }

        private void RunChannel(int index)
        {
            string url = _baseUrl + "/stream/" + (index + 1).ToString();
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    var request = (HttpWebRequest)WebRequest.Create(url);
                    request.Timeout = 5000;
                    request.ReadWriteTimeout = 15000;
                    request.Proxy = null; // loopback/LAN only; avoid proxy discovery delays
                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (Stream stream = response.GetResponseStream())
                    {
                        if (stream != null) PumpMjpeg(stream, index);
                    }
                }
                catch
                {
                    // Any network or parse failure just retries below.
                }

                if (_stop.IsCancellationRequested) return;
                ClearChannel(index);
                try { Thread.Sleep(2000); } catch { return; }
            }
        }

        private void PumpMjpeg(Stream stream, int index)
        {
            var buffer = new byte[8192];
            var frame = new MemoryStream();
            bool insideJpeg = false, previousWasFf = false;

            while (!_stop.IsCancellationRequested)
            {
                int read = stream.Read(buffer, 0, buffer.Length);
                if (read <= 0) return;

                for (int i = 0; i < read; i++)
                {
                    byte value = buffer[i];

                    if (!insideJpeg)
                    {
                        if (previousWasFf && value == 0xD8)
                        {
                            frame.SetLength(0);
                            frame.WriteByte(0xFF);
                            frame.WriteByte(0xD8);
                            insideJpeg = true;
                        }
                        previousWasFf = value == 0xFF;
                        continue;
                    }

                    frame.WriteByte(value);
                    if (previousWasFf && value == 0xD9)
                    {
                        PublishFrame(index, frame.ToArray());
                        insideJpeg = false;
                        previousWasFf = false;
                        continue;
                    }
                    previousWasFf = value == 0xFF;

                    if (frame.Length > 12000000)
                    {
                        insideJpeg = false;
                        frame.SetLength(0);
                    }
                }
            }
        }

        private void PublishFrame(int index, byte[] jpeg)
        {
            if (jpeg == null || jpeg.Length == 0) return;
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired)
                {
                    BeginInvoke((Action)delegate { PublishFrame(index, jpeg); });
                    return;
                }

                using (var stream = new MemoryStream(jpeg))
                using (Image decoded = Image.FromStream(stream))
                {
                    _views[index].SetFrame(new Bitmap(decoded));
                }
            }
            catch
            {
                // Ignore corrupt frames; the next one replaces them.
            }
        }

        private void ClearChannel(int index)
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired)
                {
                    BeginInvoke((Action)delegate { ClearChannel(index); });
                    return;
                }
                _views[index].SetFrame(null);
            }
            catch { }
        }
    }

    /// <summary>
    /// Draws a frame scaled to cover the whole control and crops the overflow, matching the
    /// browser viewer. This keeps the portrait capture useful on panels of any aspect ratio
    /// without letterboxing.
    /// </summary>
    internal sealed class CoverPanel : Control
    {
        private Image _frame;

        internal CoverPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                     | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Black;
        }

        internal Image Frame
        {
            get { return _frame; }
        }

        internal void SetFrame(Image image)
        {
            Image previous = _frame;
            _frame = image;
            if (previous != null && !ReferenceEquals(previous, image)) previous.Dispose();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Image image = _frame;
            if (image == null || Width <= 0 || Height <= 0) return;

            float scaleX = (float)Width / image.Width;
            float scaleY = (float)Height / image.Height;
            float scale = Math.Max(scaleX, scaleY);
            int width = (int)Math.Round(image.Width * scale);
            int height = (int)Math.Round(image.Height * scale);
            int left = (Width - width) / 2;
            int top = (Height - height) / 2;

            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            try { e.Graphics.DrawImage(image, left, top, width, height); }
            catch { }
        }
    }
}
