@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-FFmpeg.ps1" %*
set EXITCODE=%ERRORLEVEL%
if not "%EXITCODE%"=="0" (
    echo.
    echo FFmpeg installation failed. See the error above.
    pause
) else (
    echo.
    pause
)
exit /b %EXITCODE%
