[CmdletBinding()]
param(
    [switch]$SkipDotNet,
    [switch]$SkipBlood,
    [string]$CacheDirectory
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitProcess -or [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString() -ne 'X64') {
    throw 'Arven setup currently supports Windows x64 from a 64-bit PowerShell process.'
}
Import-Module (Join-Path $PSScriptRoot 'Arven.Toolchain.psm1') -Force
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if ([string]::IsNullOrWhiteSpace($CacheDirectory)) { $CacheDirectory = Join-Path $root '.tools/downloads' }
$tools = Join-Path $root '.tools'
New-Item -ItemType Directory -Path $tools -Force | Out-Null
$gate = [IO.File]::Open((Join-Path $tools '.setup.lock'), [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
$previousLocation = Get-Location
try {
    Set-Location -LiteralPath $root
    $manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'toolchain.json') -Raw | ConvertFrom-Json
    $global = Get-Content -LiteralPath (Join-Path $root 'global.json') -Raw | ConvertFrom-Json
    if ($manifest.schemaVersion -ne 1 -or $manifest.dotnet.version -ne $global.sdk.version) { throw 'Toolchain manifest and global.json disagree.' }
    if (-not $SkipDotNet) {
        $dotnetDirectory = Install-ArvenTool $manifest.dotnet (Join-Path $tools 'dotnet') $CacheDirectory
        $sdkVersion = & (Join-Path $dotnetDirectory 'dotnet.exe') --version
        if ($LASTEXITCODE -ne 0 -or $sdkVersion -ne $manifest.dotnet.version) { throw 'Installed .NET SDK did not report the pinned version.' }
        Write-Host ('.NET SDK ready: ' + $sdkVersion)
    }
    if (-not $SkipBlood) {
        $bloodDirectory = Install-ArvenTool $manifest.blood (Join-Path $tools ('blood/v' + $manifest.blood.version)) $CacheDirectory
        $bloodVersion = & (Join-Path $bloodDirectory 'bin/blood.exe') --version
        if ($LASTEXITCODE -ne 0 -or $bloodVersion -notlike ('blood ' + $manifest.blood.version + ' *')) { throw 'Installed Blood did not report the pinned version.' }
        Write-Host ('Blood ready: ' + $bloodVersion)
    }
    Write-Host 'Setup complete. Run .\arven.cmd doctor to inspect optional native dependencies.'
} finally { Set-Location -LiteralPath $previousLocation.Path; $gate.Dispose() }
