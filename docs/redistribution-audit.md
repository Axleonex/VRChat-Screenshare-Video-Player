# Third-Party Redistribution & Code-Signing Audit

Status: **Hold public redistribution until resolved.** Local evaluation kits include upstream FFmpeg source (`FFmpeg-9a9b70bb8c.tar.gz`), `LICENSE.txt` (LGPLv3), `COPYING.GPLv3`, and `NOTICE.txt`, but the currently bundled BtbN FFmpeg DLLs statically link dozens of third-party libraries whose individual license notices and source obligations are not bundled.

## 1. Current Binary Fixture

- **Archive:** `ffmpeg-n9.0-latest-win64-lgpl-shared-9.0.zip` (BtbN FFmpeg-Builds)
- **FFmpeg commit:** `9a9b70bb8c` (`n9.0.2-35-g9a9b70bb8c-20261023`)
- **FFmpeg flags:** `--enable-version3 --enable-shared --disable-static` (no `--enable-gpl`, so FFmpeg itself is LGPLv3+)
- **Redistributed DLLs:** `avcodec-63.dll`, `avformat-63.dll`, `avutil-61.dll`, `swscale-10.dll`, `swresample-7.dll`
- **Executables:** `ScreenShare.exe` (.NET Framework 4.8, unsigned) and `runtime/Capture.exe` (MSVC C++20 static CRT `/MT`, unsigned)

## 2. What `Capture.exe` Actually Uses vs. What BtbN Ships

`companion/Capture.cpp` and `companion/Capture.h` only invoke:
- **Encoders:** `h264_nvenc` (ffnvcodec header loader), `h264_amf` (AMF header loader), `h264_mf` (Windows Media Foundation), `libopenh264` (software fallback), native FFmpeg `aac`
- **Muxer / protocol:** native FFmpeg `flv` muxer, native FFmpeg `rtmp` / `tcp` protocol
- **Scaling / hardware context:** `libswscale`, `d3d11va`

However, BtbN's general-purpose LGPL shared build statically compiles in ~45 additional external libraries that `Capture.exe` never calls:

| Category | Statically linked in BtbN DLLs (from `ffmpeg -version`) | Needed by `Capture.exe`? |
| --- | --- | --- |
| H.264 / GPU headers | `ffnvcodec`, `amf`, `libopenh264` | **Yes** (`libopenh264` is BSD-2-Clause; Cisco patent terms apply to H.264 binaries) |
| Unused LGPL / copyleft libs | `gmp`, `libopencore-amrnb`, `libopencore-amrwb`, `libmp3lame`, `libtwolame`, `libaribb24`, `libaribcaption`, `libbluray`, `libgme`, `libsoxr`, `libzvbi`, `liblcevc-dec`, `libplacebo`, `librsvg`, `libfribidi`, `libvmaf`, `libuavs3d`, `lv2`, `openal`, `libssh`, `libzmq` (MPLv2) | No |
| Unused permissive / mixed libs | `zlib`, `lzma`, `iconv`, `libxml2`, `fontconfig`, `libharfbuzz`, `libfreetype`, `lcms2`, `libdav1d`, `libvorbis`, `librav1e`, `libaom`, `chromaprint`, `libkvazaar`, `libass`, `libjxl`, `libopus`, `librist`, `libtheora`, `libvpx`, `libwebp`, `libvpl`, `liboapv`, `libopenjpeg`, `libopenmpt`, `sdl2`, `libsnappy`, `libsrt`, `libsvtav1`, `libvvenc`, `libzimg`, `whisper` | No |
| Runtime / toolchain | MinGW-w64 / GCC 16.2 (`libgcc`, `libstdc++`, `libgomp`, `winpthreads`) | Required by MinGW DLLs |

## 3. Fastest Clean Path to Public Redistribution

Instead of collecting ~45 third-party source archives and license notices for codecs `Capture.exe` never calls:

1. **Build a minimal LGPL shared FFmpeg (`--disable-everything`)** from upstream `9a9b70bb8c` (or latest release tag) enabling only:
   - `--enable-shared --disable-static --disable-programs --disable-doc --disable-autodetect`
   - `--enable-d3d11va --enable-ffnvcodec --enable-amf --enable-mediafoundation`
   - `--enable-encoder=h264_nvenc,h264_amf,h264_mf,aac` (plus `--enable-libopenh264 --enable-encoder=libopenh264` if keeping software fallback, or rely on Windows Media Foundation software `h264_mf` to eliminate `libopenh264` entirely)
   - `--enable-muxer=flv --enable-protocol=rtmp,tcp --enable-swscale`
2. **Verify license surface:**
   - Without `libopenh264` and `--enable-version3` libs, FFmpeg builds under **LGPLv2.1+** with zero third-party static codec libraries and shrinks the runtime from ~119 MB to <10 MB.
   - If keeping `libopenh264`, include OpenH264's BSD-2-Clause notice and review Cisco's binary/patent redistribution terms (or load Cisco's official binary plugin).
3. **Sign both Windows executables:**
   - Sign `ScreenShare.exe` and `runtime/Capture.exe` with an Authenticode code-signing certificate (EV or Azure Trusted Signing) to eliminate Windows SmartScreen warnings.
4. **Update `docs/delivery-dependencies.lock.json` and `scripts/package-standalone.py`** to pin the new minimal FFmpeg archive SHA-256 and matching source tarball.
