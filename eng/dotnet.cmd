@echo off
setlocal
if defined ARVEN_DOTNET goto custom
if exist "%~dp0..\.tools\dotnet\dotnet.exe" goto repository
where dotnet >nul 2>nul
if %ERRORLEVEL% neq 0 goto fallback
dotnet --version >nul 2>nul
if %ERRORLEVEL% equ 0 goto path
:fallback
if exist "%USERPROFILE%\.dotnet11\dotnet.exe" goto local
:path
dotnet %*
exit /b %ERRORLEVEL%
:custom
"%ARVEN_DOTNET%" %*
exit /b %ERRORLEVEL%
:repository
set "DOTNET_ROOT=%~dp0..\.tools\dotnet"
"%DOTNET_ROOT%\dotnet.exe" %*
exit /b %ERRORLEVEL%
:local
set "DOTNET_ROOT=%USERPROFILE%\.dotnet11"
"%USERPROFILE%\.dotnet11\dotnet.exe" %*
exit /b %ERRORLEVEL%
