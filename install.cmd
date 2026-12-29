@echo off
setlocal
set "DST=%LOCALAPPDATA%\Programs\AmberToolbox\1.2.0"
set "LAUNCH=%APPDATA%\Microsoft\Windows\Start Menu\Programs\AmberToolbox 1.2.0.lnk"
if not exist "%~dp0dist\AmberToolbox.exe" (
    echo Missing dist. Run build.cmd or use the complete release zip.
    exit /b 1
)
if exist "%DST%" (
    echo Install folder exists. No files were changed.
    exit /b 1
)
if exist "%LAUNCH%" (
    echo Start menu entry already exists. No files were changed.
    exit /b 1
)
echo Install for the current Windows user only.
echo Destination: "%DST%"
choice /C YN /M "Copy AmberToolbox and create a Start menu entry"
if errorlevel 2 exit /b 0
if not errorlevel 1 exit /b 1
mkdir "%DST%" || exit /b 1
xcopy "%~dp0dist\*" "%DST%\" /E /I /Q /H /Y >nul
if errorlevel 1 exit /b 1
powershell.exe -NoLogo -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $exe=Join-Path $env:DST 'AmberToolbox.exe'; $link=(New-Object -ComObject WScript.Shell).CreateShortcut($env:LAUNCH); $link.TargetPath=$exe; $link.WorkingDirectory=$env:DST; $link.IconLocation=$exe+',0'; $link.Description='AmberToolbox'; $link.Save()"
if errorlevel 1 exit /b 1
echo Ready: "%DST%\AmberToolbox.exe"
