[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
[xml]$buildProperties = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw
$version = $buildProperties.Project.PropertyGroup.Version
$packages = Join-Path $root 'artifacts/packages'
New-Item -ItemType Directory -Path $packages -Force | Out-Null
$stage = Join-Path $packages ('.arven-package-' + [Guid]::NewGuid().ToString('N'))
$archive = Join-Path $packages ("arven-$version-win-x64.zip")
$partial = $archive + '.' + [Guid]::NewGuid().ToString('N') + '.partial'
$previousLocation = Get-Location
try {
    Set-Location -LiteralPath $root
    & ./eng/dotnet.cmd publish src/Arven.Cli/Arven.Cli.csproj --configuration Release --no-restore --no-self-contained -p:UseAppHost=false -p:DebugType=None -p:DebugSymbols=false --output $stage --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Arven CLI publish failed. Run a locked restore first.' }
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD_PARTY_NOTICES.md'), (Join-Path $root 'SECURITY.md'), (Join-Path $root 'CHANGELOG.md') -Destination $stage
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'package-assets/README.md'), (Join-Path $PSScriptRoot 'package-assets/README.zh-CN.md') -Destination $stage
    Copy-Item -LiteralPath (Join-Path $root 'docs') -Destination $stage -Recurse
    $exampleRoot = Join-Path $stage 'examples'
    New-Item -ItemType Directory -Path $exampleRoot | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $root 'examples') -File -Filter '*.arven' | Copy-Item -Destination $exampleRoot
    $launcher = '@echo off' + "`r`n" + 'setlocal' + "`r`n" + 'if defined ARVEN_DOTNET goto custom' + "`r`n" + 'dotnet "%~dp0arven.dll" %*' + "`r`n" + 'exit /b %ERRORLEVEL%' + "`r`n" + ':custom' + "`r`n" + '"%ARVEN_DOTNET%" "%~dp0arven.dll" %*' + "`r`n" + 'exit /b %ERRORLEVEL%' + "`r`n"
    [IO.File]::WriteAllText((Join-Path $stage 'arven.cmd'), $launcher, [Text.ASCIIEncoding]::new())
    foreach ($required in @('arven.dll','Arven.Compiler.dll','arven.runtimeconfig.json','arven.deps.json','arven.cmd','LICENSE','THIRD_PARTY_NOTICES.md')) {
        if (-not (Test-Path -LiteralPath (Join-Path $stage $required) -PathType Leaf)) { throw ("Package file missing: $required") }
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $partial)
    Move-Item -LiteralPath $partial -Destination $archive -Force
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText(($archive + '.sha256'), ($hash + '  ' + [IO.Path]::GetFileName($archive) + "`n"), [Text.UTF8Encoding]::new($false))
    Write-Host ("Package: $archive")
    Write-Host ("SHA256: $hash")
} finally {
    Set-Location -LiteralPath $previousLocation.Path
    if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial }
    if (Test-Path -LiteralPath $stage) {
        $resolvedStage = [IO.Path]::GetFullPath($stage)
        if (-not $resolvedStage.StartsWith([IO.Path]::GetFullPath($packages) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetFileName($resolvedStage) -notmatch '^\.arven-package-[0-9a-f]{32}$') { throw 'Invalid package staging path.' }
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
