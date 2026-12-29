@echo off
setlocal
if not exist "%~dp0dist\AmberToolbox.exe" (
    echo Run build.cmd first. 1>&2
    exit /b 3
)
start "" "%~dp0dist\AmberToolbox.exe"
