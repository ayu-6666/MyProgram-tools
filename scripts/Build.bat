@echo off
setlocal EnableExtensions
set "NO_PAUSE=0"
if /i "%~1"=="--no-pause" set "NO_PAUSE=1"

call :run_build
set "RC=%ERRORLEVEL%"

echo.
if not "%RC%"=="0" (
  echo [ERROR] Build failed with exit code %RC%.
) else (
  echo [OK] Build finished.
)

if "%NO_PAUSE%"=="0" pause
exit /b %RC%

:run_build
cd /d "%~dp0\.."
set "SLN=%CD%\HtmlBase64Embedder.sln"
set "MSBUILD="

set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if exist "%VSWHERE%" (
  for /f "usebackq delims=" %%I in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do (
    if not defined MSBUILD set "MSBUILD=%%I"
  )
)

if not defined MSBUILD (
  for %%E in (Community Professional Enterprise BuildTools) do (
    for %%V in (18 2022 2019) do (
      if not defined MSBUILD if exist "%ProgramFiles%\Microsoft Visual Studio\%%V\%%E\MSBuild\Current\Bin\MSBuild.exe" set "MSBUILD=%ProgramFiles%\Microsoft Visual Studio\%%V\%%E\MSBuild\Current\Bin\MSBuild.exe"
      if not defined MSBUILD if exist "%ProgramFiles(x86)%\Microsoft Visual Studio\%%V\%%E\MSBuild\Current\Bin\MSBuild.exe" set "MSBUILD=%ProgramFiles(x86)%\Microsoft Visual Studio\%%V\%%E\MSBuild\Current\Bin\MSBuild.exe"
    )
  )
)

if not defined MSBUILD (
  echo [ERROR] MSBuild.exe not found. Install Visual Studio 2019/2022/2026 or Build Tools with the .NET desktop development workload.
  exit /b 1
)

echo %MSBUILD% | findstr /I /C:"\Microsoft.NET\Framework" >nul
if not errorlevel 1 (
  echo [ERROR] Refusing legacy .NET Framework MSBuild: %MSBUILD%
  echo Install Visual Studio Build Tools. PackageReference restore needs MSBuild 15 or newer.
  exit /b 1
)

echo [INFO] MSBuild: %MSBUILD%
echo [INFO] Restore NuGet packages and rebuild Release ^| Any CPU...
"%MSBUILD%" "%SLN%" /restore /t:Rebuild /p:Configuration=Release /p:Platform="Any CPU" /p:RestorePackagesConfig=true /m /v:m
if errorlevel 1 (
  echo [ERROR] Build failed.
  exit /b 1
)

if not exist "%CD%\HtmlBase64Embedder\bin\Release\HtmlBase64Embedder.exe" (
  echo [ERROR] Build finished without HtmlBase64Embedder\bin\Release\HtmlBase64Embedder.exe
  exit /b 1
)

if not exist "%CD%\ChmGenerator\bin\Release\ChmGenerator.exe" (
  echo [ERROR] Build finished without ChmGenerator\bin\Release\ChmGenerator.exe
  exit /b 1
)

if not exist "%CD%\FavIconMaker\bin\Release\net8.0-windows\FavIconMaker.exe" (
  echo [ERROR] Build finished without FavIconMaker\bin\Release\net8.0-windows\FavIconMaker.exe
  exit /b 1
)

if not exist "%CD%\ChibiAnimeStudio\bin\Release\net8.0-windows\ChibiAnimeStudio.exe" (
  echo [ERROR] Build finished without ChibiAnimeStudio\bin\Release\net8.0-windows\ChibiAnimeStudio.exe
  exit /b 1
)

echo [OK] Build completed:
echo      HtmlBase64Embedder\bin\Release\HtmlBase64Embedder.exe
echo      ChmGenerator\bin\Release\ChmGenerator.exe
echo      FavIconMaker\bin\Release\net8.0-windows\FavIconMaker.exe
echo      ChibiAnimeStudio\bin\Release\net8.0-windows\ChibiAnimeStudio.exe
exit /b 0
