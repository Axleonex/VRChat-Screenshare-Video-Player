# [PowerShell] MSVC 2022 x64, Windows 11 SDK, project-pinned FFmpeg shared archive.
param([switch]$Test,[string]$FFmpegRoot = $env:SCREENSHARE_FFMPEG_ROOT)
$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot\.."
try {
    if (!$FFmpegRoot) {
        throw 'Set -FFmpegRoot or the SCREENSHARE_FFMPEG_ROOT environment variable to an extracted FFmpeg LGPL shared folder (containing include/, lib/, bin/).'
    }
    $ff = (Resolve-Path $FFmpegRoot).Path
    $pin = (Get-Content docs/delivery-dependencies.lock.json -Raw | ConvertFrom-Json).localFixture.tools
    if ((Get-FileHash "$ff/bin/ffmpeg.exe").Hash -ne $pin.ffmpegExeSha256) {throw 'Unexpected FFmpeg release'}
    $vs = & "$([Environment]::GetFolderPath('ProgramFilesX86'))\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) {throw 'MSVC x64 required'}
    $dev = Join-Path $vs 'Common7\Tools\Microsoft.VisualStudio.DevShell.dll'
    Import-Module $dev
    Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64' | Out-Null
    $dest = "$PWD\build\standalone\runtime"
    New-Item -ItemType Directory -Force $dest | Out-Null
    $flags = @('/nologo','/std:c++20','/EHsc','/O2','/MT','/W3','/utf-8','/permissive-','/DUNICODE','/D_UNICODE',"/I$ff\include","/Fo$dest\..\Capture.obj",'companion\Capture.cpp')
    $libs = @('/link',"/LIBPATH:$ff\lib",'avcodec.lib','avformat.lib','avutil.lib','swscale.lib','d3d11.lib','windowsapp.lib','ole32.lib','user32.lib')
    $name = 'Capture.exe'
    if ($Test) { $name='CaptureTest.exe'; $flags = @('/DSCREEN_TEST') + $flags }
    cl.exe @flags "/Fe$dest\$name" @libs
    if ($LASTEXITCODE) { throw 'Native capture compilation failed' }
    foreach ($dll in 'avcodec-63.dll','avformat-63.dll','avutil-61.dll','swscale-10.dll','swresample-7.dll') {
        Copy-Item -LiteralPath "$ff/bin/$dll" -Destination $dest -Force
    }
    Copy-Item -LiteralPath "$ff/LICENSE.txt" -Destination $dest -Force
} finally { Pop-Location }
