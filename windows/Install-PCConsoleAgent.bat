@echo off
setlocal
set "INSTALL_DIR=%LocalAppData%\Programs\PC Console"
set "SRC_EXE=%~dp0PCConsole.Agent.exe"
if not exist "%SRC_EXE%" (
    set "SRC_EXE=%~dp0dist\portable\PCConsole.Agent.exe"
)
if not exist "%SRC_EXE%" (
    echo Could not find PCConsole.Agent.exe next to this script or in dist\portable\.
    pause
    exit /b 1
)

echo Stopping any running PC Console Agent...
taskkill /F /IM PCConsole.Agent.exe >nul 2>&1
timeout /t 1 /nobreak >nul

echo Installing PC Console Agent to "%INSTALL_DIR%"...
if not exist "%INSTALL_DIR%" mkdir "%INSTALL_DIR%"
copy /Y "%SRC_EXE%" "%INSTALL_DIR%\PCConsole.Agent.exe" >nul
if errorlevel 1 (
    echo Failed to copy PCConsole.Agent.exe.
    pause
    exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -Command "$ws = New-Object -ComObject WScript.Shell; $s = $ws.CreateShortcut([Environment]::GetFolderPath('Desktop') + '\PC Console Agent.lnk'); $s.TargetPath = '%INSTALL_DIR%\PCConsole.Agent.exe'; $s.WorkingDirectory = '%INSTALL_DIR%'; $s.Save(); $sm = [Environment]::GetFolderPath('Programs') + '\PC Console'; New-Item -ItemType Directory -Path $sm -Force | Out-Null; $s2 = $ws.CreateShortcut($sm + '\PC Console Agent.lnk'); $s2.TargetPath = '%INSTALL_DIR%\PCConsole.Agent.exe'; $s2.WorkingDirectory = '%INSTALL_DIR%'; $s2.Save(); $s3 = $ws.CreateShortcut($sm + '\PC Console Agent (Full Sensors - Admin).lnk'); $s3.TargetPath = '%INSTALL_DIR%\PCConsole.Agent.exe'; $s3.Arguments = '--elevated'; $s3.WorkingDirectory = '%INSTALL_DIR%'; $s3.Save()"

echo.
echo Installed cleanly! Starting PC Console Agent...
start "" "%INSTALL_DIR%\PCConsole.Agent.exe"
