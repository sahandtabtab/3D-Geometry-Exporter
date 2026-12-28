@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\build.ps1"
if errorlevel 1 goto failed
echo Done. Open dist\3DGeometryExporter.exe to start.
pause
exit /b 0
:failed
echo Build failed. See the error above.
pause
exit /b 1
