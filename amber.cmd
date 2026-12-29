@echo off
setlocal
if not exist "%~dp0dist\amber.exe" (
    echo Run build.cmd first. 1>&2
    exit /b 3
)
"%~dp0dist\amber.exe" %*
exit /b %errorlevel%
