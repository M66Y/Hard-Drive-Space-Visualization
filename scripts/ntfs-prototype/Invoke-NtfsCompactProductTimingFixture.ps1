#requires -Version 7.4
[CmdletBinding()]
param([switch]$Counterbalanced)

# Test-only six-run product timing. The owner creates its own image; this
# ordinary process cannot select an existing drive, image or user directory.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$timer = Join-Path $repository 'tests/bin/Release/net10.0-windows/DiskAtlas.Tests.exe'
$artifacts = Join-Path $repository 'artifacts'
$ownerScript = Join-Path $PSScriptRoot 'Invoke-NtfsScale.ps1'
$tokenName = [guid]::NewGuid().ToString('N')
$result = Join-Path $artifacts ('ntfs-live-result-' + $tokenName + '.json')
$name = 'AsukaLens.Timing.' + $tokenName
$order = if ($Counterbalanced) { 'CFOOFC' } else { 'FCOOCF' }
$owner = $null; $window = $null; $pipe = $null
$stage = 'Validate'
. (Join-Path $PSScriptRoot 'ProductTimingFixturePipe.ps1')
. (Join-Path $PSScriptRoot 'CompactProductTimingProgress.ps1')
. (Join-Path $PSScriptRoot 'KernelMatrixEvidence.ps1')
. (Join-Path $PSScriptRoot 'ProductTimingFixtureEvidence.ps1')
. (Join-Path $PSScriptRoot 'CompactProductTimingFixtureEvidence.ps1')
try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    try {
        $principal = [Security.Principal.WindowsPrincipal]::new($identity)
        if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'ORDINARY_PROCESS_REQUIRED' }
        $sid = $identity.User
    } finally { $identity.Dispose() }
    if (-not (Test-Path -LiteralPath $timer -PathType Leaf)) { throw 'TIMER_NOT_BUILT' }
    $space = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($artifacts))
    if ($space.AvailableFreeSpace -lt 2GB) { throw 'FIXTURE_SPACE' }
    Initialize-ProductTimingFixturePipe
    $acl = [IO.Pipes.PipeSecurity]::new()
    $acl.SetAccessRuleProtection($true, $false)
    $acl.SetOwner($sid)
    $acl.AddAccessRule([IO.Pipes.PipeAccessRule]::new($sid, [IO.Pipes.PipeAccessRights]::FullControl,
        [Security.AccessControl.AccessControlType]::Allow))
    $pipe = [IO.Pipes.NamedPipeServerStreamAcl]::Create($name, [IO.Pipes.PipeDirection]::InOut, 1,
        [IO.Pipes.PipeTransmissionMode]::Byte, [IO.Pipes.PipeOptions]::Asynchronous, 65536, 65536,
        $acl, [IO.HandleInheritability]::None, [IO.Pipes.PipeAccessRights]0)

    $stage = 'Provisioning'
    Write-Output 'COMPACT_PRODUCT_TIMING: Provisioning (administrator prompt)'
    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'pwsh.exe'))
    $start.UseShellExecute = $true
    $start.Verb = 'runas'
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    foreach ($argument in @('-NoProfile', '-NonInteractive', '-File', $ownerScript,
        '-ResultPath', $result, '-ProductTimingPipe', $name, '-ProductTimingParentId', [string]$PID,
        '-ProductTimingOrder', $order)) {
        $start.ArgumentList.Add($argument)
    }
    $owner = [Diagnostics.Process]::Start($start)
    if ($null -eq $owner) { throw 'FIXTURE_OWNER_NOT_STARTED' }
    $connect = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(90))
    try { $pipe.WaitForConnectionAsync($connect.Token).GetAwaiter().GetResult() }
    finally { $connect.Dispose() }
    [uint32]$clientPid = 0
    if (-not [AsukaLensProductTimingPipe]::GetNamedPipeClientProcessId($pipe.SafePipeHandle, [ref]$clientPid) -or
        $clientPid -ne $owner.Id) { throw 'FIXTURE_OWNER_BINDING' }
    $ready = [AsukaLensProductTimingPipe]::Read($pipe, 480)
    $fixture = ConvertTo-CompactProductTimingFixtureEnvelope $ready Ready $order
    Assert-ProductTimingScope $fixture.scope $fixture.volume

    $stage = 'Run'
    Write-Output ('COMPACT_PRODUCT_TIMING: Fixture verified; running ' + $order + ' in an ordinary-privilege window')
    $startTimer = [Diagnostics.ProcessStartInfo]::new($timer)
    $startTimer.WorkingDirectory = $repository
    $startTimer.UseShellExecute = $false
    $startTimer.CreateNoWindow = $true
    $startTimer.RedirectStandardInput = $true
    $startTimer.RedirectStandardOutput = $true
    $startTimer.RedirectStandardError = $true
    $startTimer.StandardInputEncoding = [Text.UTF8Encoding]::new($false)
    $startTimer.ArgumentList.Add('--ntfs-compact-product-timing-ui')
    $window = [Diagnostics.Process]::Start($startTimer)
    if ($null -eq $window) { throw 'TIMING_WINDOW_NOT_STARTED' }
    # Private errors can contain paths. Drain without collecting or exporting.
    $errors = $window.StandardError.BaseStream.CopyToAsync([IO.Stream]::Null)
    $window.StandardInput.WriteLine($order)
    $window.StandardInput.WriteLine($fixture.scope)
    $window.StandardInput.Close()
    $deadline = [Threading.CancellationTokenSource]::new([TimeSpan]::FromMinutes(85))
    try {
        $report = [Text.StringBuilder]::new()
        Read-CompactProductTimingReport -Reader $window.StandardOutput -Order $order -Report $report -Cancellation $deadline.Token
        [void]$window.WaitForExitAsync($deadline.Token).GetAwaiter().GetResult()
        [void]$errors.WaitAsync($deadline.Token).GetAwaiter().GetResult()
    } finally { $deadline.Dispose() }
    Assert-ProductTimingScope $fixture.scope $fixture.volume

    $stage = 'Cleanup'
    Write-Output 'COMPACT_PRODUCT_TIMING: Window exited; checking snapshots and detaching fixture'
    $reply = [ordered]@{revision='compact-product-timing-fixture-v1';order=$order;
        exit_code=$window.ExitCode;report=$report.ToString()}
    [AsukaLensProductTimingPipe]::Write($pipe, ($reply | ConvertTo-Json -Compress), 10)
    if (-not $owner.WaitForExit(120000)) { throw 'FIXTURE_CLEANUP_TIMEOUT' }
    if (-not (Test-Path -LiteralPath $result -PathType Leaf)) { throw 'FIXTURE_RESULT_MISSING' }
    $resultFile = Get-Item -LiteralPath $result -Force
    if (($resultFile.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or $resultFile.Length -gt 65536) {
        throw 'FIXTURE_RESULT_INVALID'
    }
    $resultText = Get-Content -LiteralPath $result -Raw -Encoding utf8
    $summary = ConvertTo-CompactProductTimingFixtureSummary $resultText $report.ToString() $window.ExitCode $owner.ExitCode $order
    Write-Output ($summary | ConvertTo-Json -Depth 12)
    exit $owner.ExitCode
} catch {
    # Never print exception text, paths, names, volume IDs, or raw reports.
    [ordered]@{mode='compact-product-timing';status='driver_failed';stage=$stage;
        owner_started=($null -ne $owner);fixture_result_available=(Test-Path -LiteralPath $result -PathType Leaf)} |
        ConvertTo-Json -Compress | Write-Output
    exit 1
} finally {
    if ($null -ne $pipe) { $pipe.Dispose() }
    if ($null -ne $window) { $window.Dispose() }
    if ($null -ne $owner) { $owner.Dispose() }
}
