# VRChat Screenshare Video Player

**VRChat Screenshare Video Player** is an open-source VRChat UdonSharp video player prefab and Windows PC screen-sharing companion app. Any visitor in a VRChat world can take the idle screen to **play standard YouTube links** (with synced room playback and late-joiner seeking) or **share a Windows monitor or app window live** (with optional system audio) without needing OBS or a YouTube account. Existing OBS Studio scenes are also supported via **Advanced OBS**.

> **Beta / Experimental Release (`v0.1.0-beta`)**
> - **Public & unencrypted relay:** Live screen sharing uses [TopazChat](https://topaz.chat) (`rtmp://topaz.chat/live` -> `rtspt://topaz.chat/live/`). Links are unencrypted and accessible to anyone with the URL — **share only public-safe content**.
> - **Unsigned Windows binaries:** Prebuilt `.exe` files are not Authenticode-signed yet, so Windows SmartScreen will warn on first launch. Verify published `SHA256SUMS.txt` or build from source.
> - **Untested environments:** Verified locally on Windows 11 with NVIDIA RTX (`h264_nvenc`) and CPU (`libopenh264`) fallback. Multi-PC hosted VRChat worlds, AMD/Intel hardware encoders (`h264_amf` / `h264_mf`), real OBS Studio WebSocket sessions, and Quest/Android viewing have not yet been field-tested. **If you hit a bug or hardware quirk, please [open an issue](https://github.com/Axleonex/VRChat-Screenshare-Video-Player/issues) or submit a PR.**

![Screen Share desktop app](docs/images/app-preview.png)

![VRChat world screen prefab](docs/images/world-preview.png)

---

## Quick Start (Prebuilt Release)

### 1. World creators (VRChat Unity prefab)

1. Download **`VRChatStreamer-YouTube-v0.1.0-beta.unitypackage`** from the [Releases](https://github.com/Axleonex/VRChat-Screenshare-Video-Player/releases) page.
2. Open a VRChat Worlds project (**Unity 2022.3.22f1** with **VRChat Worlds SDK 3.10.5+** via VRChat Creator Companion).
3. Import the `.unitypackage`, drop `Assets/VRChatStreamer/YouTube/Generated/SharedYouTubeScreen.prefab` into your scene, and build/upload as usual.

### 2. Presenters (Windows 10/11 PC)

1. Download and extract **`ScreenShare-Windows-v0.1.0-beta.zip`** from the [Releases](https://github.com/Axleonex/VRChat-Screenshare-Video-Player/releases) page.
2. Double-click **`Install-FFmpeg.cmd`** once to download the required FFmpeg 9.x LGPL shared DLLs directly from [FFmpeg-Builds](https://github.com/FFmpeg-Builds/FFmpeg-Builds) into `runtime/`. (FFmpeg DLLs are downloaded on your PC rather than bundled in the release ZIP; see [docs/redistribution-audit.md](docs/redistribution-audit.md).)
3. Launch **`ScreenShare.exe`**, choose a monitor or app window, optionally toggle system audio or software encoding, and click **Start sharing**.
4. In VRChat, click **Take presenter**, paste the copied `rtspt://topaz.chat/live/...` link, and click **Share live**.
5. When done, stop **both** the VRChat screen (**Stop screen**) and the Windows app (**Stop sharing** or `Ctrl + Shift + F10`).

---

## How It Works

- **Native capture worker (`companion/Capture.cpp`):** Uses Windows Graphics Capture (WGC) for monitors or app windows, WASAPI shared-mode loopback for optional system audio (never microphone), and FFmpeg shared libraries (`h264_nvenc` / `h264_amf` / `h264_mf` with automatic CPU `libopenh264` fallback) to publish FLV/RTMP to TopazChat.
- **Desktop controller (`companion/Standalone.cs`, `Encoder.cs`, `ScreenShare.cs`, `Obs.cs`):** .NET Framework 4.8 WinForms UI with a Windows Job Object (`KILL_ON_JOB_CLOSE`) so the capture worker terminates cleanly if the app closes or crashes, plus optional OBS WebSocket v5 control (`localhost:4455`).
- **World prefab (`world/Assets/VRChatStreamer/YouTube/SharedYouTubeScreen.cs`):** UdonSharp manual-sync controller with presenter handoff, instance-master takeover, local mute/hide/volume/reconnect controls, and strict URL validation (YouTube watch/share links and TopazChat `rtspt://` live links only).

See [docs/screen-share.md](docs/screen-share.md) for the full setup, privacy, OBS, and presenter-handoff guide.

---

## Building From Source (Windows x64)

### Prerequisites
- Windows 10/11 x64
- Visual Studio 2022 Build Tools (Desktop C++ workload)
- .NET SDK (with Roslyn `csc.dll`) + .NET Framework 4.8 targeting pack
- Extracted **FFmpeg 9.x LGPL shared** archive (with `include/`, `lib/`, `bin/`) referenced via `$env:SCREENSHARE_FFMPEG_ROOT`
- Python 3 (for mock OBS tests and release packaging)

### Build & test

```powershell
$env:SCREENSHARE_FFMPEG_ROOT = "C:\path\to\ffmpeg-n9.1-latest-win64-lgpl-shared-9.1"

# Build Capture.exe (and CaptureTest.exe) + run local loopback tests
.\scripts\Build-Capture.ps1 -Test

# Build ScreenShare.exe + run companion & mock-OBS tests
.\scripts\Build-Companion.ps1 -UiOnly -Test

# Exercise local capture modes (NVENC, software fallback, window close, job-object stop)
.\tests\Test-Capture.ps1
.\tests\Test-Capture.ps1 -Software -Silent
.\tests\Test-Capture.ps1 -ControllerClose
.\tests\Test-Capture.ps1 -Crash
```

### Unity world project
The `world/` directory contains the UdonSharp source, prefab, and editor build/verification scripts (`BuildYouTubeScreen.cs`, `VerifyYouTubeScreen.cs`). Add `com.vrchat.base` and `com.vrchat.worlds` (3.10.5+) using VRChat Creator Companion before opening `world/` in Unity 2022.3.22f1.

---

## Reporting Bugs & Contributing

Bug reports and pull requests are welcome — especially test reports from:
- Multi-PC hosted VRChat instances (Private / Public / Group)
- AMD Radeon (`h264_amf`) and Intel (`h264_mf`) GPUs
- Live OBS Studio WebSocket sessions
- Meta Quest / Android viewer behavior

Please open an issue using the [bug report template](.github/ISSUE_TEMPLATE/bug_report.md) with your GPU, Windows version, encoding mode, and whether VRChat or `ScreenShare.exe` showed an error message.

## License

This project's source code is licensed under the [MIT License](LICENSE). Third-party FFmpeg runtime libraries downloaded by `Install-FFmpeg.ps1` remain under their own respective licenses (see [docs/redistribution-audit.md](docs/redistribution-audit.md)).
