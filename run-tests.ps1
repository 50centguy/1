#requires -Version 5.1
<#
  Unity 测试运行器 (ASCII only)
  用法:
    .\run-tests.ps1 -Platform EditMode -Filter DirtMaskTests,CleanableSurfaceTests
    .\run-tests.ps1 -Platform PlayMode -Filter MainSceneCleaningTests
#>
param(
    [Parameter(Mandatory=$true)]
    [ValidateSet('EditMode','PlayMode')]
    [string]$Platform,

    [string]$Filter = '',

    [string]$LogDir = 'D:\unity-logs',

    [switch]$KeepResults
)

$ErrorActionPreference = 'Stop'
$projectPath = $PSScriptRoot

# Use the exact Unity version saved by the project to avoid upgrading it in a test run.
$versionFile = Join-Path $projectPath 'ProjectSettings/ProjectVersion.txt'
$version = Select-String -LiteralPath $versionFile -Pattern '^m_EditorVersion: (.+)$'
if (-not $version) { throw "Missing editor version in $versionFile" }
$unity = Join-Path ${env:ProgramFiles} ("Unity/Hub/Editor/{0}/Editor/Unity.exe" -f $version.Matches[0].Groups[1].Value.Trim())
if (-not (Test-Path -LiteralPath $unity -PathType Leaf)) { throw "Required project editor missing: $unity" }
$lock = Join-Path $projectPath 'Temp/UnityLockfile'
if (Test-Path -LiteralPath $lock) {
    # A crashed editor can leave an unlocked file behind.
    try { [System.IO.File]::Open($lock, 'Open', 'Read', 'None').Dispose() }
    catch [System.IO.IOException] { throw "Project is in use: $projectPath" }
}

if (-not (Test-Path $LogDir)) { New-Item -ItemType Directory -Path $LogDir -Force | Out-Null }

$stamp      = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$safeFilter = ($Filter.Substring(0, [Math]::Min(64,$Filter.Length)) -replace '[^A-Za-z0-9_\-]', '_')
if (-not $safeFilter) { $safeFilter = 'All' }
$logFile    = Join-Path $LogDir ("test-{0}-{1}-{2}.log" -f $Platform, $safeFilter, $stamp)
$resFile    = Join-Path $LogDir ("test-{0}-{1}-{2}.xml" -f $Platform, $safeFilter, $stamp)

$unityArgs = @(
    '-batchmode'
    '-projectPath', $projectPath
    '-runTests'
    '-testPlatform', $Platform
    '-testResults', $resFile
    '-logFile', $logFile
)
# PlayMode capture tests need a real graphics device; only EditMode is safe without one.
if ($Platform -eq 'EditMode') { $unityArgs += '-nographics' }
if ($Filter) {
    $names = @($Filter -split '[,;]' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if (!$names.Count) { throw 'Specify at least one test name.' }
    $unityArgs += @('-testFilter', ($names -join ';'))
}

$filterLabel = '<all>'
if ($Filter) { $filterLabel = $Filter }
Write-Host ('[run] {0} filter={1}' -f $Platform, $filterLabel)
Write-Host ('[log] {0}' -f $logFile)

$sw = [Diagnostics.Stopwatch]::StartNew()
$p  = Start-Process -FilePath $unity -ArgumentList ($unityArgs | ForEach-Object { '"' + $_ + '"' }) -PassThru -WindowStyle Hidden
$p.WaitForExit()
$sw.Stop()

Write-Host ('[done] exit={0} elapsed={1:N1}s' -f $p.ExitCode, $sw.Elapsed.TotalSeconds)

# --- 解析结果 ---
if (Test-Path $resFile) {
    try {
        [xml]$x = Get-Content $resFile -Encoding UTF8 -Raw
        $run = $x.'test-run'
        Write-Host ('[result] total={0} passed={1} failed={2} skipped={3} result={4}' -f `
            $run.total, $run.passed, $run.failed, $run.skipped, $run.result)
        if ([int]$run.failed -gt 0) {
            Write-Host '[failures]'
            $x.SelectNodes('//test-case[@result="Failed"]') | ForEach-Object {
                Write-Host ('  FAIL {0}' -f $_.fullname)
                $m = $_.failure.message
                if ($m) { Write-Host ('       {0}' -f (($m -split "`n")[0])) }
                $st = $_.failure.'stack-trace'
                if ($st) {
                    ($st -split "`n") | Where-Object { $_ -match '\.cs:' } | Select-Object -First 3 |
                        ForEach-Object { Write-Host ('       {0}' -f $_.Trim()) }
                }
            }
        }
        if ($p.ExitCode -ne 0) { exit $p.ExitCode }
        if ($run.result -ne 'Passed' -or [int]$run.passed -lt 1) { exit 1 }
        exit 0
    } catch {
        Write-Host ('[result] parse failed: {0}' -f $_.Exception.Message)
        Write-Host ('[result] raw file: {0}' -f $resFile)
        exit 1
    }
} else {
    Write-Host '[result] NO RESULT XML - tests likely did not run'
    Write-Host '[log tail]'
    if (Test-Path $logFile) {
        Get-Content $logFile -Encoding UTF8 -Tail 60 | ForEach-Object { Write-Host ('  ' + $_) }
    }
}

if ($p.ExitCode -ne 0) { exit $p.ExitCode }
exit 1
