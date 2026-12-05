using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TrainCrewCCTV.Server.Http
{
    /// <summary>Small framework-free HTTP endpoint for JSON status and the latest JPEG frame per channel.</summary>
    public sealed class MjpegHttpServer : IDisposable
    {
        /// <summary>
        /// Self-contained viewer for machines that cannot run the WPF client (for example
        /// Windows Vista with Firefox 52 / Chrome 49). The three channels always split the
        /// window width evenly. Each image is scaled with "cover" semantics, so the captured
        /// frame keeps extra vertical content that can be cropped to fill panels of different
        /// aspect ratios instead of leaving large black bars.
        /// </summary>
        private const string ViewerHtml =
            "<!DOCTYPE html>\n" +
            "<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\">\n" +
            "<title>TrainCrew CCTV</title>\n" +
            "<style type=\"text/css\">\n" +
            "html,body{margin:0;padding:0;background:#000;height:100%;overflow:hidden;}\n" +
            "table{width:100%;height:100%;border-collapse:collapse;table-layout:fixed;}\n" +
            "td{padding:0;vertical-align:top;}\n" +
            ".cell{position:relative;width:100%;height:100%;overflow:hidden;}\n" +
            ".cell img{position:absolute;left:0;top:0;}\n" +
            ".lbl{position:absolute;left:0;right:0;bottom:10px;text-align:center;z-index:2;}\n" +
            ".lbl span{display:inline-block;color:#fff;background:#000;padding:3px 14px;font:bold 18px sans-serif;}\n" +
            "</style></head><body>\n" +
            "<table><tr>\n" +
            "<td><div class=\"cell\"><img id=\"c1\" src=\"/stream/1\" alt=\"1-2\"><div class=\"lbl\"><span>1-2</span></div></div></td>\n" +
            "<td><div class=\"cell\"><img id=\"c2\" src=\"/stream/2\" alt=\"3-4\"><div class=\"lbl\"><span>3-4</span></div></div></td>\n" +
            "<td><div class=\"cell\"><img id=\"c3\" src=\"/stream/3\" alt=\"5-6\"><div class=\"lbl\"><span>5-6</span></div></div></td>\n" +
            "</tr></table>\n" +
            "<script type=\"text/javascript\">\n" +
            "(function(){\n" +
            "function fit(){\n" +
            "var list=document.getElementsByTagName('div');\n" +
            "for(var i=0;i<list.length;i++){\n" +
            "var cell=list[i];\n" +
            "if(cell.className!=='cell')continue;\n" +
            "var img=cell.getElementsByTagName('img')[0];\n" +
            "if(!img)continue;\n" +
            "var cw=cell.clientWidth,ch=cell.clientHeight;\n" +
            "var iw=img.naturalWidth||img.width,ih=img.naturalHeight||img.height;\n" +
            "if(!cw||!ch||!iw||!ih)continue;\n" +
            "var s=Math.max(cw/iw,ch/ih);\n" +
            "var w=Math.round(iw*s),h=Math.round(ih*s);\n" +
            "img.style.width=w+'px';img.style.height=h+'px';\n" +
            "img.style.left=Math.round((cw-w)/2)+'px';\n" +
            "img.style.top=Math.round((ch-h)/2)+'px';\n" +
            "}\n" +
            "}\n" +
            "function retry(el,i){el.onerror=function(){setTimeout(function(){el.src='/stream/'+(i+1)+'?t='+new Date().getTime();},2000);};}\n" +
            "var ids=['c1','c2','c3'];\n" +
            "for(var k=0;k<3;k++){var im=document.getElementById(ids[k]);if(im)retry(im,k);}\n" +
            "window.onresize=fit;\n" +
            "setInterval(fit,500);\n" +
            "fit();\n" +
            "})();\n" +
            "</script>\n" +
            "</body></html>\n";
        private readonly TcpListener _listener;
        private readonly ConcurrentDictionary<int, byte[]> _frames = new ConcurrentDictionary<int, byte[]>();
        private readonly int[] _published = new int[4];
        private readonly ConcurrentDictionary<long, TcpClient> _clients = new ConcurrentDictionary<long, TcpClient>();
        private readonly ConcurrentDictionary<long, Task> _clientTasks = new ConcurrentDictionary<long, Task>();
        private readonly SemaphoreSlim _connectionSlots;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly Func<string> _statusJson;
        private Task? _acceptTask;
        private long _clientId;
        private int _started;
        private int _disposed;

        /// <summary>Create the HTTP server. The default bind address is loopback.</summary>
        public MjpegHttpServer(int port, Func<string> statusJson, IPAddress? bindAddress = null, int maxConnections = 16)
        {
            if (port < 0 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            if (maxConnections < 1) throw new ArgumentOutOfRangeException(nameof(maxConnections));
            _statusJson = statusJson ?? throw new ArgumentNullException(nameof(statusJson));
            _listener = new TcpListener(bindAddress ?? IPAddress.Loopback, port);
            _connectionSlots = new SemaphoreSlim(maxConnections, maxConnections);
        }

        /// <summary>Actual bound port, useful when port zero was requested.</summary>
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        /// <summary>Start accepting connections without blocking the caller.</summary>
        public void Start()
        {
            ThrowIfDisposed();
            if (Interlocked.Exchange(ref _started, 1) != 0) throw new InvalidOperationException("Server has already been started.");
            _listener.Start();
            _acceptTask = AcceptLoopAsync(_stop.Token);
        }

        /// <summary>Publish a JPEG. The server copies it and atomically replaces any previous frame.</summary>
        public void PublishFrame(int channel, byte[] jpeg)
        {
            if (channel < 1 || channel > 3) throw new ArgumentOutOfRangeException(nameof(channel), "Channel must be 1, 2, or 3.");
            if (jpeg == null) throw new ArgumentNullException(nameof(jpeg));
            var copy = new byte[jpeg.Length];
            Buffer.BlockCopy(jpeg, 0, copy, 0, jpeg.Length);
            _frames[channel] = copy;
            Interlocked.Increment(ref _published[channel]);
        }

        /// <summary>How many frames this channel has published since start; 0 means never.</summary>
        public int PublishedFrames(int channel)
        {
            if (channel < 1 || channel > 3) return 0;
            return Volatile.Read(ref _published[channel]);
        }

        /// <summary>Remove a channel's current frame; streams wait for the next published frame.</summary>
        public void ClearFrame(int channel)
        {
            if (channel < 1 || channel > 3) throw new ArgumentOutOfRangeException(nameof(channel));
            _frames.TryRemove(channel, out _);
        }

        private async Task AcceptLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                }
                catch (ObjectDisposedException) { return; }
                catch (SocketException) when (token.IsCancellationRequested) { return; }
                catch (Exception)
                {
                    // A transient accept failure must never terminate the loop, otherwise the
                    // port keeps LISTENING while nothing is accepted and the server looks dead.
                    continue;
                }

                try
                {
                    client.NoDelay = true;
                    if (!_connectionSlots.Wait(0)) { client.Close(); continue; }
                    long id = Interlocked.Increment(ref _clientId);
                    _clients[id] = client;
                    Task task = HandleClientAsync(id, client, token);
                    _clientTasks[id] = task;
                }
                catch (Exception)
                {
                    // A single broken client (typically already reset while we configured it)
                    // must not take the whole acceptor down.
                    try { client.Close(); } catch { }
                }
            }
        }

        private async Task HandleClientAsync(long id, TcpClient client, CancellationToken token)
        {
            using (client)
            {
                // Socket.ReceiveTimeout does NOT apply to ReadAsync, so a peer that connects
                // and sends nothing (browser pre-connect, port probe) would block here forever
                // and never release its connection slot. Bound the handshake explicitly.
                using var handshake = CancellationTokenSource.CreateLinkedTokenSource(token);
                handshake.CancelAfter(TimeSpan.FromSeconds(5));
                CancellationToken readToken = handshake.Token;
                try
                {
                    client.ReceiveTimeout = 5000;
                    // Without a send timeout a client that stops reading blocks the writer
                    // forever, leaking a connection slot until new subscribers are refused.
                    client.SendTimeout = 5000;
                    client.NoDelay = true;
                    NetworkStream stream = client.GetStream();
                    string? request = await ReadRequestLineAsync(stream, readToken).ConfigureAwait(false);
                    if (request == null) return;
                    string[] parts = request.Split(' ');
                    if (parts.Length != 3 || parts[0] != "GET" || (parts[2] != "HTTP/1.1" && parts[2] != "HTTP/1.0"))
                    {
                        await WriteResponseAsync(stream, "400 Bad Request", "text/plain; charset=utf-8", "Bad Request", token).ConfigureAwait(false);
                        return;
                    }
                    if (!await ReadHeadersAsync(stream, readToken).ConfigureAwait(false))
                    {
                        await WriteResponseAsync(stream, "400 Bad Request", "text/plain; charset=utf-8", "Bad Request", token).ConfigureAwait(false);
                        return;
                    }
                    if (parts[1] == "/status")
                    {
                        string json;
                        try { json = _statusJson() ?? "null"; }
                        catch { await WriteResponseAsync(stream, "500 Internal Server Error", "application/json; charset=utf-8", "{\"error\":\"status_unavailable\"}", token).ConfigureAwait(false); return; }
                        await WriteResponseAsync(stream, "200 OK", "application/json; charset=utf-8", json, token).ConfigureAwait(false);
                        return;
                    }
                    // Browser viewer for old operating systems (no client installation needed).
                    if (parts[1] == "/" || parts[1] == "/viewer" || parts[1] == "/viewer.html")
                    {
                        await WriteResponseAsync(stream, "200 OK", "text/html; charset=utf-8", ViewerHtml, token).ConfigureAwait(false);
                        return;
                    }
                    // Single-frame endpoint: pollable by any HTTP client that can show a JPEG.
                    if (parts[1].StartsWith("/frame/", StringComparison.Ordinal))
                    {
                        string fileName = parts[1].Substring(7);
                        if (fileName.Length == 5 && fileName[0] >= '1' && fileName[0] <= '3'
                            && fileName.EndsWith(".jpg", StringComparison.Ordinal))
                        {
                            if (_frames.TryGetValue(fileName[0] - '0', out byte[]? jpeg))
                            {
                                await WriteJpegAsync(stream, jpeg, token).ConfigureAwait(false);
                            }
                            else
                            {
                                await WriteResponseAsync(stream, "404 Not Found", "text/plain; charset=utf-8", "No frame yet", token).ConfigureAwait(false);
                            }
                            return;
                        }
                    }
                    if (parts[1].Length == 9 && parts[1].StartsWith("/stream/", StringComparison.Ordinal) && parts[1][8] >= '1' && parts[1][8] <= '3')
                    {
                        await StreamFramesAsync(stream, parts[1][8] - '0', token).ConfigureAwait(false);
                        return;
                    }
                    await WriteResponseAsync(stream, "404 Not Found", "text/plain; charset=utf-8", "Not Found", token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (IOException) { }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
                finally
                {
                    _clients.TryRemove(id, out _);
                    _clientTasks.TryRemove(id, out _);
                    _connectionSlots.Release();
                }
            }
        }

        private static async Task<string?> ReadRequestLineAsync(NetworkStream stream, CancellationToken token)
        {
            var bytes = new List<byte>(128);
            var one = new byte[1];
            while (bytes.Count < 2048)
            {
                int count = await stream.ReadAsync(one, 0, 1, token).ConfigureAwait(false);
                if (count == 0) return null;
                if (one[0] == (byte)'\n') break;
                if (one[0] != (byte)'\r') bytes.Add(one[0]);
            }
            if (bytes.Count >= 2048) return null;
            return Encoding.ASCII.GetString(bytes.ToArray());
        }

        private static async Task<bool> ReadHeadersAsync(NetworkStream stream, CancellationToken token)
        {
            int total = 0, lineLength = 0;
            var one = new byte[1];
            while (total < 8192)
            {
                int count = await stream.ReadAsync(one, 0, 1, token).ConfigureAwait(false);
                if (count == 0) return false;
                total++;
                byte b = one[0];
                if (b == (byte)'\n')
                {
                    if (lineLength == 0) return true;
                    lineLength = 0;
                }
                else if (b != (byte)'\r' && ++lineLength > 2048) return false;
            }
            return false;
        }

        private async Task StreamFramesAsync(NetworkStream stream, int channel, CancellationToken token)
        {
            const string boundary = "frame";
            byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nCache-Control: no-store\r\nConnection: close\r\nContent-Type: multipart/x-mixed-replace; boundary=" + boundary + "\r\n\r\n");
            await stream.WriteAsync(header, 0, header.Length, token).ConfigureAwait(false);
            byte[]? lastSent = null;
            while (!token.IsCancellationRequested)
            {
                if (_frames.TryGetValue(channel, out byte[]? frame) && !ReferenceEquals(frame, lastSent))
                {
                    // A half-open peer keeps WriteAsync completing until the socket buffer fills,
                    // then it blocks forever and leaks this connection slot. Bound every write.
                    using var send = CancellationTokenSource.CreateLinkedTokenSource(token);
                    send.CancelAfter(TimeSpan.FromSeconds(10));
                    byte[] partHeader = Encoding.ASCII.GetBytes("--" + boundary + "\r\nContent-Type: image/jpeg\r\nContent-Length: " + frame.Length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");
                    await stream.WriteAsync(partHeader, 0, partHeader.Length, send.Token).ConfigureAwait(false);
                    await stream.WriteAsync(frame, 0, frame.Length, send.Token).ConfigureAwait(false);
                    byte[] ending = Encoding.ASCII.GetBytes("\r\n");
                    await stream.WriteAsync(ending, 0, ending.Length, send.Token).ConfigureAwait(false);
                    lastSent = frame;
                }
                await Task.Delay(50, token).ConfigureAwait(false);
            }
        }

        private static async Task WriteJpegAsync(NetworkStream stream, byte[] payload, CancellationToken token)
        {
            byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nCache-Control: no-store\r\nContent-Type: image/jpeg\r\nContent-Length: " + payload.Length.ToString(CultureInfo.InvariantCulture) + "\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(header, 0, header.Length, token).ConfigureAwait(false);
            await stream.WriteAsync(payload, 0, payload.Length, token).ConfigureAwait(false);
        }

        private static async Task WriteResponseAsync(NetworkStream stream, string status, string contentType, string body, CancellationToken token)
        {
            byte[] payload = Encoding.UTF8.GetBytes(body);
            byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nCache-Control: no-store, no-cache, must-revalidate\r\nPragma: no-cache\r\nContent-Type: " + contentType + "\r\nContent-Length: " + payload.Length.ToString(CultureInfo.InvariantCulture) + "\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(header, 0, header.Length, token).ConfigureAwait(false);
            await stream.WriteAsync(payload, 0, payload.Length, token).ConfigureAwait(false);
        }

        /// <summary>Stop accepting connections and close active clients; safe to call more than once.</summary>
        public async Task StopAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _stop.Cancel();
            if (Interlocked.CompareExchange(ref _started, 2, 1) == 1) _listener.Stop();
            foreach (TcpClient client in _clients.Values) client.Close();
            if (_acceptTask != null)
            {
                try { await _acceptTask.ConfigureAwait(false); }
                catch (SocketException) { }
            }
            Task[] clients = new Task[_clientTasks.Count];
            _clientTasks.Values.CopyTo(clients, 0);
            if (clients.Length != 0) await Task.WhenAll(clients).ConfigureAwait(false);
        }

        /// <summary>Synchronously stop the server and release its resources.</summary>
        public void Dispose()
        {
            StopAsync().GetAwaiter().GetResult();
            _stop.Dispose();
            _connectionSlots.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException(nameof(MjpegHttpServer));
        }
    }
}
