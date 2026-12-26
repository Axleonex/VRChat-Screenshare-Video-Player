"""Build clean GitHub release assets without bundling third-party FFmpeg DLLs."""
import hashlib
import shutil
import sys
import zipfile
from pathlib import Path

VERSION = sys.argv[1] if len(sys.argv) > 1 else "v0.1.0-beta"
ROOT = Path(__file__).resolve().parents[1]
BIN_ROOT = Path(sys.argv[2]).resolve() if len(sys.argv) > 2 else ROOT / "build" / "standalone"
PKG_PATH = Path(sys.argv[3]).resolve() if len(sys.argv) > 3 else ROOT / "build" / "visitor" / "relay" / "VRChatStreamer-YouTube.unitypackage"
OUT_DIR = Path(sys.argv[4]).resolve() if len(sys.argv) > 4 else ROOT / "build" / "release"
OUT_DIR.mkdir(parents=True, exist_ok=True)

SETUP_TEXT = """VRChat Screenshare Video Player (Windows 10/11 x64 Companion) - Beta
====================================================================

First-time setup (required once):
1. Extract this entire ZIP into a normal folder (do not run from inside the ZIP).
2. Double-click Install-FFmpeg.cmd to download the required FFmpeg 9.x LGPL shared
   DLLs directly from FFmpeg-Builds into the runtime\\ folder.

How to share in VRChat:
1. Run ScreenShare.exe (click "More info -> Run anyway" if Windows SmartScreen
   warns about an unsigned beta binary).
2. Choose Monitor or App window and select what to share.
3. Optional: turn on "Include system audio" (captures desktop playback, not your
   microphone) or "Force software encoding (540p)".
4. Click "Start sharing". A fresh TopazChat room link is copied to your clipboard.
5. In VRChat, click "Take presenter", paste the link, and click "Share live".
6. When done, stop BOTH the VRChat screen ("Stop screen") and ScreenShare.exe
   ("Stop sharing" or Ctrl + Shift + F10).

Important notices:
- TopazChat is public and unencrypted. Share only public-safe content.
- Stopping the VRChat screen does not stop ScreenShare.exe or OBS.
- Please report bugs at: https://github.com/Axleonex/VRChat-Screenshare-Video-Player/issues
"""


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def build_zip(out_zip: Path) -> None:
    files = [
        ("ScreenShare.exe", BIN_ROOT / "ScreenShare.exe"),
        ("runtime/Capture.exe", BIN_ROOT / "runtime" / "Capture.exe"),
        ("Install-FFmpeg.cmd", ROOT / "scripts" / "Install-FFmpeg.cmd"),
        ("Install-FFmpeg.ps1", ROOT / "scripts" / "Install-FFmpeg.ps1"),
        ("LICENSE", ROOT / "LICENSE"),
    ]
    for _, src in files:
        if not src.exists():
            raise FileNotFoundError(f"Missing build artifact: {src}")

    with zipfile.ZipFile(out_zip, "w", zipfile.ZIP_DEFLATED) as zf:
        for arcname, src in files:
            zf.write(src, arcname)
        zf.writestr("Setup.txt", SETUP_TEXT)

    with zipfile.ZipFile(out_zip) as zf:
        if zf.testzip() is not None:
            raise RuntimeError("ZIP integrity check failed")


def main() -> None:
    win_zip = OUT_DIR / f"ScreenShare-Windows-{VERSION}.zip"
    unity_pkg = OUT_DIR / f"VRChatStreamer-YouTube-{VERSION}.unitypackage"
    sums_file = OUT_DIR / "SHA256SUMS.txt"

    build_zip(win_zip)
    if not PKG_PATH.exists():
        raise FileNotFoundError(f"Missing Unity package: {PKG_PATH}")
    shutil.copy2(PKG_PATH, unity_pkg)

    lines = [
        f"{sha256(win_zip)}  {win_zip.name}",
        f"{sha256(unity_pkg)}  {unity_pkg.name}",
    ]
    sums_file.write_text("\n".join(lines) + "\n", encoding="utf-8")
    for line in lines:
        print(line)


if __name__ == "__main__":
    main()
