# TrainCrew CCTV Client

Windows WPF .NET 8 x64 display client.

## Run

Build from the repository root:

```powershell
dotnet build .\TrainCrewCCTV.Client\TrainCrewCCTV.Client.csproj -p:EnableWindowsTargeting=true
```

The default endpoints are `http://127.0.0.1:50310/status` and `http://127.0.0.1:50310/stream/1..3`. Settings let you choose the screen, borderless fullscreen, speed behavior (blackout/minimize), image fit, per-channel horizontal offsets, and channel width weights. JSON is stored at `%LOCALAPPDATA%\TrainCrewCCTV.Client\config.json`.

The app polls the fixed Server contract (`connected`, `stateAvailable`, `gameScreen`, `isOneman`, `speedKph`, `isStopped`, `nextStaName`, `stopPosName`, `doorDir`, `carCount`, `allClose`, `cameraAvailable`, `lastError`). `connected` means the HTTP Server is responding; `stateAvailable` means game state was actually bound. Driving mode is derived from `isStopped` and `speedKph`; it does not use a made-up `isDriving` property. MJPEG parsing finds JPEG SOI/EOI boundaries across TCP fragmentation and keeps only the current decoded frame in each WPF Image. On stream failure it clears that channel and reconnects.

This is a client implementation, not a validated monitoring system: while Server status binding remains unavailable, it should stay black/connection-not-ready. Do not treat example or placeholder frames as real station monitoring.
