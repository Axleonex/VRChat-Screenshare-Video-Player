# [PowerShell] Build a portable Windows .NET Framework 4.8 executable with the installed SDK compiler.
param([switch]$Test,[switch]$UiOnly)
$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot\.."
try {
    $target = 'build\standalone'
    New-Item -ItemType Directory -Force $target | Out-Null
    $sdk = (dotnet --version).Trim()
    $compiler = Join-Path (Split-Path (Get-Command dotnet.exe).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
    $fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
    $refs = 'mscorlib','System','System.Core','System.Web.Extensions','System.Drawing','System.Windows.Forms' |
        ForEach-Object { "/reference:$fx\$_.dll" }
    $options = @('/nologo','/nostdlib','/optimize+','/warnaserror+','/codepage:65001') + $refs
    $options += '/platform:x64'
    dotnet $compiler @options /target:winexe "/out:$target\ScreenShare.exe" companion\*.cs
    if ($LASTEXITCODE) { throw 'Companion build failed' }
    if (!$UiOnly) { & "$PSScriptRoot\Build-Capture.ps1" }
    if ($Test) {
        dotnet $compiler @options /define:CAPTURE_TEST /target:exe /main:Tests "/out:$target\Tests.exe" companion\*.cs tests\Tests.cs
        if ($LASTEXITCODE) { throw 'Test compilation failed' }
        python -B tests\mock_obs.py
        if ($LASTEXITCODE) { throw 'Companion checks failed' }
    }
} finally { Pop-Location }
