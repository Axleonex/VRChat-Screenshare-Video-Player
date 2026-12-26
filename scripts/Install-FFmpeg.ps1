param(
    [string]$RuntimeDir = "",
    [string]$ZipPath = ""
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$requiredDlls = @(
    'avcodec-63.dll',
    'avformat-63.dll',
    'avutil-61.dll',
    'swscale-10.dll',
    'swresample-7.dll'
)

if (-not $RuntimeDir) {
    $hereRuntime = Join-Path $PSScriptRoot 'runtime'
    $buildRuntime = Join-Path $PSScriptRoot '..\build\standalone\runtime'
    if (Test-Path (Join-Path $hereRuntime 'Capture.exe')) {
        $RuntimeDir = $hereRuntime
    } elseif (Test-Path $buildRuntime) {
        $RuntimeDir = (Resolve-Path $buildRuntime).Path
    } else {
        $RuntimeDir = $hereRuntime
    }
}

New-Item -ItemType Directory -Force -Path $RuntimeDir | Out-Null

$tempZip = $null
try {
    if ($ZipPath) {
        if (-not (Test-Path $ZipPath)) { throw "FFmpeg archive not found: $ZipPath" }
        $archivePath = (Resolve-Path $ZipPath).Path
        Write-Host "Using local FFmpeg archive: $archivePath"
    } else {
        $defaultUrl = 'https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/latest/ffmpeg-n9.1-latest-win64-lgpl-shared-9.1.zip'
        $downloadUrl = $defaultUrl
        $tempZip = Join-Path $env:TEMP ("screenshare-ffmpeg-" + [guid]::NewGuid().ToString('N') + '.zip')
        Write-Host "Downloading FFmpeg LGPL shared runtime from FFmpeg-Builds..."
        try {
            Invoke-WebRequest -Uri $downloadUrl -OutFile $tempZip -UseBasicParsing
        } catch {
            Write-Host "Default n9.1 URL unavailable; querying FFmpeg-Builds latest release..."
            $release = Invoke-RestMethod -Uri 'https://api.github.com/repos/FFmpeg-Builds/FFmpeg-Builds/releases/tags/latest' -Headers @{ 'User-Agent' = 'VRChat-Screenshare-Video-Player' }
            $asset = $release.assets | Where-Object { $_.name -match '^ffmpeg-n9\.\d+-latest-win64-lgpl-shared.*\.zip$' } | Select-Object -First 1
            if (-not $asset) {
                throw "Could not locate a compatible FFmpeg 9.x LGPL shared archive (ABI avcodec-63) on FFmpeg-Builds."
            }
            $downloadUrl = $asset.browser_download_url
            Write-Host "Downloading $($asset.name)..."
            Invoke-WebRequest -Uri $downloadUrl -OutFile $tempZip -UseBasicParsing
        }
        $archivePath = $tempZip
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        $entries = @{}
        foreach ($e in $zip.Entries) {
            if ($e.FullName -match '/bin/([^/]+\.dll)$') {
                $entries[$Matches[1].ToLowerInvariant()] = $e
            } elseif ($e.FullName -match '^[^/]+/LICENSE\.txt$') {
                $entries['license.txt'] = $e
            }
        }

        $missing = @($requiredDlls | Where-Object { -not $entries.ContainsKey($_.ToLowerInvariant()) })
        if ($missing.Count -gt 0) {
            throw "FFmpeg archive is missing required ABI DLLs: $($missing -join ', ')"
        }

        foreach ($dll in $requiredDlls) {
            $dest = Join-Path $RuntimeDir $dll
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entries[$dll.ToLowerInvariant()], $dest, $true)
        }
        if ($entries.ContainsKey('license.txt')) {
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entries['license.txt'], (Join-Path $RuntimeDir 'FFMPEG-LICENSE.txt'), $true)
        }
    } finally {
        $zip.Dispose()
    }

    Write-Host ""
    Write-Host "FFmpeg runtime installed into: $RuntimeDir"
    Write-Host "You can now launch ScreenShare.exe."
} finally {
    if ($tempZip -and (Test-Path $tempZip)) {
        Remove-Item -Force $tempZip -ErrorAction SilentlyContinue
    }
}
