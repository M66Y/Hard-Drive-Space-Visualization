#requires -Version 7.4
# Synthetic JSONL and JSON envelopes only. No volume, VSS, GUI or elevation.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot '../scripts/ntfs-prototype/KernelMatrixEvidence.ps1')
. (Join-Path $PSScriptRoot '../scripts/ntfs-prototype/ProductTimingFixtureEvidence.ps1')
. (Join-Path $PSScriptRoot '../scripts/ntfs-prototype/CompactProductTimingFixtureEvidence.ps1')
$checks = 0
function Check([bool]$Condition, [string]$Name) {
    if (-not $Condition) { throw ('FAIL ' + $Name) }
    $script:checks++
    Write-Output ('PASS compact product evidence ' + $Name)
}
function Reject([scriptblock]$Operation, [string]$Code, [string]$Name) {
    $message = $null
    try { & $Operation | Out-Null } catch { $message = $_.Exception.Message }
    Check ($message -ceq $Code) $Name
}
function Join-Rows([object[]]$Rows) {
    return (($Rows | ForEach-Object { ConvertTo-Json -InputObject $_ -Depth 16 -Compress }) -join "`n") + "`n"
}
function New-DeliveryTiming {
    return [ordered]@{snapshot_cleanup_ms=1.25;writer_preflight_ms=0.5;writer_write_ms=2.5
        receiver_frame_read_ms=3.0;receiver_decode_ms=0.75}
}
function New-FastRows([string]$Mode) {
    $stages = @('Bridge_LaunchStarting','Bridge_LaunchReturned','Bridge_Connected','Fast_Snapshot',
        'Fast_Reading','Fast_Discovering','Fast_Reading','Fast_Supplementing','Fast_Building',
        'Fast_Cleanup','Bridge_ResultDecoded','UiHandoff')
    $rows = [Collections.Generic.List[object]]::new()
    $intervals = [ordered]@{UiStart=2.0}
    $transitions = [Collections.Generic.List[object]]::new()
    $transitions.Add([ordered]@{phase='UiStart';at_ms=0.0})
    $at = 2
    foreach ($stage in $stages) {
        $rows.Add([ordered]@{revision='personal-ntfs-product-timing-v1';kind='stage';mode=$Mode;stage=$stage})
        if (-not $intervals.Contains($stage)) { $intervals[$stage] = 0.0 }
        $intervals[$stage] += 2
        $transitions.Add([ordered]@{phase=$stage;at_ms=$at})
        $at += 2
    }
    $resources = [ordered]@{cpu_ms=10.5;sampled_peak_working_set_bytes=5000;process_read_bytes=1024;
        process_write_bytes=$null;start_working_set_bytes=$null;end_working_set_bytes=4000;samples=2}
    $rows.Add([ordered]@{revision='personal-ntfs-product-timing-v1';kind='sample';mode=$Mode
        total_ms=$at;coordinator_available_ms=($at-2);ui_handoff_query_and_final_paint_ms=2
        bridge_ms=4.5;publication_validation_ms=0.5;first_observed_preview_ms=$null
        intervals=$intervals;transitions=$transitions.ToArray();dropped_transition_details=0
        ui_resources=$resources;helper_resources_at_result=$resources
        helper_resource_scope='launch returned to decoded result; excludes earlier initialization and later shutdown'
        launch_wait_includes_consent_and_startup=$true;human_wait_separately_measurable=$false
        phases_observed_at_client=$true;cleanup_transfer_decode_combined=$true
        ui_drawing_included=$true;synchronous_final_paint_included=$true;dwm_presentation_measured=$false
        initialization_excluded=$true;audit_added=$false;cleanup_confirmed=$true;fallback=$false;physical_io_measured=$false
        resource_sample_interval_ms=250;gc_between_runs=$true;compact_diagnostics_retained_between_runs=$true
        delivery_timing=(New-DeliveryTiming)})
    return ,$rows.ToArray()
}
function New-Comparison([string]$Left, [string]$Right, [switch]$Different) {
    return [ordered]@{revision='personal-ntfs-timing-v2';kind='comparison';left=$Left;right=$Right
        included_scope_equal=(-not $Different);root_metrics_equal=(-not $Different);exclusions_equal=$true
        exclusion_details_complete=$true;other_issues_absent=$true;allocation_known=$true
        all_equal=(-not $Different);changes_or_scope_difference_observed=[bool]$Different
        added_entries_observed=$false;removed_entries_observed=$false;entry_type_changes_observed=$false
        identity_changes_observed=$false;file_logical_changes_observed=[bool]$Different
        file_allocation_changes_observed=$false;file_link_changes_observed=$false
        snapshot_mtime_check_available=($Left -cne 'O' -or $Right -cne 'O')
        changed_entry_mtime_after_snapshot=$false;difference_categories_prove_external_changes=$false}
}
function New-Complete([string]$Order, [switch]$Different, [switch]$Incomplete) {
    $row = [ordered]@{revision='personal-ntfs-timing-v2';kind='complete';order=$Order;compared=$true
        all_equal=(-not $Different);requested_order_finished=(-not $Incomplete)
        performance_conclusion_allowed=$false;files_written=$false}
    if (-not $Different) {
        $row.diagnostic_pair_only=$false
        $row.stable_speedup_claim_allowed=$false
        $row.ui_drawing_included=$true
    }
    return $row
}
function New-Group([string]$Order='FCOOCF', [int]$DifferenceAt=-1) {
    $rows = [Collections.Generic.List[object]]::new()
    for ($index=0; $index -lt $Order.Length; $index++) {
        $mode = [string]$Order[$index]
        $run = if ($mode -ceq 'O') { New-CompactTimingOrdinaryAnchor } else { New-FastRows $mode }
        if ($mode -ceq 'O') { $run[-1]['delivery_timing'] = $null }
        $rows.AddRange([object[]]$run)
        if ($index -eq 0) { continue }
        $different = $index -eq $DifferenceAt
        $rows.Add((New-Comparison ([string]$Order[$index-1]) $mode -Different:$different))
        if ($different) {
            $rows.Add((New-Complete $Order -Different -Incomplete:($index -lt 5)))
            break
        }
    }
    if ($DifferenceAt -lt 1) { $rows.Add((New-Complete $Order)) }
    return ,$rows.ToArray()
}
function New-OwnerSummary([string]$Report, [int]$RunnerExit=0, [string]$Order='FCOOCF',
    [switch]$CleanupFailure) {
    $evidence = ConvertTo-NtfsCompactProductTimingFixtureEvidence $Report $RunnerExit $Order
    $state = if ($evidence.comparable) { 'product_timing_compared' } elseif ($evidence.status -ceq 'not_comparable') {
        'product_timing_not_comparable'
    } else { 'failed' }
    $stage = if ($state -ceq 'product_timing_compared') { 'ProductTimingCompared' } elseif ($state -ceq 'product_timing_not_comparable') {
        'ProductTimingNotComparable'
    } else { 'RunProductTiming' }
    $code = if ($state -ceq 'product_timing_compared') { 'None' } elseif ($state -ceq 'product_timing_not_comparable') {
        'ResultsDiffer'
    } else { 'ProductTimingFixtureFailed' }
    return [ordered]@{schema=1;mode='compact-product-timing'
        status=$(if ($CleanupFailure) { 'cleanup_failed' } else { $state });stage=$stage;code=$code
        exit_code=$RunnerExit;detached=(-not $CleanupFailure);cleanup_completed=(-not $CleanupFailure)
        scale_benchmark=$null;snapshot_cleanup_confirmed=$evidence.cleanup_confirmed;native_error=0
        product_timing=$evidence;product_timing_order=$Order;fixture_files=100000}
}

$evidenceError = 'COMPACT_PRODUCT_TIMING_FIXTURE_EVIDENCE_INVALID'
$envelopeError = 'COMPACT_PRODUCT_TIMING_FIXTURE_ENVELOPE_INVALID'
$summaryError = 'COMPACT_PRODUCT_TIMING_FIXTURE_SUMMARY_INVALID'
foreach ($order in @('FCOOCF','CFOOFC')) {
    $rows = New-Group $order
    $report = Join-Rows $rows
    $safe = ConvertTo-NtfsCompactProductTimingFixtureEvidence $report 0 $order
    $liveSafe = ConvertTo-NtfsCompactProductTimingFixtureEvidence $report 0 $order -RequireDeliveryTiming
    Check ($safe.comparable -and $safe.cleanup_confirmed -and $safe.samples.Length -eq 6 -and
        $safe.completed_comparisons -eq 5) ($order + ' full group accepted')
    Check ($liveSafe.comparable -and $liveSafe.samples.Length -eq 6) ($order + ' live delivery timing accepted')
    Check ((@($safe.samples | ForEach-Object { $_.mode }) -join '') -ceq $order -and
        $safe.old_fast_ms -eq 26 -and $safe.compact_ms -eq 26 -and $safe.ordinary_ms -eq 12) ($order + ' mode and timings retained')
    Check ($safe.samples[0].sample.delivery_timing.snapshot_cleanup_ms -eq 1.25 -and
        $safe.samples[0].sample.delivery_timing.writer_preflight_ms -eq 0.5 -and
        $safe.samples[0].sample.delivery_timing.writer_write_ms -eq 2.5 -and
        $safe.samples[0].sample.delivery_timing.receiver_frame_read_ms -eq 3.0 -and
        $safe.samples[0].sample.delivery_timing.receiver_decode_ms -eq 0.75 -and
        $null -eq $safe.samples[2].sample.delivery_timing) ($order + ' bounded delivery phases retained; ordinary null')
    $summary = New-OwnerSummary $report -Order $order
    $summaryJson = ConvertTo-Json -InputObject $summary -Depth 16 -Compress
    Check ((ConvertTo-CompactProductTimingFixtureSummary $summaryJson $report 0 0 $order).status -ceq
        'product_timing_compared') ($order + ' owner summary independently validated')
    $ready = [ordered]@{revision='compact-product-timing-fixture-v1';scope='synthetic';volume='synthetic'
        order=$order;files=100000}
    $reply = [ordered]@{revision='compact-product-timing-fixture-v1';order=$order;exit_code=0;report=$report}
    Check ((ConvertTo-CompactProductTimingFixtureEnvelope (ConvertTo-Json -InputObject $ready -Compress) Ready $order).files -eq 100000 -and
        (ConvertTo-CompactProductTimingFixtureEnvelope (ConvertTo-Json -InputObject $reply -Compress) Reply $order).report -ceq $report) ($order + ' ready/reply envelopes bound')
    Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence $report 0 $(if ($order -ceq 'FCOOCF') {'CFOOFC'} else {'FCOOCF'}) } $evidenceError ($order + ' wrong caller order rejected')
    Reject { ConvertTo-NtfsProductTimingFixtureEvidence $report 0 FO } 'PRODUCT_TIMING_FIXTURE_EVIDENCE_INVALID' ($order + ' old parser stays closed')
    $wrongSummary = $summary | ConvertTo-Json -Depth 16 -Compress
    Reject { ConvertTo-CompactProductTimingFixtureSummary $wrongSummary $report 0 3 $order } $summaryError ($order + ' owner exit mismatch rejected')
}

$rows = New-Group
$report = Join-Rows $rows
$samples = @($rows | Where-Object { $_.kind -ceq 'sample' })
$comparisons = @($rows | Where-Object { $_.kind -ceq 'comparison' })
$secondSampleIndex = [array]::IndexOf($rows, $samples[1])
$firstComparisonIndex = [array]::IndexOf($rows, $comparisons[0])
$secondSample = $samples[1]
$secondSample.mode='F'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'compact sample cannot be relabeled as legacy fast'
$secondSample.mode='C'
$comparisons[0].left='C'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'adjacent comparison labels bound to actual modes'
$comparisons[0].left='F'
$comparisons[0].snapshot_mtime_check_available=$false
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'two fast modes require snapshot comparison marker'
$comparisons[0].snapshot_mtime_check_available=$true
$samples[1].cleanup_confirmed=$false
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'candidate cleanup cannot be false on success'
$samples[1].cleanup_confirmed=$true
$samples[1].fallback=$true
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'candidate fallback cannot be reported as full fast result'
$samples[1].fallback=$false
$samples[1].unexpected='synthetic'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'unexpected sample field rejected'
$samples[1].Remove('unexpected')
$samples[1].delivery_timing.writer_write_ms = -0.1
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'negative delivery duration rejected'
$samples[1].delivery_timing.writer_write_ms = 27.1
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'delivery duration beyond sample rejected'
$samples[1].delivery_timing.writer_write_ms = '2.5'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'string delivery duration rejected'
$samples[1].delivery_timing.writer_write_ms = $true
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'boolean delivery duration rejected'
$samples[1].delivery_timing.writer_write_ms = 2.5
$samples[1].delivery_timing.private_path = 'synthetic'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'private delivery field rejected'
$samples[1].delivery_timing.Remove('private_path')
$samples[1].delivery_timing.Remove('receiver_decode_ms')
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'missing delivery phase rejected'
$samples[1].delivery_timing.receiver_decode_ms = 0.75
$samples[1].delivery_timing = $null
Check ((ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0).samples[1].sample.delivery_timing -eq $null) 'synthetic fast sample may omit phase measurements with null'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 FCOOCF -RequireDeliveryTiming } $evidenceError 'live candidate sample cannot omit delivery timing with null'
$nullReport = Join-Rows $rows
$nullSummary = New-OwnerSummary $nullReport
Reject { ConvertTo-CompactProductTimingFixtureSummary (ConvertTo-Json -InputObject $nullSummary -Depth 16 -Compress) $nullReport 0 0 } $summaryError 'live owner summary rejects absent candidate measurements'
$samples[1].delivery_timing = New-DeliveryTiming
$samples[2].delivery_timing = New-DeliveryTiming
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'ordinary sample cannot carry delivery measurements'
$samples[2].delivery_timing = $null
$samples[1].Remove('delivery_timing')
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'mixed old and new sample schemas rejected'
$samples[1]['delivery_timing'] = New-DeliveryTiming
$rows[$firstComparisonIndex],$rows[$secondSampleIndex] = $rows[$secondSampleIndex],$rows[$firstComparisonIndex]
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $rows) 0 } $evidenceError 'comparison cannot precede second sample'
$rows[$firstComparisonIndex],$rows[$secondSampleIndex] = $rows[$secondSampleIndex],$rows[$firstComparisonIndex]

$oldRows = New-Group
foreach ($oldSample in @($oldRows | Where-Object { $_.kind -ceq 'sample' })) { $oldSample.Remove('delivery_timing') }
$oldEvidence = ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $oldRows) 0
Check ($oldEvidence.comparable -and -not (@($oldEvidence.samples[0].sample.Keys) -ccontains 'delivery_timing')) 'previous six-run sample schema remains readable'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $oldRows) 0 FCOOCF -RequireDeliveryTiming } $evidenceError 'live mode rejects previous schema without delivery measurements'

$legacyPair = [Collections.Generic.List[object]]::new()
$legacyPair.AddRange([object[]](New-FastRows F))
$legacyPair.AddRange([object[]](New-CompactTimingOrdinaryAnchor))
$legacyPair.Add((New-CompactTimingEqualComparison))
$legacyComplete = New-Complete FO
$legacyComplete.diagnostic_pair_only = $true
$legacyPair.Add($legacyComplete)
Reject { ConvertTo-NtfsProductTimingFixtureEvidence (Join-Rows $legacyPair.ToArray()) 0 FO } 'PRODUCT_TIMING_FIXTURE_EVIDENCE_INVALID' 'old FO parser rejects delivery extension on its sample'
$legacyPair[12].Remove('delivery_timing')
Check ((ConvertTo-NtfsProductTimingFixtureEvidence (Join-Rows $legacyPair.ToArray()) 0 FO).comparable) 'old FO parser accepts its unchanged sample schema'

$different = New-Group -DifferenceAt 1
$differentReport = Join-Rows $different
$differentSafe = ConvertTo-NtfsCompactProductTimingFixtureEvidence $differentReport 3
Check ($differentSafe.status -ceq 'not_comparable' -and $differentSafe.samples.Length -eq 2 -and
    $differentSafe.completed_comparisons -eq 1) 'first adjacent mismatch stops all later runs'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence $differentReport 0 } $evidenceError 'mismatch requires exit 3'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence ($differentReport + (Join-Rows @(New-FastRows F))) 3 } $evidenceError 'later run after mismatch rejected'
$badDifference = New-Group -DifferenceAt 1
(@($badDifference | Where-Object { $_.kind -ceq 'complete' })[0]).requested_order_finished=$true
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $badDifference) 3 } $evidenceError 'early mismatch cannot claim full order'

$failureRows = [Collections.Generic.List[object]]::new()
$failureRows.AddRange([object[]](New-FastRows F))
$failureRows.Add((New-FastRows C)[0])
$failureRows.Add([ordered]@{revision='personal-ntfs-timing-v2';kind='failed';code='Cancelled';stage='Bridge_LaunchStarting'
    cleanup_confirmed=$false;further_runs_started=$false;performance_conclusion_allowed=$false})
$failureReport = Join-Rows $failureRows.ToArray()
$failed = ConvertTo-NtfsCompactProductTimingFixtureEvidence $failureReport 1
Check ($failed.status -ceq 'failed' -and -not $failed.comparable -and -not $failed.cleanup_confirmed -and
    $failed.samples.Length -eq 1) 'incomplete candidate run never attests VSS cleanup'
Check ((ConvertTo-NtfsCompactProductTimingFixtureEvidence $failureReport 1 FCOOCF -RequireDeliveryTiming).status -ceq 'failed') 'live mode retains explicit failure after measured fast run'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence $failureReport 0 } $evidenceError 'failure requires exit 1'
$failureRows[13].stage='PrivatePath'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $failureRows.ToArray()) 1 } $evidenceError 'unfinished run stage cannot carry arbitrary text'
$failureRows[13].stage='Bridge_LaunchStarting'
$failureRows[-1].further_runs_started=$true
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence (Join-Rows $failureRows.ToArray()) 1 } $evidenceError 'failure must stop later runs'
$failureRows[-1].further_runs_started=$false
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence ((Join-Rows $failureRows.ToArray()) + (Join-Rows @(New-CompactTimingOrdinaryAnchor))) 1 } $evidenceError 'no report rows permitted after failure'
$failedSummary=New-OwnerSummary $failureReport -RunnerExit 1 -CleanupFailure
Check ((ConvertTo-CompactProductTimingFixtureSummary (ConvertTo-Json -InputObject $failedSummary -Depth 16 -Compress) $failureReport 1 1).status -ceq 'cleanup_failed') 'unknown cleanup keeps fixture attached'

$report=Join-Rows (New-Group)
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence ((' ' * 786433)+$report) 0 } $evidenceError 'six-run report capped at 786432 UTF-8 bytes'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence ((' ' * 65536)+$report) 0 } $evidenceError 'individual report line remains capped at 64 KiB'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence ($report.Replace('"kind":"stage"','"kind":"stage","Kind":"stage"')) 0 } $evidenceError 'case-alias duplicate JSON key rejected'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence ($report.Replace('"kind":"stage"','"kind":"stage","private_path":"synthetic"')) 0 } $evidenceError 'private field rejected before output'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence ($report.Replace('"snapshot_cleanup_ms":1.25','"snapshot_cleanup_ms":1.25,"Snapshot_Cleanup_Ms":1.25')) 0 } $evidenceError 'nested delivery case-alias duplicate rejected'
Reject { ConvertTo-NtfsCompactProductTimingFixtureEvidence ($report.Replace('"snapshot_cleanup_ms":1.25','"snapshot_cleanup_ms":1e309')) 0 } $evidenceError 'nonfinite delivery duration rejected'
$ready = [ordered]@{revision='compact-product-timing-fixture-v1';scope='synthetic';volume='synthetic';order='FCOOCF';files=100000}
$readyJson = ConvertTo-Json -InputObject $ready -Compress
Reject { ConvertTo-CompactProductTimingFixtureEnvelope ($readyJson.Replace('"files":100000','"files":"100000"')) Ready FCOOCF } $envelopeError 'ready count must be integer'
Reject { ConvertTo-CompactProductTimingFixtureEnvelope ($readyJson.Replace('"files":100000','"files":100000,"path":"synthetic"')) Ready FCOOCF } $envelopeError 'ready private field rejected'
Reject { ConvertTo-CompactProductTimingFixtureEnvelope $readyJson Ready FOOF } $envelopeError 'legacy order cannot select compact fixture'
$reply=[ordered]@{revision='compact-product-timing-fixture-v1';order='FCOOCF';exit_code=0;report=$report}
$replyJson=ConvertTo-Json -InputObject $reply -Compress
Reject { ConvertTo-CompactProductTimingFixtureEnvelope ($replyJson.Replace('"exit_code":0','"exit_code":0,"Exit_Code":0')) Reply FCOOCF } $envelopeError 'reply duplicate alias rejected'
Reject { ConvertTo-CompactProductTimingFixtureEnvelope (ConvertTo-Json -InputObject ([ordered]@{revision='compact-product-timing-fixture-v1';order='FCOOCF';exit_code=0;report=('x' * 1048576)}) -Compress) Reply FCOOCF } $envelopeError 'outer transport stays within 1 MiB'
$summary=New-OwnerSummary $report
$summary.private='synthetic'
Reject { ConvertTo-CompactProductTimingFixtureSummary (ConvertTo-Json -InputObject $summary -Depth 16 -Compress) $report 0 0 } $summaryError 'owner summary private field rejected'
$summary.Remove('private')
$summary.product_timing.samples[1].mode='F'
Reject { ConvertTo-CompactProductTimingFixtureSummary (ConvertTo-Json -InputObject $summary -Depth 16 -Compress) $report 0 0 } $summaryError 'owner summary cannot relabel candidate'
$summary.product_timing.samples[1].mode='C'
$summary.product_timing.samples[1].sample.delivery_timing.writer_write_ms = 9.5
Reject { ConvertTo-CompactProductTimingFixtureSummary (ConvertTo-Json -InputObject $summary -Depth 16 -Compress) $report 0 0 } $summaryError 'owner summary cannot change validated delivery duration'
$summary.product_timing.samples[1].sample.delivery_timing.writer_write_ms = 2.5
$summary.detached=$false
Reject { ConvertTo-CompactProductTimingFixtureSummary (ConvertTo-Json -InputObject $summary -Depth 16 -Compress) $report 0 0 } $summaryError 'successful owner must attest detach'
Write-Output ('RESULT: PASS (' + $checks + ' checks)')
