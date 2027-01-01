[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Arven.Toolchain.psm1') -Force
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$temporaryParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$identifier = 'Arven script tests 中文 ' + [Guid]::NewGuid().ToString('N')
$temporaryRoot = [IO.Path]::GetFullPath((Join-Path $temporaryParent $identifier))
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$windowsPowerShell = Join-Path ([Environment]::GetFolderPath('System')) 'WindowsPowerShell/v1.0/powershell.exe'
$results = [Collections.Generic.List[object]]::new()

function Assert-Condition {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw $Message }
}

function Assert-Fails {
    param([scriptblock]$Action, [string]$MessagePattern, [type]$ExceptionType)
    $observed = $null
    try { & $Action | Out-Null } catch { $observed = $_ }
    Assert-Condition ($null -ne $observed) 'Expected the operation to fail.'
    if ($null -ne $ExceptionType) {
        $cause = $observed.Exception
        while ($null -ne $cause -and -not $ExceptionType.IsInstanceOfType($cause)) { $cause = $cause.InnerException }
        Assert-Condition ($null -ne $cause) ('Unexpected failure type: ' + $observed.Exception.Message)
    } else {
        Assert-Condition ($observed.Exception.Message -match $MessagePattern) (
            'Unexpected failure: ' + $observed.Exception.Message)
    }
}

function Invoke-ScriptTest {
    param([string]$Name, [scriptblock]$Action)
    try {
        & $Action
        $results.Add([pscustomobject]@{ name = $Name; passed = $true })
        Write-Host ('PASS ' + $Name)
    } catch {
        $results.Add([pscustomobject]@{ name = $Name; passed = $false })
        Write-Host ('FAIL ' + $Name)
        Write-Host ($_ | Out-String)
    }
}

function New-TestArchive {
    param([string]$Name, [object[]]$Entries)
    $caseDirectory = Join-Path $temporaryRoot $Name
    $cache = Join-Path $caseDirectory 'cache'
    New-Item -ItemType Directory -Path $cache -Force | Out-Null
    $archiveName = $Name + '.zip'
    $archivePath = Join-Path $cache $archiveName
    $zip = [IO.Compression.ZipFile]::Open($archivePath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($item in $Entries) {
            $entry = $zip.CreateEntry($item.name)
            $writer = [IO.StreamWriter]::new($entry.Open(), [Text.UTF8Encoding]::new($false))
            try { $writer.Write($item.content) } finally { $writer.Dispose() }
        }
    } finally { $zip.Dispose() }
    $spec = [pscustomobject]@{
        version = '1.0.0'
        archive = $archiveName
        url = 'https://invalid.example/arven-script-tests/' + $archiveName
        algorithm = 'SHA256'
        hash = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
        executable = 'bin/tool.exe'
        requiredFiles = @('share/runtime.txt', 'LICENSE')
    }
    return [pscustomobject]@{
        root = $caseDirectory; cache = $cache; archive = $archivePath
        destination = (Join-Path $caseDirectory 'installed tool 中文'); spec = $spec
    }
}

function Get-ValidEntries {
    return @(
        [pscustomobject]@{ name = 'bin/tool.exe'; content = 'local test fixture, never executed' }
        [pscustomobject]@{ name = 'share/runtime.txt'; content = 'runtime fixture' }
        [pscustomobject]@{ name = 'LICENSE'; content = 'fixture license' }
    )
}

function Assert-NoPartialInstallation {
    param($Case)
    Assert-Condition (-not (Test-Path -LiteralPath $Case.destination)) 'A failed install left its destination behind.'
    $stages = @(Get-ChildItem -LiteralPath $Case.root -Force -Directory | Where-Object Name -Like '.arven-stage-*')
    Assert-Condition ($stages.Count -eq 0) 'A failed install left a staging directory behind.'
    $partials = @(Get-ChildItem -LiteralPath $Case.cache -Force -File | Where-Object Name -Like '*.partial')
    Assert-Condition ($partials.Count -eq 0) 'A failed install left a partial archive behind.'
}

function New-MiniRepository {
    param([string]$Name)
    $miniRoot = Join-Path $temporaryRoot $Name
    $miniEng = Join-Path $miniRoot 'eng'
    New-Item -ItemType Directory -Path $miniEng -Force | Out-Null
    foreach ($file in @('setup.ps1', 'Arven.Toolchain.psm1', 'toolchain.json')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $miniEng
    }
    Copy-Item -LiteralPath (Join-Path $repositoryRoot 'global.json') -Destination $miniRoot
    return $miniRoot
}

function New-DownloadProbe {
    param([string]$Name, [int]$CurlExit = 0)
    $case = New-TestArchive $Name (Get-ValidEntries)
    $fixture = Join-Path $case.root 'download-fixture.zip'
    Copy-Item -LiteralPath $case.archive -Destination $fixture
    Remove-Item -LiteralPath $case.archive
    $downloader = @'
$outputIndex = [Array]::IndexOf([string[]]$args, '--output')
if ($outputIndex -lt 0) { throw 'The downloader did not receive an output path.' }
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'downloaded-by.txt'), [IO.Path]::GetFileName($PSCommandPath))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'download-fixture.zip') -Destination $args[$outputIndex + 1]
exit __EXIT_CODE__
'@
    $candidates = foreach ($name in @('first curl.ps1', 'second curl.ps1')) {
        $path = Join-Path $case.root $name
        [IO.File]::WriteAllText($path, $downloader.Replace('__EXIT_CODE__', [string]$CurlExit), [Text.UTF8Encoding]::new($false))
        [pscustomobject]@{ Source = $path }
    }
    return [pscustomobject]@{ case = $case; fixture = $fixture; candidates = @($candidates); marker = (Join-Path $case.root 'downloaded-by.txt') }
}

function Invoke-DownloadProbe {
    param($Probe, [int]$CandidateCount = 2)
    $candidates = @($Probe.candidates | Select-Object -First $CandidateCount)
    $module = Get-Module Arven.Toolchain
    & $module {
        param($Spec, $Cache, $Candidates, $Fixture, $Marker)
        $script:ArvenTestCandidates = $Candidates
        $script:ArvenTestFixture = $Fixture
        $script:ArvenTestMarker = $Marker
        function script:Get-Command {
            param($Name, $CommandType, $ErrorAction)
            if ($Name -ne 'curl.exe' -or $CommandType -ne 'Application') { throw 'Unexpected command discovery request.' }
            $script:ArvenTestCandidates
        }
        function script:Invoke-WebRequest {
            param([switch]$UseBasicParsing, $Uri, $OutFile, $TimeoutSec)
            [IO.File]::WriteAllText($script:ArvenTestMarker, 'web-request')
            Copy-Item -LiteralPath $script:ArvenTestFixture -Destination $OutFile
        }
        try { Get-ArvenArchive $Spec $Cache } finally {
            Remove-Item -LiteralPath Function:\Get-Command, Function:\Invoke-WebRequest
            Remove-Variable -Scope Script -Name ArvenTestCandidates, ArvenTestFixture, ArvenTestMarker
        }
    } $Probe.case.spec $Probe.case.cache $candidates $Probe.fixture $Probe.marker
}

function Invoke-SourceLauncherProbe {
    param([string]$Name, [string]$Operand, [int]$ExitCode = 0)
    $miniRoot = Join-Path $temporaryRoot ('launcher ' + $Name)
    $miniEng = Join-Path $miniRoot 'eng'
    New-Item -ItemType Directory -Path $miniEng -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repositoryRoot 'arven.cmd') -Destination $miniRoot
    $capturePath = Join-Path $miniRoot 'arguments.json'
    $captureScript = @'
$result = [pscustomobject]@{ arguments = @($args); directory = (Get-Location).Path }
[IO.File]::WriteAllText($env:ARVEN_SCRIPT_CAPTURE, ($result | ConvertTo-Json -Depth 3), [Text.UTF8Encoding]::new($false))
exit ([int]$env:ARVEN_SCRIPT_EXIT)
'@
    [IO.File]::WriteAllText((Join-Path $miniEng 'capture.ps1'), $captureScript, [Text.UTF8Encoding]::new($false))
    $stub = '@echo off' + "`r`n" + '"' + $windowsPowerShell + '" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%~dp0capture.ps1" %*' + "`r`n" + 'exit /b %ERRORLEVEL%' + "`r`n"
    [IO.File]::WriteAllText((Join-Path $miniEng 'dotnet.cmd'), $stub, [Text.ASCIIEncoding]::new())
    $process = [Diagnostics.Process]::new()
    $process.StartInfo.FileName = $env:ComSpec
    # Expand the test operand once at the caller, so literal percent text reaches the launcher.
    $process.StartInfo.Arguments = '/d /s /c ""' + (Join-Path $miniRoot 'arven.cmd') + '" emit "%ARVEN_SCRIPT_OPERAND%" --json"'
    $process.StartInfo.WorkingDirectory = $temporaryRoot
    $process.StartInfo.UseShellExecute = $false
    $process.StartInfo.CreateNoWindow = $true
    $process.StartInfo.RedirectStandardOutput = $true
    $process.StartInfo.RedirectStandardError = $true
    $process.StartInfo.EnvironmentVariables['ARVEN_SCRIPT_CAPTURE'] = $capturePath
    $process.StartInfo.EnvironmentVariables['ARVEN_SCRIPT_EXIT'] = [string]$ExitCode
    $process.StartInfo.EnvironmentVariables['ARVEN_SCRIPT_OPERAND'] = $Operand
    try {
        [void]$process.Start()
        $launcherOutput = $process.StandardOutput.ReadToEnd() + $process.StandardError.ReadToEnd()
        $process.WaitForExit()
        $launcherExit = $process.ExitCode
        Assert-Condition ($launcherExit -eq $ExitCode) ('Launcher exit changed: ' + $launcherExit + '; ' + ($launcherOutput | Out-String))
        $captured = [IO.File]::ReadAllText($capturePath) | ConvertFrom-Json
        $expected = @('run', '--project', (Join-Path $miniRoot 'src/Arven.Cli/Arven.Cli.csproj'), '--verbosity', 'quiet', '--no-launch-profile', '--', 'emit', $Operand, '--json')
        Assert-Condition ($captured.arguments.Count -eq $expected.Count) 'The launcher changed the number of arguments.'
        for ($index = 0; $index -lt $expected.Count; $index++) {
            Assert-Condition ($captured.arguments[$index] -ceq $expected[$index]) ('Launcher argument ' + $index + ' changed: expected <' + $expected[$index] + '>; actual <' + $captured.arguments[$index] + '>.')
        }
        Assert-Condition ($captured.directory -eq $temporaryRoot) 'The launcher changed the caller working directory.'
    } finally { $process.Dispose() }
}

try {
    New-Item -ItemType Directory -Path $temporaryRoot | Out-Null

    Invoke-ScriptTest 'cached archive with matching hash returns the exact archive' {
        $case = New-TestArchive 'valid-cache' (Get-ValidEntries)
        $actual = Get-ArvenArchive $case.spec $case.cache
        Assert-Condition ($actual -eq $case.archive) 'The cached archive path changed.'
    }

    Invoke-ScriptTest 'bad cached hash is rejected without deleting the cache' {
        $case = New-TestArchive 'bad-cache' (Get-ValidEntries)
        [IO.File]::AppendAllText($case.archive, 'tampered')
        Assert-Fails { Get-ArvenArchive $case.spec $case.cache } 'Cached archive checksum mismatch'
        Assert-Condition (Test-Path -LiteralPath $case.archive -PathType Leaf) 'A mismatched cache was unexpectedly deleted.'
    }

    Invoke-ScriptTest 'uncached HTTP download is rejected before any request' {
        $case = New-TestArchive 'reject-http' (Get-ValidEntries)
        Remove-Item -LiteralPath $case.archive
        $case.spec.url = 'http://invalid.example/never-requested.zip'
        Assert-Fails { Get-ArvenArchive $case.spec $case.cache } 'Tool downloads must use HTTPS'
        Assert-NoPartialInstallation $case
    }

    Invoke-ScriptTest 'complete layout is accepted and missing license is rejected' {
        $case = New-TestArchive 'layout' (Get-ValidEntries)
        [IO.Compression.ZipFile]::ExtractToDirectory($case.archive, $case.destination)
        Assert-Condition (Test-ArvenToolLayout $case.spec $case.destination) 'A complete layout was rejected.'
        Remove-Item -LiteralPath (Join-Path $case.destination 'LICENSE')
        Assert-Condition (-not (Test-ArvenToolLayout $case.spec $case.destination)) 'A layout without its required license was accepted.'
    }

    Invoke-ScriptTest 'valid local archive installs in a Unicode directory with a marker' {
        $case = New-TestArchive 'install' (Get-ValidEntries)
        $actual = Install-ArvenTool $case.spec $case.destination $case.cache
        Assert-Condition ($actual -eq $case.destination) 'The returned installation path changed.'
        Assert-Condition (Test-ArvenToolLayout $case.spec $actual) 'The installed tool is incomplete.'
        $marker = Get-Content -LiteralPath (Join-Path $actual '.arven-install.json') -Raw | ConvertFrom-Json
        Assert-Condition ($marker.version -eq $case.spec.version -and $marker.hash -eq $case.spec.hash) 'The installation marker does not identify the pinned archive.'
        Assert-Condition ((Get-Content -LiteralPath (Join-Path $actual 'share/runtime.txt') -Raw) -eq 'runtime fixture') 'The installed content changed.'
    }

    Invoke-ScriptTest 'repeat installation is idempotent without requiring the cache' {
        $case = New-TestArchive 'idempotent' (Get-ValidEntries)
        Install-ArvenTool $case.spec $case.destination $case.cache | Out-Null
        $runtime = Join-Path $case.destination 'share/runtime.txt'
        $originalTime = [IO.File]::GetLastWriteTimeUtc($runtime)
        Remove-Item -LiteralPath $case.archive
        $actual = Install-ArvenTool $case.spec $case.destination $case.cache
        Assert-Condition ($actual -eq $case.destination) 'The repeated install returned another directory.'
        Assert-Condition ([IO.File]::GetLastWriteTimeUtc($runtime) -eq $originalTime) 'The repeated install rewrote the installed file.'
        Assert-Condition (-not (Test-Path -LiteralPath $case.archive)) 'The repeated install accessed or recreated the missing cache.'
    }

    Invoke-ScriptTest 'existing user directory is rejected without overwriting content' {
        $case = New-TestArchive 'foreign-directory' (Get-ValidEntries)
        New-Item -ItemType Directory -Path $case.destination | Out-Null
        $sentinel = Join-Path $case.destination 'user.txt'
        [IO.File]::WriteAllText($sentinel, 'user owned')
        Assert-Fails { Install-ArvenTool $case.spec $case.destination $case.cache } 'Tool destination already exists'
        Assert-Condition ([IO.File]::ReadAllText($sentinel) -eq 'user owned') 'The user-owned content was changed.'
        Assert-Condition (-not (Test-Path -LiteralPath (Join-Path $case.destination '.arven-install.json'))) 'The user-owned directory was marked as installed.'
    }

    Invoke-ScriptTest 'existing file destination is rejected without changing the file' {
        $case = New-TestArchive 'foreign-file' (Get-ValidEntries)
        [IO.File]::WriteAllText($case.destination, 'user owned file')
        Assert-Fails { Install-ArvenTool $case.spec $case.destination $case.cache } 'Tool destination already exists'
        Assert-Condition ([IO.File]::ReadAllText($case.destination) -eq 'user owned file') 'The user-owned file was changed.'
    }

    Invoke-ScriptTest 'installed marker with another hash is rejected' {
        $case = New-TestArchive 'wrong-marker' (Get-ValidEntries)
        Install-ArvenTool $case.spec $case.destination $case.cache | Out-Null
        $case.spec.hash = '0' * 64
        Assert-Fails { Install-ArvenTool $case.spec $case.destination $case.cache } 'Tool destination already exists'
        Assert-Condition (Test-ArvenToolLayout $case.spec $case.destination) 'The existing installation was damaged after rejection.'
    }

    Invoke-ScriptTest 'incomplete existing installation is rejected without repair in place' {
        $case = New-TestArchive 'incomplete-existing' (Get-ValidEntries)
        Install-ArvenTool $case.spec $case.destination $case.cache | Out-Null
        $runtime = Join-Path $case.destination 'share/runtime.txt'
        Remove-Item -LiteralPath $runtime
        Assert-Fails { Install-ArvenTool $case.spec $case.destination $case.cache } 'Tool destination already exists'
        Assert-Condition (-not (Test-Path -LiteralPath $runtime)) 'An incomplete installation was unexpectedly modified.'
    }

    Invoke-ScriptTest 'archive missing required runtime fails and cleans the stage' {
        $case = New-TestArchive 'missing-runtime' @((Get-ValidEntries) | Where-Object name -NE 'share/runtime.txt')
        Assert-Fails { Install-ArvenTool $case.spec $case.destination $case.cache } 'Tool archive is missing required'
        Assert-NoPartialInstallation $case
    }

    Invoke-ScriptTest 'matching hash with corrupt ZIP fails without partial installation' {
        $case = New-TestArchive 'corrupt-zip' (Get-ValidEntries)
        [IO.File]::WriteAllText($case.archive, 'not a ZIP archive')
        $case.spec.hash = (Get-FileHash -LiteralPath $case.archive -Algorithm SHA256).Hash
        Assert-Fails { Install-ArvenTool $case.spec $case.destination $case.cache } -ExceptionType ([IO.InvalidDataException])
        Assert-NoPartialInstallation $case
    }

    Invoke-ScriptTest 'duplicate ZIP entries fail after extraction starts and clean the stage' {
        $entries = @(Get-ValidEntries) + @([pscustomobject]@{ name = 'LICENSE'; content = 'duplicate' })
        $case = New-TestArchive 'duplicate-entry' $entries
        Assert-Fails { Install-ArvenTool $case.spec $case.destination $case.cache } -ExceptionType ([IO.IOException])
        Assert-NoPartialInstallation $case
    }

    foreach ($separator in @('/', '\')) {
        $testName = if ($separator -eq '/') { 'forward-slash' } else { 'backslash' }
        Invoke-ScriptTest ('ZIP traversal using ' + $testName + ' is rejected before writing outside the stage') {
            $entries = @(Get-ValidEntries) + @([pscustomobject]@{ name = ('..' + $separator + 'escaped.txt'); content = 'must not be written' })
            $case = New-TestArchive ('traversal-' + $testName) $entries
            Assert-Fails { Install-ArvenTool $case.spec $case.destination $case.cache } 'outside the installation directory'
            Assert-Condition (-not (Test-Path -LiteralPath (Join-Path $case.root 'escaped.txt'))) 'ZIP traversal wrote outside the staging directory.'
            Assert-NoPartialInstallation $case
        }
    }

    Invoke-ScriptTest 'setup default cache parameter works from an unrelated current directory without downloads' {
        $miniRoot = New-MiniRepository 'setup entry 中文'
        Push-Location -LiteralPath $temporaryRoot
        try {
            $setupOutput = & $windowsPowerShell -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $miniRoot 'eng/setup.ps1') -SkipDotNet -SkipBlood 2>&1
            $setupExit = $LASTEXITCODE
        } finally { Pop-Location }
        Assert-Condition ($setupExit -eq 0) ('Setup skip-only entry failed: ' + ($setupOutput | Out-String))
        Assert-Condition (Test-Path -LiteralPath (Join-Path $miniRoot '.tools/.setup.lock') -PathType Leaf) 'Setup did not initialize its own repository tools directory.'
        Assert-Condition (-not (Test-Path -LiteralPath (Join-Path $miniRoot '.tools/dotnet'))) 'SkipDotNet unexpectedly installed a tool.'
        Assert-Condition (-not (Test-Path -LiteralPath (Join-Path $miniRoot '.tools/blood'))) 'SkipBlood unexpectedly installed a tool.'
    }

    Invoke-ScriptTest 'setup rejects a mismatched manifest and releases its lock without downloads' {
        $miniRoot = New-MiniRepository 'setup mismatch'
        $globalPath = Join-Path $miniRoot 'global.json'
        $global = Get-Content -LiteralPath $globalPath -Raw | ConvertFrom-Json
        $global.sdk.version = '0.0.0'
        [IO.File]::WriteAllText($globalPath, ($global | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
        $setupLog = Join-Path $miniRoot 'setup-result.txt'
        $previousErrorPreference = $ErrorActionPreference
        try {
            # Windows PowerShell 5.1 surfaces native stderr as error records.
            # This command is expected to fail; inspect its exit and log below.
            $ErrorActionPreference = 'Continue'
            & $windowsPowerShell -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $miniRoot 'eng/setup.ps1') -SkipDotNet -SkipBlood *> $setupLog
            $setupExit = $LASTEXITCODE
        } finally { $ErrorActionPreference = $previousErrorPreference }
        $setupText = [IO.File]::ReadAllText($setupLog)
        Assert-Condition ($setupExit -ne 0 -and $setupText -like '*Toolchain manifest and global.json disagree*') 'Setup did not reject the mismatched pinned SDK.'
        $gate = [IO.File]::Open((Join-Path $miniRoot '.tools/.setup.lock'), [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        $gate.Dispose()
        Assert-Condition (-not (Test-Path -LiteralPath (Join-Path $miniRoot '.tools/dotnet'))) 'The failed setup left an SDK installation.'
        Assert-Condition (-not (Test-Path -LiteralPath (Join-Path $miniRoot '.tools/blood'))) 'The failed setup left a Blood installation.'
    }

    Invoke-ScriptTest 'download selects the first curl when discovery returns multiple applications' {
        $probe = New-DownloadProbe 'multiple-curl'
        Assert-Condition ($probe.candidates.Count -eq 2) 'The fixture must return multiple curl applications.'
        $actual = Invoke-DownloadProbe $probe
        Assert-Condition ($actual -eq $probe.case.archive) 'The downloaded archive path changed.'
        Assert-Condition ((Get-FileHash -LiteralPath $actual -Algorithm SHA256).Hash -eq $probe.case.spec.hash) 'The downloaded archive content changed.'
        Assert-Condition ([IO.File]::ReadAllText($probe.marker) -eq 'first curl.ps1') 'The preferred curl was not used.'
    }

    Invoke-ScriptTest 'download accepts exactly one discovered curl application' {
        $probe = New-DownloadProbe 'single-curl'
        $actual = Invoke-DownloadProbe $probe 1
        Assert-Condition ($actual -eq $probe.case.archive) 'The single-curl download failed.'
        Assert-Condition ([IO.File]::ReadAllText($probe.marker) -eq 'first curl.ps1') 'The only curl was not used.'
    }

    Invoke-ScriptTest 'download failure from the first curl cleans partial output without fallback' {
        $probe = New-DownloadProbe 'failed-curl' 23
        Assert-Fails { Invoke-DownloadProbe $probe } 'curl exit code 23'
        Assert-Condition ([IO.File]::ReadAllText($probe.marker) -eq 'first curl.ps1') 'A failed preferred curl unexpectedly fell back.'
        Assert-Condition (-not (Test-Path -LiteralPath $probe.case.archive)) 'A failed download was published to the cache.'
        Assert-NoPartialInstallation $probe.case
    }

    Invoke-ScriptTest 'download uses the web request fallback when curl discovery returns no applications' {
        $probe = New-DownloadProbe 'no-curl'
        $actual = Invoke-DownloadProbe $probe 0
        Assert-Condition ($actual -eq $probe.case.archive) 'The fallback archive path changed.'
        Assert-Condition ((Get-FileHash -LiteralPath $actual -Algorithm SHA256).Hash -eq $probe.case.spec.hash) 'The fallback archive content changed.'
        Assert-Condition ([IO.File]::ReadAllText($probe.marker) -eq 'web-request') 'The no-curl fallback was not used.'
    }

    Invoke-ScriptTest 'source launcher preserves ordinary arguments and returns success' {
        Invoke-SourceLauncherProbe 'ordinary' 'main.arven'
    }

    Invoke-ScriptTest 'source launcher preserves spaces and Unicode in arguments' {
        Invoke-SourceLauncherProbe 'spaces' 'source folder/中文 sample.arven'
    }

    Invoke-ScriptTest 'source launcher preserves literal environment-variable text in arguments' {
        Invoke-SourceLauncherProbe 'percent' 'input%WINDIR%file.arven'
    }

    Invoke-ScriptTest 'source launcher returns the delegated failure exit code' {
        Invoke-SourceLauncherProbe 'failure' 'main.arven' 23
    }

    $passed = @($results | Where-Object passed).Count
    $failed = @($results | Where-Object { -not $_.passed }).Count
    Write-Host ("Script tests: $passed passed, $failed failed, $($results.Count) total.")
    if ($failed -gt 0) { throw "Repository script tests failed: $failed of $($results.Count)." }
} finally {
    if (Test-Path -LiteralPath $temporaryRoot) {
        $resolvedRoot = [IO.Path]::GetFullPath($temporaryRoot)
        $expectedRoot = [IO.Path]::GetFullPath((Join-Path $temporaryParent $identifier))
        if (-not $resolvedRoot.Equals($expectedRoot, [StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetFileName($resolvedRoot) -ne $identifier -or $identifier -notmatch '^Arven script tests 中文 [0-9a-f]{32}$') {
            throw 'Refusing to clean a temporary path outside this script test run.'
        }
        Remove-Item -LiteralPath $resolvedRoot -Recurse -Force
    }
}
# Expected native failures are asserted above; report the suite result to callers.
exit 0
