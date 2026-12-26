# [PowerShell] Exercise the native loopback-only build using only a generated window.
param([switch]$Software,[switch]$Silent,[switch]$Static,[switch]$CloseEarly,[switch]$Controller,[switch]$Crash,[switch]$ControllerClose)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$root = (Resolve-Path "$PSScriptRoot\..").Path
$runtime = "$root\build\standalone\runtime"
$ff = $env:SCREENSHARE_FFMPEG_ROOT
if (!$ff) { throw "Set SCREENSHARE_FFMPEG_ROOT to an extracted FFmpeg LGPL shared folder (containing bin\ffmpeg.exe and bin\ffprobe.exe)." }
$label = "test-$([int]$Software.IsPresent)-$([int]$Silent.IsPresent)-$([int]$Static.IsPresent)-$([int]$CloseEarly.IsPresent)"
if ($Controller -or $Crash -or $ControllerClose) { $label = if ($Crash) {'crash'} elseif ($ControllerClose) {'controller-close'} else {'controller'} }
$file = "$root\build\standalone\$label.flv"
$form = New-Object System.Windows.Forms.Form
$form.FormBorderStyle = 'None'
$form.BackColor = [Drawing.Color]::RoyalBlue
$form.ClientSize = New-Object Drawing.Size(320,180)
$form.ShowInTaskbar = $false
$form.Text = 'Screen Share synthetic test'
$server = $null
$worker = $null
try {
    $server = Start-Process -FilePath "$ff\bin\ffmpeg.exe" -ArgumentList @('-nostdin','-loglevel','error','-listen','1','-i','rtmp://127.0.0.1:19463/live/test','-map','0','-c','copy','-y',('"' + $file + '"')) -WindowStyle Hidden -PassThru -RedirectStandardError "$file.receiver.log"
    Start-Sleep -Milliseconds 500
    if ($server.HasExited) {throw "Local receiver failed to start"}
    $form.Show()
    $form.Refresh()
    $audio = if ($Silent) {0} else {2}
    $worker = New-Object System.Diagnostics.Process
    if ($Controller -or $Crash -or $ControllerClose) {
        $worker.StartInfo.FileName = "$root\build\standalone\Tests.exe"
        $worker.StartInfo.Arguments = "--$label $($form.Handle.ToInt64()) $PID"
    } else { $worker.StartInfo.FileName = "$runtime\CaptureTest.exe" }
    $worker.StartInfo.UseShellExecute = $false
    $worker.StartInfo.CreateNoWindow = $true
    $worker.StartInfo.RedirectStandardInput = $true
    $worker.StartInfo.RedirectStandardOutput = $true
    $worker.StartInfo.RedirectStandardError = $true
    [void]$worker.Start()
    if (!$Controller -and !$Crash -and !$ControllerClose) {
        $worker.StandardInput.WriteLine("$($form.Handle.ToInt64()) $PID $audio $([int]$Software.IsPresent) test")
    }
    $worker.StandardInput.Close()
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $cpu = 0
    $peak = 0
    while (!$worker.HasExited -and $sw.Elapsed.TotalSeconds -lt 15) {
        $worker.Refresh()
        if (!$worker.HasExited) {
            $cpu = $worker.TotalProcessorTime.TotalSeconds
            $peak = [Math]::Max([long]$peak, $worker.PeakWorkingSet64)
        }
        [System.Windows.Forms.Application]::DoEvents()
        if (($CloseEarly -or $ControllerClose) -and $sw.Elapsed.TotalSeconds -gt 2) { $form.Close() }
        elseif (!$Static -and !$form.IsDisposed) {
            $form.BackColor = [Drawing.Color]::FromArgb(40,90,($sw.Elapsed.Milliseconds%255))
            if ($sw.Elapsed.TotalSeconds -gt 3 -and $form.ClientSize.Width -eq 320) { $form.ClientSize = New-Object Drawing.Size(240,200) }
        }
        Start-Sleep -Milliseconds 24
    }
    if (!$worker.HasExited) { throw "Publisher timeout" }
    $form.Close()
    $worker.StandardError.ReadToEnd()
    $result = $worker.StandardOutput.ReadToEnd()
    $result
    "Controller or encoder process CPU seconds: $cpu. Elapsed seconds: $([math]::Round($sw.Elapsed.TotalSeconds,2)). Peak working set MiB: $([math]::Round($peak / 1MB,1))."
    if ($CloseEarly) {
        if ($result -notmatch 'live ' -or $result -notmatch 'error closed') { throw "Source loss was not detected" }
        return
    }
    if ($worker.ExitCode -or $result -notmatch 'live ') { throw "Capture failed" }
    if ($ControllerClose) {
        if ($result -notmatch 'error closed') { throw "Controller did not receive closed error" }
        if (!$server.WaitForExit(1500)) { throw "Publisher outlived controller" }
        "PASS controller-close reported closed and released stream"
        return
    }
    if ($Controller -or $Crash) {
        if (!$server.WaitForExit(1500)) { throw "Publisher outlived controller" }
        "PASS $label released stream"
        return
    }
    if (!$server.WaitForExit(5000)) { throw "Listener timeout" }
    $probe = & "$ff\bin\ffprobe.exe" -v error -count_frames -show_entries stream=codec_name,width,height,nb_read_frames:format=duration,bit_rate -of json $file | ConvertFrom-Json
    $probe | ConvertTo-Json -Depth 4
    $video = $probe.streams | Where-Object codec_name -eq 'h264'
    $audioStream = $probe.streams | Where-Object codec_name -eq 'aac'
    if (!$video -or !$audioStream -or [int]$video.nb_read_frames -lt 105 -or [int]$audioStream.nb_read_frames -lt 215 -or [double]$probe.format.duration -lt 4.8 -or [double]$probe.format.duration -gt 5.4) { throw "Missing frames or bad timeline" }
    & "$ff\bin\ffmpeg.exe" -v error -xerror -i $file -map 0 -enc_time_base:v demux -fps_mode passthrough -f null -
    if ($LASTEXITCODE) { throw "Stream did not decode cleanly" }
    python -B "$PSScriptRoot/check_media.py" "$ff/bin" $file ([int]$Silent.IsPresent) ([int]$Static.IsPresent)
    if ($LASTEXITCODE) { throw "Bad samples or timestamps" }
} finally {
    $form.Dispose()
    foreach ($proc in @($server,$worker)) {
        if ($proc -and !$proc.HasExited) { $proc.Kill(); $proc.WaitForExit() }
        if ($proc) { $proc.Dispose() }
    }
}
