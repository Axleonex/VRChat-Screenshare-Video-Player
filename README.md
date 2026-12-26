# VRChat Screenshare Video Player

A free, open-source VRChat UdonSharp video player prefab and Windows PC screen-sharing app. Any visitor in a VRChat world can take the screen to **play YouTube videos** or **share a Windows monitor or app window live** (with optional system audio) — no OBS or YouTube account required. Existing OBS Studio scenes are also supported via **Advanced OBS**.

![VRChat world screen prefab](docs/images/world-preview.png)

![Screen Share desktop app](docs/images/app-preview.png)

---

## Quick Start

### 1. Watch YouTube in VRChat (no app needed)

1. Walk up to the in-world screen and click **Take presenter**.
2. Paste a YouTube link (`youtube.com/watch?v=...` or `youtu.be/...`) and click **Play video** (or **Share live** for YouTube Live).

Recorded videos stay synced across the room, and late joiners seek automatically. Viewers have local **Volume**, **Mute**, **Hide**, and **Reconnect** controls.

### 2. Share your Windows PC screen (Windows 10/11 x64)

1. Download and extract **`ScreenShare-Windows-v0.1.0-beta.zip`** from the [Releases](https://github.com/Axleonex/VRChat-Screenshare-Video-Player/releases) page.
2. Double-click **`Install-FFmpeg.cmd`** once to install the required video encoder DLLs into `runtime/`.\*
3. Open **`ScreenShare.exe`** (click **More info → Run anyway** if Windows SmartScreen warns about an unsigned beta app), pick a **Monitor** or **App window**, and click **Start sharing**.
4. In VRChat, click **Take presenter**, paste the copied link, and click **Share live**.
5. When finished, stop **both** sides: click **Stop screen** in VRChat and **Stop sharing** (or `Ctrl + Shift + F10`) in the Windows app.

> **Privacy note:** Live screen shares use [TopazChat](https://topaz.chat), which is **public and unencrypted**. Share only public-safe content.

### 3. Add the screen to your VRChat world (Unity creators)

1. Download **`VRChatStreamer-YouTube-v0.1.0-beta.unitypackage`** from the [Releases](https://github.com/Axleonex/VRChat-Screenshare-Video-Player/releases) page.
2. Open a VRChat Worlds project (**Unity 2022.3.22f1** + **VRChat Worlds SDK 3.10.5+** via VRChat Creator Companion).
3. Import the `.unitypackage`, drag `Assets/VRChatStreamer/YouTube/Generated/SharedYouTubeScreen.prefab` into your scene, and build/upload.

See [docs/screen-share.md](docs/screen-share.md) for the full guide (OBS Studio mode, presenter handoff, instance-master takeover, and troubleshooting).

---

## Beta Status & Reporting Bugs

This is an early open-source beta (`v0.1.0-beta`):

- **Tested locally:** Windows 11 with NVIDIA (`h264_nvenc`), CPU fallback (`libopenh264`), live TopazChat round-trip, local VRChat AVPro playback, and two-client presenter handoff.
- **Needs community testing:** Multi-PC hosted VRChat worlds, AMD (`h264_amf`) and Intel (`h264_mf`) GPUs, live OBS Studio WebSocket sessions, and Quest/Android viewing.
- **Unsigned binaries:** Verify downloaded files against `SHA256SUMS.txt` in each release, or build from source below.

Found a bug or tested on AMD/Intel/OBS/Quest? Please [open an issue](https://github.com/Axleonex/VRChat-Screenshare-Video-Player/issues) using the [bug report template](.github/ISSUE_TEMPLATE/bug_report.md) or submit a PR.

---

## Architecture

- **Native capture worker (`companion/Capture.cpp`):** Windows Graphics Capture (monitor/window), optional WASAPI loopback system audio (never microphone), and FFmpeg shared libraries (`h264_nvenc` / `h264_amf` / `h264_mf` with automatic CPU `libopenh264` fallback) publishing FLV/RTMP to TopazChat.
- **Desktop app (`companion/Standalone.cs`, `Encoder.cs`, `ScreenShare.cs`, `Obs.cs`):** .NET Framework 4.8 WinForms UI with a Windows Job Object (`KILL_ON_JOB_CLOSE`) for guaranteed capture cleanup and optional OBS WebSocket v5 control (`localhost:4455`).
- **World prefab (`world/Assets/VRChatStreamer/YouTube/SharedYouTubeScreen.cs`):** UdonSharp manual-sync video player with presenter handoff, instance-master takeover, local viewer controls, and strict URL validation (YouTube + TopazChat `rtspt://` only).

---

## Building From Source (Windows x64)

### Prerequisites
- Windows 10/11 x64, Visual Studio 2022 Build Tools (Desktop C++), .NET SDK + .NET Framework 4.8 targeting pack, Python 3
- Extracted **FFmpeg 9.x LGPL shared** archive (`include/`, `lib/`, `bin/`) referenced via `$env:SCREENSHARE_FFMPEG_ROOT`

### Build & test

```powershell
$env:SCREENSHARE_FFMPEG_ROOT = "C:\path\to\ffmpeg-n9.1-latest-win64-lgpl-shared-9.1"

.\scripts\Build-Capture.ps1 -Test
.\scripts\Build-Companion.ps1 -UiOnly -Test
.\tests\Test-Capture.ps1
.\tests\Test-Capture.ps1 -Software -Silent
.\tests\Test-Capture.ps1 -ControllerClose
.\tests\Test-Capture.ps1 -Crash
```

For the Unity project under `world/`, add `com.vrchat.base` and `com.vrchat.worlds` (3.10.5+) via VRChat Creator Companion before opening in Unity 2022.3.22f1.

---

## License & Third-Party Runtime

This repository's source code is licensed under the [MIT License](LICENSE).

\*`Install-FFmpeg.cmd` downloads the FFmpeg 9.x LGPL shared runtime directly from [FFmpeg-Builds](https://github.com/FFmpeg-Builds/FFmpeg-Builds) onto your PC instead of bundling third-party DLLs in the release ZIP. Those DLLs remain under their own licenses; see [docs/redistribution-audit.md](docs/redistribution-audit.md).
