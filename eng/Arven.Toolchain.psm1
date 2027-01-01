Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Test-ArvenToolLayout {
    param([Parameter(Mandatory)]$Spec, [Parameter(Mandatory)][string]$Directory)
    foreach ($relativePath in @($Spec.executable) + @($Spec.requiredFiles)) {
        if (-not (Test-Path -LiteralPath (Join-Path $Directory $relativePath) -PathType Leaf)) { return $false }
    }
    return $true
}

function Get-ArvenArchive {
    param([Parameter(Mandatory)]$Spec, [Parameter(Mandatory)][string]$CacheDirectory)
    $cache = [IO.Path]::GetFullPath($CacheDirectory)
    New-Item -ItemType Directory -Path $cache -Force | Out-Null
    $archive = Join-Path $cache $Spec.archive
    if (Test-Path -LiteralPath $archive) {
        if ((Get-FileHash -LiteralPath $archive -Algorithm $Spec.algorithm).Hash -ne $Spec.hash) {
            throw "Cached archive checksum mismatch: $archive. Remove that file and run setup again."
        }
        return $archive
    }
    if (([Uri]$Spec.url).Scheme -ne 'https') { throw 'Tool downloads must use HTTPS.' }
    $partial = $archive + '.' + [Guid]::NewGuid().ToString('N') + '.partial'
    try {
        Write-Host ("Downloading {0} {1}..." -f $Spec.archive, $Spec.version)
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $curl = Get-Command curl.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($curl) {
            & $curl.Source --fail --location --silent --show-error --retry 2 --connect-timeout 30 --max-time 600 --output $partial $Spec.url
            if ($LASTEXITCODE -ne 0) { throw ("Tool archive download failed with curl exit code {0}." -f $LASTEXITCODE) }
        } else {
            $previousProgress = $ProgressPreference
            try {
                $ProgressPreference = 'SilentlyContinue'
                Invoke-WebRequest -UseBasicParsing -Uri $Spec.url -OutFile $partial -TimeoutSec 600
            } finally { $ProgressPreference = $previousProgress }
        }
        if ((Get-FileHash -LiteralPath $partial -Algorithm $Spec.algorithm).Hash -ne $Spec.hash) {
            throw ("Downloaded archive checksum mismatch: {0}" -f $Spec.archive)
        }
        Move-Item -LiteralPath $partial -Destination $archive
        return $archive
    } finally {
        if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial }
    }
}

function Install-ArvenTool {
    param([Parameter(Mandatory)]$Spec, [Parameter(Mandatory)][string]$Directory, [Parameter(Mandatory)][string]$CacheDirectory)
    $destination = [IO.Path]::GetFullPath($Directory)
    $marker = Join-Path $destination '.arven-install.json'
    if (Test-Path -LiteralPath $destination) {
        if (Test-Path -LiteralPath $marker -PathType Leaf) {
            $installed = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
            if ($installed.version -eq $Spec.version -and $installed.hash -eq $Spec.hash -and (Test-ArvenToolLayout $Spec $destination)) {
                Write-Host ("Already installed: {0}" -f $destination)
                return $destination
            }
        }
        throw "Tool destination already exists but does not match the pinned installation: $destination. Choose a clean checkout or remove that specific tool directory."
    }
    $archive = Get-ArvenArchive $Spec $CacheDirectory
    $parent = [IO.Path]::GetDirectoryName($destination)
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
    $stage = Join-Path $parent ('.arven-stage-' + [Guid]::NewGuid().ToString('N'))
    $stageRoot = [IO.Path]::GetFullPath($stage) + [IO.Path]::DirectorySeparatorChar
    try {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead($archive)
        try {
            foreach ($entry in $zip.Entries) {
                $entryPath = [IO.Path]::GetFullPath((Join-Path $stage $entry.FullName))
                if (-not $entryPath.StartsWith($stageRoot, [StringComparison]::OrdinalIgnoreCase)) {
                    throw 'Tool archive contains a path outside the installation directory.'
                }
            }
        } finally { $zip.Dispose() }
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, $stage)
        if (-not (Test-ArvenToolLayout $Spec $stage)) { throw 'Tool archive is missing required executable, libraries, or license files.' }
        $installation = @{version=$Spec.version;hash=$Spec.hash;source=$Spec.url}
        [IO.File]::WriteAllText((Join-Path $stage '.arven-install.json'), ($installation | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
        if (Test-Path -LiteralPath $destination) { throw 'Tool destination was created by another process.' }
        Move-Item -LiteralPath $stage -Destination $destination
        return $destination
    } finally {
        if (Test-Path -LiteralPath $stage) {
            $resolvedStage = [IO.Path]::GetFullPath($stage)
            $expectedParent = [IO.Path]::GetFullPath($parent) + [IO.Path]::DirectorySeparatorChar
            if (-not $resolvedStage.StartsWith($expectedParent, [StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetFileName($resolvedStage) -notmatch '^\.arven-stage-[0-9a-f]{32}$') {
                throw 'Refusing to clean a staging directory outside the installation parent.'
            }
            Remove-Item -LiteralPath $resolvedStage -Recurse -Force
        }
    }
}

Export-ModuleMember -Function Get-ArvenArchive, Install-ArvenTool, Test-ArvenToolLayout
