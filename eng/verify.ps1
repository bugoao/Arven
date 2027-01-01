param([switch]$Native)
$ErrorActionPreference = 'Stop'
$previousConsoleEncoding = [Console]::OutputEncoding
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$arvenRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Push-Location $arvenRoot
try {
    $verificationRoot = Join-Path $arvenRoot 'artifacts/verification/latest'
    New-Item -ItemType Directory -Path $verificationRoot -Force | Out-Null
    $summaryPath = Join-Path $verificationRoot 'integration-summary.json'
    if (Test-Path -LiteralPath $summaryPath) { Remove-Item -LiteralPath $summaryPath }
    & ./eng/dotnet.cmd restore Arven.sln --locked-mode --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Arven locked dependency restore failed.' }
    & ./eng/dotnet.cmd build Arven.sln --no-restore --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Arven solution build failed.' }
    & ./eng/dotnet.cmd test Arven.sln --no-build --nologo --logger 'trx;LogFileName=arven.trx' --results-directory $verificationRoot
    if ($LASTEXITCODE -ne 0) { throw 'Arven xUnit suite failed.' }
    $cliAssembly = Join-Path $arvenRoot 'src/Arven.Cli/bin/Debug/net11.0/arven.dll'
    $scenarioResults = [Collections.Generic.List[object]]::new()
    function Invoke-ArvenScenario([string]$ScenarioName, [string[]]$CliArguments, [int]$ExpectedExit = 0, [int]$ExpectedTests = -1, [string]$ExpectedOutput = $null, [int]$ExpectedDiagnosticLine = -1, [string]$ExpectedFailureKind = $null) {
        $scenarioOutput = & ./eng/dotnet.cmd $cliAssembly @CliArguments --json 2>&1
        $scenarioExit = $LASTEXITCODE
        $scenarioText = ($scenarioOutput | Out-String).Trim()
        [IO.File]::WriteAllText((Join-Path $verificationRoot ($ScenarioName + '.json')), $scenarioText, [Text.UTF8Encoding]::new($false))
        $scenarioData = $null
        try { $scenarioData = $scenarioText | ConvertFrom-Json } catch { }
        $scenarioOk = $scenarioExit -eq $ExpectedExit -and $null -ne $scenarioData
        if ($scenarioOk -and $ExpectedExit -eq 0) { $scenarioOk = $scenarioData.ok -eq $true }
        if ($scenarioOk -and $ExpectedExit -ne 0) { $scenarioOk = $scenarioData.ok -eq $false }
        if ($scenarioOk -and $ExpectedTests -ge 0) {
            $scenarioOk = $scenarioData.details.backend.executed -eq $ExpectedTests -and $scenarioData.details.backend.cached -eq 0 -and $scenarioData.details.backend.refused -eq 0
            if ($ExpectedExit -eq 0) { $scenarioOk = $scenarioOk -and $scenarioData.details.backend.passed -eq $ExpectedTests -and $scenarioData.details.backend.failed -eq 0 }
            else { $scenarioOk = $scenarioOk -and $scenarioData.details.backend.failed -eq $ExpectedTests }
        }
        if ($scenarioOk -and $PSBoundParameters.ContainsKey('ExpectedOutput')) {
            $scenarioOk = $scenarioData.details.standardOutput.Trim() -eq $ExpectedOutput
        }
        if ($scenarioOk -and $ExpectedDiagnosticLine -ge 0) {
            $scenarioOk = @($scenarioData.diagnostics).Count -eq 1 -and $scenarioData.diagnostics[0].span.line -eq $ExpectedDiagnosticLine
        }
        if ($scenarioOk -and $ExpectedFailureKind) {
            $failedChoices = @($scenarioData.details.backend.choices | Where-Object { $_.observation.stop -eq 'Failed' })
            $scenarioOk = $failedChoices.Count -eq $ExpectedTests -and @($failedChoices | Where-Object { $_.observation.detail -notlike ('*' + $ExpectedFailureKind + '*') }).Count -eq 0
        }
        $scenarioResults.Add([pscustomobject]@{name=$ScenarioName;passed=$scenarioOk;exit=$scenarioExit;expectedExit=$ExpectedExit;executed=$scenarioData.details.backend.executed})
        Write-Host ($ScenarioName + ': ' + $(if ($scenarioOk) { 'passed' } else { 'FAILED' }))
        if (-not $scenarioOk) { Write-Host $scenarioText }
    }
    foreach ($sample in @(@{name='hello';tests=2},@{name='counter';tests=9},@{name='strings';tests=3})) {
        $samplePath = 'examples/' + $sample.name + '.arven'
        Invoke-ArvenScenario ($sample.name + '-check') @('check',$samplePath)
        Invoke-ArvenScenario ($sample.name + '-vm') @('test',$samplePath) 0 $sample.tests
        if ($Native) {
            Invoke-ArvenScenario ($sample.name + '-native') @('test',$samplePath,'--native') 0 $sample.tests
            Invoke-ArvenScenario ($sample.name + '-release') @('test',$samplePath,'--release') 0 $sample.tests
        }
    }
    $corpusRoot = Join-Path $verificationRoot ('中文 corpus with spaces-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $corpusRoot -Force | Out-Null
    $invalidType = Join-Path $corpusRoot 'invalid-type.arven'
    $failedAssertion = Join-Path $corpusRoot 'failed-assertion.arven'
    $overflow = Join-Path $corpusRoot 'overflow.arven'
    $ioTests = Join-Path $corpusRoot 'io-tests.arven'
    $ioFailure = Join-Path $corpusRoot 'io-failure.arven'
    $diagnosticLiteral = Join-Path $corpusRoot 'diagnostic-literal.arven'
    $utf8 = [Text.UTF8Encoding]::new($false)
    [IO.File]::WriteAllText($invalidType, 'fn main() { let n: int = "wrong"; }', $utf8)
    [IO.File]::WriteAllText($failedAssertion, 'test "intentional failure" { assert 1 == 2; }', $utf8)
    [IO.File]::WriteAllText($overflow, 'fn inc(n: int) -> int { return n + 1; } test "overflow traps" { assert inc(9223372036854775807) != 0; }', $utf8)
    [IO.File]::WriteAllText($ioTests, "fn write_line(value: string) { print(value); }`nfn greet() { write_line(`"你好，Arven test!`"); }`ntest `"direct print`" { print(`"direct`"); assert true; }`ntest `"transitive print`" { greet(); assert true; }`n", $utf8)
    [IO.File]::WriteAllText($ioFailure, "fn greet() { print(`"before failure`"); }`ntest `"failure after print`" { greet(); assert false; }`n", $utf8)
    [IO.File]::WriteAllText($diagnosticLiteral, "test `"literal coordinate text`" {`n    assert `"main.blood:999:1`" == `"other`";`n}`n`nfn main() {}`n", $utf8)
    Invoke-ArvenScenario 'reject-type' @('check',$invalidType) 1
    Invoke-ArvenScenario 'detect-assertion' @('test',$failedAssertion) 1 1
    Invoke-ArvenScenario 'detect-overflow' @('test',$overflow) 1 1 -ExpectedFailureKind 'integer_overflow'
    Invoke-ArvenScenario 'io-check' @('check',$ioTests)
    Invoke-ArvenScenario 'io-vm' @('test',$ioTests) 0 2
    Invoke-ArvenScenario 'io-failure-vm' @('test',$ioFailure) 1 1 -ExpectedDiagnosticLine 2 -ExpectedFailureKind 'assertion_failed'
    Invoke-ArvenScenario 'diagnostic-literal' @('test',$diagnosticLiteral) 1 1 -ExpectedDiagnosticLine 1
    Invoke-ArvenScenario 'reject-command-version-mix' @('check','--version') 2
    $emitDirectory = Join-Path $corpusRoot 'generated blood'
    Invoke-ArvenScenario 'emit' @('emit','examples/hello.arven','-o',$emitDirectory)
    $irDirectory = Join-Path $corpusRoot 'hello-ir'
    Invoke-ArvenScenario 'emit-ir' @('build','examples/hello.arven','--emit-ir','-o',$irDirectory)
    $irFiles = @(Get-ChildItem -LiteralPath $irDirectory -Filter '*.ll' -File -Recurse -ErrorAction SilentlyContinue | Where-Object Length -GT 0)
    $scenarioResults.Add([pscustomobject]@{name='ir-artifact';passed=($irFiles.Count -gt 0);files=$irFiles.Count})
    $newProject = Join-Path $corpusRoot ('new-' + [Guid]::NewGuid().ToString('N'))
    Invoke-ArvenScenario 'new' @('new',$newProject)
    Invoke-ArvenScenario 'new-check' @('check',$newProject)
    Invoke-ArvenScenario 'new-vm' @('test',$newProject) 0 1
    if ($Native) {
        Invoke-ArvenScenario 'doctor' @('doctor')
        Invoke-ArvenScenario 'detect-native-overflow' @('test',$overflow,'--native') 1 1 -ExpectedFailureKind 'integer_overflow'
        Invoke-ArvenScenario 'detect-release-overflow' @('test',$overflow,'--release') 1 1 -ExpectedFailureKind 'integer_overflow'
        Invoke-ArvenScenario 'io-native' @('test',$ioTests,'--native') 0 2
        Invoke-ArvenScenario 'io-release' @('test',$ioTests,'--release') 0 2
        Invoke-ArvenScenario 'io-failure-native' @('test',$ioFailure,'--native') 1 1 -ExpectedDiagnosticLine 2 -ExpectedFailureKind 'blood failure: assert failed'
        Invoke-ArvenScenario 'io-failure-release' @('test',$ioFailure,'--release') 1 1 -ExpectedDiagnosticLine 2 -ExpectedFailureKind 'blood failure: assert failed'
        $helloExe = Join-Path $corpusRoot 'hello.exe'
        $helloExpected = 'Hello, Arven! 你好，Windows！'
        Invoke-ArvenScenario 'build-exe' @('build','examples/hello.arven','-o',$helloExe)
        Invoke-ArvenScenario 'run' @('run','examples/hello.arven') -ExpectedOutput $helloExpected
        if (Test-Path -LiteralPath $helloExe) {
            $helloOutput = & $helloExe
            $helloExit = $LASTEXITCODE
            $scenarioResults.Add([pscustomobject]@{name='standalone-exe';passed=($helloExit -eq 0 -and ($helloOutput | Out-String).Trim() -eq $helloExpected);exit=$helloExit;bytes=(Get-Item -LiteralPath $helloExe).Length;output=$helloExe;standardOutput=($helloOutput | Out-String).Trim()})
        } else { $scenarioResults.Add([pscustomobject]@{name='standalone-exe';passed=$false;exit=-1}) }
    }
    $summary = [pscustomobject]@{timestampUtc=[DateTimeOffset]::UtcNow.ToString('o');native=[bool]$Native;passed=@($scenarioResults | Where-Object passed).Count;failed=@($scenarioResults | Where-Object { -not $_.passed }).Count;scenarios=$scenarioResults}
    $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $summaryPath -Encoding UTF8
    Write-Host ('Integration: ' + $summary.passed + ' passed, ' + $summary.failed + ' failed.')
    if ($summary.failed -gt 0) { exit 1 }
} finally { Pop-Location; [Console]::OutputEncoding = $previousConsoleEncoding }
