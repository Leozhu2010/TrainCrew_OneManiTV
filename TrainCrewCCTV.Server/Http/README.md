# TrainCrewCCTV.Server.Http

A standalone `netstandard2.1` library with no Unity or BepInEx dependencies. It serves a small HTTP API from an asynchronous `TcpListener`:

- `GET /status` returns caller-supplied JSON from `Func<string>`; this library does not collect or invent application status.
- `GET /stream/1`, `/stream/2`, or `/stream/3` returns multipart MJPEG. Each channel holds only its newest JPEG; publishing copies and replaces the old frame. Streams emit each new frame once.

The server binds to `IPAddress.Loopback` by default. Pass another bind address only when remote access is wanted. It permits 16 simultaneous connections by default; excess clients are closed. HTTP request lines are capped at 2 KiB and headers at 8 KiB total / 2 KiB per line. It accepts simple HTTP/1.0 or HTTP/1.1 GET requests.

```csharp
var server = new MjpegHttpServer(8080, () => "{\"ready\":true}");
server.Start();
server.PublishFrame(1, jpegBytes); // copies the bytes; performs no network I/O
// On shutdown:
await server.StopAsync();
server.Dispose();
```

All socket work runs asynchronously away from the publishing call. A slow reader only stalls its own client task; it cannot block frame publication or other clients. `StopAsync` cancels and closes all active clients. Keep JPEG sizes bounded in the caller to bound per-client write memory.
