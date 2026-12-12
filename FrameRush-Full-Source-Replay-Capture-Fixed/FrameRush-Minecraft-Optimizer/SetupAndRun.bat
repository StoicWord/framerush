@echo off
setlocal EnableExtensions
cd /d "%~dp0"
title FrameRush - Setup and Build

set "DOTNET_DIR=%~dp0.tools\dotnet"
set "DOTNET_EXE=%DOTNET_DIR%\dotnet.exe"

if not exist "%DOTNET_EXE%" (
  echo.
  echo  FrameRush is preparing its build tools automatically.
  echo  Downloading the official Microsoft .NET 8 SDK...
  echo  This is a one-time setup. No administrator access is required.
  echo.
  if not exist ".tools" mkdir ".tools"
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$ProgressPreference='SilentlyContinue'; Invoke-WebRequest 'https://dot.net/v1/dotnet-install.ps1' -OutFile '.tools\dotnet-install.ps1'"
  if errorlevel 1 (
    echo Could not download Microsoft's installer. Check your internet connection.
    pause
    exit /b 1
  )
  powershell -NoProfile -ExecutionPolicy Bypass -File ".tools\dotnet-install.ps1" -Channel 8.0 -Architecture x64 -InstallDir "%DOTNET_DIR%"
  if errorlevel 1 (
    echo .NET setup failed.
    pause
    exit /b 1
  )
)

set "DOTNET_ROOT=%DOTNET_DIR%"
set "PATH=%DOTNET_DIR%;%PATH%"
echo.
echo  Building standalone FrameRush.exe...
"%DOTNET_EXE%" publish "FrameRushApp\FrameRush.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "publish"
if errorlevel 1 (
  echo.
  echo Build failed. The error above identifies the source file and line.
  pause
  exit /b 1
)

echo.
echo Build complete. Starting FrameRush...
start "" "%~dp0publish\FrameRush.exe"
echo.
echo Your standalone EXE is in the publish folder.
pause
