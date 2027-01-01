@echo off
setlocal
"%~dp0eng\dotnet.cmd" run --project "%~dp0src\Arven.Cli\Arven.Cli.csproj" --verbosity quiet --no-launch-profile -- %*
