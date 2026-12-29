@echo off
setlocal
pushd "%~dp0"
if errorlevel 1 exit /b 1
if /i "%~1"=="--no-restore" goto compile
dotnet restore AmberToolbox.slnx
if errorlevel 1 goto fail
:compile
dotnet build AmberToolbox.slnx -c Release --no-restore
if errorlevel 1 goto fail
dotnet test AmberToolbox.slnx -c Release --no-build
if errorlevel 1 goto fail
dotnet publish src\AmberToolbox.Cli -c Release --no-build --no-restore -o dist
if errorlevel 1 goto fail
dotnet publish src\AmberToolbox.App -c Release --no-build --no-restore -o dist -p:AmberRootLauncher=true
if errorlevel 1 goto fail
copy /y LICENSE dist\LICENSE >nul
if errorlevel 1 goto fail
copy /y THIRD-PARTY-NOTICES.md dist\THIRD-PARTY-NOTICES.md >nul
if errorlevel 1 goto fail
if not exist dist\notices mkdir dist\notices
copy /y notices\*.txt dist\notices\ >nul
if errorlevel 1 goto fail
echo Ready: AmberToolbox.exe and dist\amber.exe
popd
exit /b 0
:fail
popd
exit /b 1
