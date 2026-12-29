@echo off
setlocal
pushd "%~dp0"
if errorlevel 1 exit /b 1
dotnet publish src\AmberToolbox.App -p:AmberRootLauncher=true -r win-x64 --self-contained true -c Release -o artifacts\portable\dist
if errorlevel 1 goto fail
dotnet publish src\AmberToolbox.Cli -r win-x64 --self-contained true -c Release -o artifacts\portable\dist
if errorlevel 1 goto fail
copy /y LICENSE artifacts\portable\dist\LICENSE >nul
copy /y THIRD-PARTY-NOTICES.md artifacts\portable\dist\THIRD-PARTY-NOTICES.md >nul
xcopy "notices" "artifacts\portable\dist\notices\" /E /Y /Q /I
if errorlevel 1 goto fail
echo Ready: artifacts\portable\AmberToolbox.exe
popd
exit /b 0
:fail
popd
exit /b 1
