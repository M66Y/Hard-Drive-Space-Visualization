#requires -Version 7.4
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot '../scripts/ntfs-prototype/KernelMatrixEvidence.ps1')
. (Join-Path $PSScriptRoot '../scripts/ntfs-prototype/NativePairFixtureEvidence.ps1')
. (Join-Path $PSScriptRoot '../scripts/ntfs-prototype/ScaleEvidence.ps1')
$checks=0
function Check([bool]$Passed,[string]$Name) { $script:checks++; if(-not $Passed){throw ('CHECK_FAILED: '+$Name)} }
function Reject([scriptblock]$Operation,[string]$Name) {
    $script:checks++; $message=$null
    try { & $Operation | Out-Null } catch { $message=$_.Exception.Message }
    if ($message -cne 'NATIVE_PAIR_FIXTURE_EVIDENCE_INVALID') { throw ('CHECK_FAILED: '+$Name) }
}
function To-Json($Value) { ConvertTo-Json -InputObject $Value -Depth 6 -Compress }
function New-Sample([string]$Order='original-first') {
    return [ordered]@{schema=1;revision='native-supplement-pair-v1';status='matched';order=$Order;
        matched=$true;snapshot_cleanup_confirmed=$true;unique_native_requests=10000;
        original_native_ms=112.5;candidate_native_ms=91.25;
        original_ancestor_attributes=30000;candidate_ancestor_attributes=10200;
        original_leaf_opens=10000;original_leaf_releases=10000;
        candidate_leaf_opens=10000;candidate_leaf_releases=10000;
        excluded_reparse_entries=0;failure_code='None'}
}
function Reject-Mutation([scriptblock]$Change,[string]$Name) {
    $candidate=New-Sample
    & $Change $candidate | Out-Null
    Reject { ConvertTo-NativePairFixtureEvidence (To-Json $candidate) original-first 0 } $Name
}
$first=New-Sample
$firstJson=To-Json $first
$firstSafe=ConvertTo-NativePairFixtureEvidence $firstJson original-first 0
Check ($firstSafe.status -ceq 'matched' -and $firstSafe.unique_native_requests -eq 10000 -and
    $firstSafe.candidate_native_ms -eq 91.25) 'first order accepted and numbers preserved'
$second=New-Sample candidate-first
Check ((ConvertTo-NativePairFixtureEvidence (To-Json $second) candidate-first 0).matched) 'reverse order accepted'
Reject { ConvertTo-NativePairFixtureEvidence $firstJson candidate-first 0 } 'order must agree with caller'
Reject { ConvertTo-NativePairFixtureEvidence $firstJson original-first 1 } 'success cannot use failure exit'
Reject { ConvertTo-NativePairFixtureEvidence ($firstJson.Replace('"schema":1','"schema":1,"Schema":1')) original-first 0 } 'duplicate case aliases rejected'
Reject { ConvertTo-NativePairFixtureEvidence ($firstJson.Replace('"matched":true','"matched":true,"matched":true')) original-first 0 } 'duplicate exact keys rejected'
Reject { ConvertTo-NativePairFixtureEvidence ($firstJson+'{}') original-first 0 } 'trailing JSON rejected'
Reject { ConvertTo-NativePairFixtureEvidence (' ' * 65537 + $firstJson) original-first 0 } 'oversized JSON rejected'
Reject-Mutation {param($r) $r.private_path='synthetic'} 'extra path field rejected'
Reject-Mutation {param($r) $r.unique_native_requests=20001} 'unique request hard cap'
Reject-Mutation {param($r) $r.unique_native_requests=0} 'successful fixture must exercise Native supplement'
Reject-Mutation {param($r) $r.original_leaf_releases=9999} 'leaf handle release required'
Reject-Mutation {param($r) $r.candidate_leaf_opens=9999} 'candidate must open every leaf'
Reject-Mutation {param($r) $r.original_leaf_opens=10001;$r.original_leaf_releases=10001} 'duplicate leaf open not hidden'
Reject-Mutation {param($r) $r.snapshot_cleanup_confirmed=$false} 'success cannot precede cleanup confirmation'
Reject-Mutation {param($r) $r.original_native_ms='112.5'} 'quoted elapsed time rejected'
Reject-Mutation {param($r) $r.candidate_native_ms=-1} 'negative elapsed time rejected'
Reject-Mutation {param($r) $r.original_ancestor_attributes=1000001} 'attribute count bound'
Reject-Mutation {param($r) $r.matched=$false} 'success cannot report mismatch'

$failure=New-Sample
$failure.status='failed';$failure.matched=$false;$failure.failure_code='Mismatch'
foreach($field in @('unique_native_requests','original_native_ms','candidate_native_ms','original_ancestor_attributes',
    'candidate_ancestor_attributes','original_leaf_opens','original_leaf_releases','candidate_leaf_opens',
    'candidate_leaf_releases','excluded_reparse_entries')) { $failure[$field]=0 }
Check ((ConvertTo-NativePairFixtureEvidence (To-Json $failure) original-first 1).snapshot_cleanup_confirmed) 'settled failure permits owned-image cleanup'
Reject { ConvertTo-NativePairFixtureEvidence (To-Json $failure) original-first 0 } 'failure cannot use success exit'
$failure.snapshot_cleanup_confirmed=$false;$failure.failure_code='CleanupUnconfirmed'
Check (-not (ConvertTo-NativePairFixtureEvidence (To-Json $failure) original-first 3).snapshot_cleanup_confirmed) 'unknown VSS cleanup prevents detachment'
Reject { ConvertTo-NativePairFixtureEvidence (To-Json $failure) original-first 1 } 'unknown cleanup cannot claim settled exit'
$failure.failure_code='LookupFailed'
Reject { ConvertTo-NativePairFixtureEvidence (To-Json $failure) original-first 3 } 'unknown cleanup needs fixed reason'
$failure.failure_code='CleanupUnconfirmed';$failure.unique_native_requests=4
Reject { ConvertTo-NativePairFixtureEvidence (To-Json $failure) original-first 3 } 'failed result cannot publish partial counters'

$path=Join-Path ([IO.Path]::GetTempPath()) ('AsukaLensNativePair-'+[guid]::NewGuid().ToString('N')+'.json')
try {
    [IO.File]::WriteAllText($path,$firstJson,[Text.UTF8Encoding]::new($false))
    Check ((Read-NativePairFixtureEvidence $path original-first 0).matched) 'bounded report file accepted'
    Reject { Read-NativePairFixtureEvidence $path candidate-first 0 } 'report file cannot swap order'
} finally { if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path -Force} }
$checks++; Assert-NativePairMayClean $true $false $false
$checks++; Assert-NativePairMayClean $true $true $true
foreach($case in @(@($false,$false,$false),@($false,$true,$true),@($true,$true,$false))) {
    $checks++; $blocked=$false
    try { Assert-NativePairMayClean $case[0] $case[1] $case[2] } catch {
        $blocked=$_.Exception.Message -ceq 'NATIVE_PAIR_CLEANUP_UNSAFE'
    }
    if(-not $blocked){throw 'CHECK_FAILED: unsafe cleanup must retain image'}
}
Check ((Get-NtfsScaleOwnerExitCode native_pair_compared) -eq 0) 'confirmed pair is process success'
foreach($status in @('scale_benchmarked','vss_verified','vss_scale_benchmarked','product_timing_compared')) {
    Check ((Get-NtfsScaleOwnerExitCode $status) -eq 0) ('existing success retained: '+$status)
}
Check ((Get-NtfsScaleOwnerExitCode product_timing_not_comparable) -eq 3) 'known comparison exit retained'
foreach($status in @('failed','cleanup_failed','native_pair_failed','')) {
    Check ((Get-NtfsScaleOwnerExitCode $status) -eq 1) ('failure must remain nonzero: '+$status)
}
Write-Output ('RESULT: PASS ('+$checks+' checks)')
