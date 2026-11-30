#requires -Version 7.4
# Strict, test-only evidence for the six-run compact writer comparison.
# Load KernelMatrixEvidence.ps1 and ProductTimingFixtureEvidence.ps1 first.
# This file does not widen the existing FO/FOOF parser or its owner contract.

function Assert-CompactTimingFields($Value, [string[]]$Fields) {
    if ($Value -isnot [Collections.IDictionary] -or $Value.Count -ne $Fields.Length) { throw 'invalid' }
    foreach ($key in $Value.Keys) { if ($key -cnotin $Fields) { throw 'invalid' } }
}

function Assert-CompactTimingFlag($Value, [bool]$Expected) {
    if ($Value -isnot [bool] -or $Value -ne $Expected) { throw 'invalid' }
}

# Test-only delivery measurements are checked before the sample is projected
# into the unchanged FO/FOOF evidence parser. The five phases are not summed:
# receiving a frame can overlap the helper's write of that same frame.
function ConvertTo-CompactTimingDelivery($Value, [string]$Mode, $Total) {
    if ($null -eq $Value) { return $null }
    if ($Mode -ceq 'O' -or ($Total -isnot [int] -and $Total -isnot [long] -and
        $Total -isnot [double]) -or -not [double]::IsFinite([double]$Total) -or
        $Total -lt 0 -or $Total -gt 780000) { throw 'invalid' }
    $fields = @('snapshot_cleanup_ms','writer_preflight_ms','writer_write_ms',
        'receiver_frame_read_ms','receiver_decode_ms')
    Assert-CompactTimingFields $Value $fields
    $safe = [ordered]@{}
    foreach ($field in $fields) {
        $duration = $Value[$field]
        if (($duration -isnot [int] -and $duration -isnot [long] -and $duration -isnot [double]) -or
            -not [double]::IsFinite([double]$duration) -or $duration -lt 0 -or
            $duration -gt $Total + 1) { throw 'invalid' }
        $safe[$field] = [double]$duration
    }
    return $safe
}

function Assert-CompactTimingNextStage([string]$Stage, [string]$Mode, $Stages) {
    $bridge = @('Bridge_LaunchStarting','Bridge_LaunchReturned','Bridge_Connected','Bridge_ResultDecoded')
    $fast = @('Fast_Preparing','Fast_Snapshot','Fast_Discovering','Fast_Reading','Fast_Supplementing',
        'Fast_Building','Fast_Cleanup')
    $ordinary = @('Ordinary_Preparing','Ordinary_Scanning','Ordinary_Verifying','Ordinary_Reusing','Ordinary_Finalizing')
    if ($Stages.Count -ge 127 -or $Stages.Contains('UiHandoff') -or
        ($Stages.Count -gt 0 -and $Stage -ceq $Stages[$Stages.Count-1])) { throw 'invalid' }
    if ($Mode -ceq 'O') {
        if ($Stages.Count -eq 0) {
            if ($Stage -cne 'Ordinary_Start') { throw 'invalid' }
        } elseif ($Stage -cne 'UiHandoff' -and $Stage -cnotin $ordinary) { throw 'invalid' }
    } elseif ($Stage -cin $bridge) {
        $step = [array]::IndexOf($bridge, $Stage)
        if ($Stages.Contains($Stage) -or ($step -eq 0 -and $Stages.Count -ne 0) -or
            ($step -gt 0 -and -not $Stages.Contains($bridge[$step-1])) -or
            ($step -lt 3 -and $Stages.Count -ne $step) -or
            ($step -eq 3 -and ($Stages[$Stages.Count-1] -cne 'Fast_Cleanup' -or
                -not $Stages.Contains('Fast_Building')))) { throw 'invalid' }
    } elseif ($Stage -cin $fast) {
        if (-not $Stages.Contains('Bridge_Connected') -or $Stages.Contains('Bridge_ResultDecoded') -or
            $Stages.Contains('Fast_Cleanup')) { throw 'invalid' }
        $previous = $Stages[$Stages.Count-1]
        switch -CaseSensitive ($Stage) {
            'Fast_Preparing' { if ($previous -cne 'Bridge_Connected') { throw 'invalid' } }
            'Fast_Snapshot' { if ($previous -cnotin @('Bridge_Connected','Fast_Preparing')) { throw 'invalid' } }
            'Fast_Reading' { if ($previous -cnotin @('Fast_Snapshot','Fast_Discovering')) { throw 'invalid' } }
            'Fast_Discovering' { if ($previous -cne 'Fast_Reading' -or $Stages.Contains($Stage)) { throw 'invalid' } }
            'Fast_Supplementing' { if ($previous -cne 'Fast_Reading' -or
                -not $Stages.Contains('Fast_Discovering')) { throw 'invalid' } }
            'Fast_Building' { if ($previous -cnotin @('Fast_Reading','Fast_Supplementing') -or
                -not $Stages.Contains('Fast_Discovering')) { throw 'invalid' } }
            'Fast_Cleanup' { if (-not $Stages.Contains('Fast_Snapshot')) { throw 'invalid' } }
        }
    } elseif ($Stage -cne 'UiHandoff' -or -not $Stages.Contains('Bridge_ResultDecoded')) { throw 'invalid' }
}

function ConvertTo-CompactProductTimingFixtureEnvelope([string]$Json, [string]$Kind, [string]$Order) {
    try {
        if ($Kind -cnotin @('Ready','Reply') -or $Order -cnotin @('FCOOCF','CFOOFC')) { throw 'invalid' }
        Assert-UniqueJsonKeys $Json -MaxUtf8Bytes $(if ($Kind -ceq 'Reply') { 1048576 } else { 65536 })
        $value = ConvertFrom-Json -InputObject $Json -AsHashtable -NoEnumerate -Depth 16
        $fields = if ($Kind -ceq 'Ready') { @('revision','scope','volume','order','files') } else {
            @('revision','order','exit_code','report')
        }
        Assert-CompactTimingFields $value $fields
        if ($value.revision -isnot [string] -or $value.revision -cne 'compact-product-timing-fixture-v1' -or
            $value.order -isnot [string] -or $value.order -cne $Order) { throw 'invalid' }
        if ($Kind -ceq 'Ready') {
            if ($value.scope -isnot [string] -or $value.volume -isnot [string] -or
                ($value.files -isnot [int] -and $value.files -isnot [long]) -or $value.files -ne 100000) { throw 'invalid' }
        } elseif (($value.exit_code -isnot [int] -and $value.exit_code -isnot [long]) -or
            $value.exit_code -notin @(0,1,3) -or $value.report -isnot [string]) { throw 'invalid' }
        return $value
    } catch { throw 'COMPACT_PRODUCT_TIMING_FIXTURE_ENVELOPE_INVALID' }
}

# The old evidence parser is the authority for every stage/sample field. Give
# it one real run and a fixed, harmless ordinary anchor, or one previously
# validated fast run and a real ordinary run. This does not synthesize a result
# fingerprint: the six original adjacent comparisons are checked below.
function New-CompactTimingOrdinaryAnchor {
    $stages = @('Ordinary_Start','Ordinary_Preparing','Ordinary_Scanning','Ordinary_Finalizing','UiHandoff')
    $rows = [Collections.Generic.List[object]]::new()
    $intervals = [ordered]@{UiStart=2.0}
    $transitions = [Collections.Generic.List[object]]::new()
    $transitions.Add([ordered]@{phase='UiStart';at_ms=0.0})
    $at = 2
    foreach ($stage in $stages) {
        $rows.Add([ordered]@{revision='personal-ntfs-product-timing-v1';kind='stage';mode='O';stage=$stage})
        $intervals[$stage] = 2.0
        $transitions.Add([ordered]@{phase=$stage;at_ms=$at})
        $at += 2
    }
    $resources = [ordered]@{cpu_ms=0.0;sampled_peak_working_set_bytes=$null;process_read_bytes=$null;
        process_write_bytes=$null;start_working_set_bytes=$null;end_working_set_bytes=$null;samples=0}
    $rows.Add([ordered]@{revision='personal-ntfs-product-timing-v1';kind='sample';mode='O'
        total_ms=$at;coordinator_available_ms=($at-2);ui_handoff_query_and_final_paint_ms=2
        bridge_ms=$null;publication_validation_ms=$null;first_observed_preview_ms=$null
        intervals=$intervals;transitions=$transitions.ToArray();dropped_transition_details=0
        ui_resources=$resources;helper_resources_at_result=$null
        helper_resource_scope='launch returned to decoded result; excludes earlier initialization and later shutdown'
        launch_wait_includes_consent_and_startup=$false;human_wait_separately_measurable=$false
        phases_observed_at_client=$true;cleanup_transfer_decode_combined=$false
        ui_drawing_included=$true;synchronous_final_paint_included=$true;dwm_presentation_measured=$false
        initialization_excluded=$true;audit_added=$false;cleanup_confirmed=$true;fallback=$false;physical_io_measured=$false
        resource_sample_interval_ms=250;gc_between_runs=$true;compact_diagnostics_retained_between_runs=$true})
    return ,$rows.ToArray()
}

function ConvertTo-CompactTimingLegacyRun([object[]]$Rows) {
    $copy = [Collections.Generic.List[object]]::new()
    foreach ($row in $Rows) {
        $clone = [ordered]@{}
        foreach ($key in $row.Keys) {
            if ($row.kind -ceq 'sample' -and $key -ceq 'delivery_timing') { continue }
            $clone[$key] = $row[$key]
        }
        if ($clone.mode -ceq 'C') { $clone.mode = 'F' }
        $copy.Add($clone)
    }
    return ,$copy.ToArray()
}

function New-CompactTimingEqualComparison {
    return [ordered]@{revision='personal-ntfs-timing-v2';kind='comparison';left='F';right='O'
        included_scope_equal=$true;root_metrics_equal=$true;exclusions_equal=$true;exclusion_details_complete=$true
        other_issues_absent=$true;allocation_known=$true;all_equal=$true;changes_or_scope_difference_observed=$false
        added_entries_observed=$false;removed_entries_observed=$false;entry_type_changes_observed=$false
        identity_changes_observed=$false;file_logical_changes_observed=$false;file_allocation_changes_observed=$false
        file_link_changes_observed=$false;snapshot_mtime_check_available=$true
        changed_entry_mtime_after_snapshot=$false;difference_categories_prove_external_changes=$false}
}

function Assert-CompactTimingRun([object[]]$Rows, [string]$Mode, [object[]]$FirstFastRows,
    [object[]]$OrdinaryAnchor) {
    $normalized = ConvertTo-CompactTimingLegacyRun $Rows
    $pair = [Collections.Generic.List[object]]::new()
    if ($Mode -ceq 'O') {
        if ($null -eq $FirstFastRows) { throw 'invalid' }
        $pair.AddRange([object[]]$FirstFastRows)
        $pair.AddRange([object[]]$normalized)
    } else {
        $pair.AddRange([object[]]$normalized)
        $pair.AddRange([object[]]$OrdinaryAnchor)
    }
    $pair.Add((New-CompactTimingEqualComparison))
    $pair.Add([ordered]@{revision='personal-ntfs-timing-v2';kind='complete';order='FO';compared=$true
        all_equal=$true;requested_order_finished=$true;performance_conclusion_allowed=$false;files_written=$false
        diagnostic_pair_only=$true;stable_speedup_claim_allowed=$false;ui_drawing_included=$true})
    $report = (($pair.ToArray() | ForEach-Object { ConvertTo-Json -InputObject $_ -Compress -Depth 16 }) -join "`n") + "`n"
    $evidence = ConvertTo-NtfsProductTimingFixtureEvidence $report 0 FO
    if (-not $evidence.comparable -or -not $evidence.cleanup_confirmed) { throw 'invalid' }
    return [ordered]@{sample=$(if ($Mode -ceq 'O') { $evidence.ordinary } else { $evidence.fast });normalized=$normalized}
}

function ConvertTo-NtfsCompactProductTimingFixtureEvidence([string]$Report, [int]$ExitCode,
    [string]$Order = 'FCOOCF', [switch]$RequireDeliveryTiming) {
    $invalid = 'COMPACT_PRODUCT_TIMING_FIXTURE_EVIDENCE_INVALID'
    try {
        if ($Order -cnotin @('FCOOCF','CFOOFC') -or $ExitCode -notin @(0,1,3) -or
            [string]::IsNullOrEmpty($Report) -or [Text.Encoding]::UTF8.GetByteCount($Report) -gt 786432) { throw 'invalid' }
        if ($Report.EndsWith("`r`n")) { $Report = $Report.Substring(0,$Report.Length-2) }
        elseif ($Report.EndsWith("`n")) { $Report = $Report.Substring(0,$Report.Length-1) }
        $lines = $Report -split '\r?\n'
        if ($lines.Count -gt 774) { throw 'invalid' }
        $ordinaryAnchor = New-CompactTimingOrdinaryAnchor
        $firstFastRows = $null
        $pending = [Collections.Generic.List[object]]::new()
        $pendingStages = [Collections.Generic.List[string]]::new()
        $samples = [Collections.Generic.List[object]]::new()
        $deliveryFormat = $null
        $comparisonCount = 0
        $lastEqual = $true
        $terminal = $null
        $fastStages = @('Bridge_LaunchStarting','Bridge_LaunchReturned','Bridge_Connected','Bridge_ResultDecoded',
            'Fast_Preparing','Fast_Snapshot','Fast_Discovering','Fast_Reading','Fast_Supplementing','Fast_Building','Fast_Cleanup',
            'Snapshot','Discovering','Reading','Supplementing','Building','Cleanup')
        $ordinaryStages = @('Ordinary_Start','Ordinary_Preparing','Ordinary_Scanning','Ordinary_Verifying',
            'Ordinary_Reusing','Ordinary_Finalizing')
        $failureCodes = @('AppHostRequired','Unsupported','PermissionDenied','LimitExceeded','SourceChanged',
            'SnapshotFailed','ReadFailed','Cancelled','ProtocolError','CleanupUnconfirmed','InternalError',
            'TimingInputOrFingerprint','TimingFailed')
        foreach ($line in $lines) {
            if ($null -ne $terminal) { throw 'invalid' }
            Assert-UniqueJsonKeys $line
            $row = ConvertFrom-Json -InputObject $line -AsHashtable -NoEnumerate -Depth 16
            if ($row -isnot [Collections.IDictionary] -or $row.revision -isnot [string] -or
                $row.kind -isnot [string]) { throw 'invalid' }
            if (-not $lastEqual -and $row.kind -cne 'complete') { throw 'invalid' }
            $awaitingComparison = $samples.Count -gt 1 -and $comparisonCount -lt ($samples.Count - 1)
            $nextMode = if ($samples.Count -lt 6) { [string]$Order[$samples.Count] } else { $null }
            switch -CaseSensitive ($row.kind) {
                'stage' {
                    Assert-CompactTimingFields $row @('revision','kind','mode','stage')
                    if ($row.revision -cne 'personal-ntfs-product-timing-v1' -or $null -eq $nextMode -or
                        $awaitingComparison -or $row.mode -isnot [string] -or $row.mode -cne $nextMode -or
                        $row.stage -isnot [string] -or $pending.Count -ge 127) { throw 'invalid' }
                    Assert-CompactTimingNextStage $row.stage $nextMode $pendingStages
                    $pending.Add($row)
                    $pendingStages.Add($row.stage)
                }
                'sample' {
                    if ($row.revision -cne 'personal-ntfs-product-timing-v1' -or $null -eq $nextMode -or
                        $awaitingComparison -or $row.mode -isnot [string] -or $row.mode -cne $nextMode) { throw 'invalid' }
                    $hasDelivery = @($row.Keys) -ccontains 'delivery_timing'
                    if ($null -eq $deliveryFormat) { $deliveryFormat = $hasDelivery }
                    elseif ($deliveryFormat -ne $hasDelivery) { throw 'invalid' }
                    $delivery = if ($hasDelivery) {
                        ConvertTo-CompactTimingDelivery $row.delivery_timing $nextMode $row.total_ms
                    } else { $null }
                    # Live F/C runs must carry measured helper and receiver phases.
                    # The optional reader still accepts historical and synthetic reports.
                    if ($RequireDeliveryTiming -and $nextMode -cne 'O' -and $null -eq $delivery) {
                        throw 'invalid'
                    }
                    $pending.Add($row)
                    $run = Assert-CompactTimingRun $pending.ToArray() $nextMode $firstFastRows $ordinaryAnchor
                    if ($hasDelivery) { $run.sample['delivery_timing'] = $delivery }
                    $samples.Add([ordered]@{mode=$nextMode;sample=$run.sample})
                    if ($null -eq $firstFastRows) { $firstFastRows = $run.normalized }
                    $pending.Clear()
                    $pendingStages.Clear()
                }
                'comparison' {
                    $equalFields = @('included_scope_equal','root_metrics_equal','exclusions_equal',
                        'exclusion_details_complete','other_issues_absent','allocation_known')
                    $differenceFields = @('added_entries_observed','removed_entries_observed','entry_type_changes_observed',
                        'identity_changes_observed','file_logical_changes_observed','file_allocation_changes_observed',
                        'file_link_changes_observed','changed_entry_mtime_after_snapshot')
                    Assert-CompactTimingFields $row (@('revision','kind','left','right','all_equal',
                        'changes_or_scope_difference_observed','snapshot_mtime_check_available',
                        'difference_categories_prove_external_changes')+$equalFields+$differenceFields)
                    if ($row.revision -cne 'personal-ntfs-timing-v2' -or -not $awaitingComparison -or
                        $pending.Count -ne 0 -or $row.left -isnot [string] -or $row.right -isnot [string] -or
                        $row.left -cne $samples[$samples.Count-2].mode -or
                        $row.right -cne $samples[$samples.Count-1].mode) { throw 'invalid' }
                    $allEqual = $true
                    foreach ($field in $equalFields) {
                        if ($row[$field] -isnot [bool]) { throw 'invalid' }
                        $allEqual = $allEqual -and $row[$field]
                    }
                    foreach ($field in $differenceFields) {
                        if ($row[$field] -isnot [bool] -or ($allEqual -and $row[$field])) { throw 'invalid' }
                    }
                    Assert-CompactTimingFlag $row.all_equal $allEqual
                    Assert-CompactTimingFlag $row.changes_or_scope_difference_observed (-not $allEqual)
                    Assert-CompactTimingFlag $row.difference_categories_prove_external_changes $false
                    Assert-CompactTimingFlag $row.snapshot_mtime_check_available ($row.left -cne 'O' -or $row.right -cne 'O')
                    if ($row.left -ceq 'O' -and $row.right -ceq 'O') {
                        Assert-CompactTimingFlag $row.changed_entry_mtime_after_snapshot $false
                    }
                    $lastEqual = $allEqual
                    $comparisonCount++
                }
                'complete' {
                    $finished = $samples.Count -eq 6
                    $fields = @('revision','kind','order','compared','all_equal','requested_order_finished',
                        'performance_conclusion_allowed','files_written')
                    if ($lastEqual) { $fields += @('diagnostic_pair_only','stable_speedup_claim_allowed','ui_drawing_included') }
                    Assert-CompactTimingFields $row $fields
                    if ($row.revision -cne 'personal-ntfs-timing-v2' -or $pending.Count -ne 0 -or
                        $comparisonCount -eq 0 -or $awaitingComparison -or ($lastEqual -and -not $finished) -or
                        $row.order -isnot [string] -or $row.order -cne $Order -or
                        $ExitCode -ne $(if ($lastEqual) { 0 } else { 3 })) { throw 'invalid' }
                    Assert-CompactTimingFlag $row.compared $true
                    Assert-CompactTimingFlag $row.all_equal $lastEqual
                    Assert-CompactTimingFlag $row.requested_order_finished $finished
                    Assert-CompactTimingFlag $row.performance_conclusion_allowed $false
                    Assert-CompactTimingFlag $row.files_written $false
                    if ($lastEqual) {
                        Assert-CompactTimingFlag $row.diagnostic_pair_only $false
                        Assert-CompactTimingFlag $row.stable_speedup_claim_allowed $false
                        Assert-CompactTimingFlag $row.ui_drawing_included $true
                    }
                    $terminal = [ordered]@{status=$(if ($lastEqual) {'comparable'} else {'not_comparable'})
                        comparable=$lastEqual;cleanup_confirmed=$true;code=$null}
                }
                'failed' {
                    Assert-CompactTimingFields $row @('revision','kind','code','stage','cleanup_confirmed',
                        'further_runs_started','performance_conclusion_allowed')
                    if ($row.revision -cne 'personal-ntfs-timing-v2' -or $ExitCode -ne 1 -or
                        ($samples.Count -eq 6 -and -not $awaitingComparison) -or
                        $row.code -isnot [string] -or $row.code -cnotin $failureCodes -or
                        $row.stage -isnot [string] -or
                        $row.stage -cnotin (@('Preparing','UiHandoff','FingerprintOutsideTiming')+$fastStages+$ordinaryStages) -or
                        ($awaitingComparison -and $row.stage -cne 'FingerprintOutsideTiming') -or
                        ($nextMode -ceq 'O' -and $row.stage -cin $fastStages)) { throw 'invalid' }
                    if ($row.cleanup_confirmed -isnot [bool] -or $pending.Count -gt 127) { throw 'invalid' }
                    Assert-CompactTimingFlag $row.further_runs_started $false
                    Assert-CompactTimingFlag $row.performance_conclusion_allowed $false
                    # No unvalidated fast run can attest its own VSS cleanup.
                    $settled = $pending.Count -eq 0 -and ($awaitingComparison -or $nextMode -ceq 'O')
                    $terminal = [ordered]@{status='failed';comparable=$false
                        cleanup_confirmed=($settled -and $row.cleanup_confirmed);code=$row.code}
                }
                default { throw 'invalid' }
            }
        }
        if ($null -eq $terminal) { throw 'invalid' }
        $old = @($samples.ToArray() | Where-Object { $_.mode -ceq 'F' } | Select-Object -First 1)
        $compact = @($samples.ToArray() | Where-Object { $_.mode -ceq 'C' } | Select-Object -First 1)
        $ordinary = @($samples.ToArray() | Where-Object { $_.mode -ceq 'O' } | Select-Object -First 1)
        return [ordered]@{status=$terminal.status;comparable=$terminal.comparable
            cleanup_confirmed=$terminal.cleanup_confirmed;code=$terminal.code
            old_fast_ms=$(if ($old.Count) { $old[0].sample.total_ms })
            compact_ms=$(if ($compact.Count) { $compact[0].sample.total_ms })
            ordinary_ms=$(if ($ordinary.Count) { $ordinary[0].sample.total_ms })
            samples=$samples.ToArray();completed_comparisons=$comparisonCount}
    } catch { throw $invalid }
}

function ConvertTo-CompactProductTimingFixtureSummary([string]$Json, [string]$Report,
    [int]$RunnerExitCode, [int]$OwnerExitCode, [string]$Order = 'FCOOCF') {
    try {
        function Assert-SameCompactTimingValue($Actual, $Expected) {
            if ($null -eq $Expected) { if ($null -ne $Actual) { throw 'invalid' }; return }
            if ($Expected -is [Collections.IDictionary]) {
                if ($Actual -isnot [Collections.IDictionary] -or $Actual.Count -ne $Expected.Count) { throw 'invalid' }
                foreach ($key in $Expected.Keys) {
                    if ($key -cnotin @($Actual.Keys)) { throw 'invalid' }
                    Assert-SameCompactTimingValue $Actual[$key] $Expected[$key]
                }
            } elseif ($Expected -is [array]) {
                if ($Actual -isnot [array] -or $Actual.Length -ne $Expected.Length) { throw 'invalid' }
                for ($index=0; $index -lt $Expected.Length; $index++) {
                    Assert-SameCompactTimingValue $Actual[$index] $Expected[$index]
                }
            } elseif ($Expected -is [bool]) {
                if ($Actual -isnot [bool] -or $Actual -ne $Expected) { throw 'invalid' }
            } elseif ($Expected -is [string]) {
                if ($Actual -isnot [string] -or $Actual -cne $Expected) { throw 'invalid' }
            } elseif (($Expected -is [int] -or $Expected -is [long]) -and
                ($Actual -isnot [int] -and $Actual -isnot [long])) { throw 'invalid' }
            elseif ($Actual -isnot [int] -and $Actual -isnot [long] -and $Actual -isnot [double]) { throw 'invalid' }
            elseif (-not [double]::IsFinite([double]$Actual) -or [double]$Actual -ne [double]$Expected) { throw 'invalid' }
        }
        Assert-UniqueJsonKeys $Json
        $value = ConvertFrom-Json -InputObject $Json -AsHashtable -NoEnumerate -Depth 16
        $evidence = ConvertTo-NtfsCompactProductTimingFixtureEvidence $Report $RunnerExitCode $Order -RequireDeliveryTiming
        $status = if ($evidence.comparable) { 'product_timing_compared' } elseif ($evidence.status -ceq 'not_comparable') {
            'product_timing_not_comparable'
        } else { 'failed' }
        $stage = switch -CaseSensitive ($status) {
            'product_timing_compared' { 'ProductTimingCompared' }
            'product_timing_not_comparable' { 'ProductTimingNotComparable' }
            default { 'RunProductTiming' }
        }
        $code = switch -CaseSensitive ($status) {
            'product_timing_compared' { 'None' }
            'product_timing_not_comparable' { 'ResultsDiffer' }
            default { 'ProductTimingFixtureFailed' }
        }
        if ($value -isnot [Collections.IDictionary] -or $value.status -isnot [string] -or
            $value.status -cnotin @($status,'cleanup_failed') -or
            $value.detached -isnot [bool] -or $value.cleanup_completed -isnot [bool]) { throw 'invalid' }
        $cleanupFailed = $value.status -ceq 'cleanup_failed'
        if (($cleanupFailed -and $value.cleanup_completed) -or
            (-not $cleanupFailed -and (-not $value.detached -or -not $value.cleanup_completed)) -or
            (-not $evidence.cleanup_confirmed -and (-not $cleanupFailed -or $value.detached))) { throw 'invalid' }
        $exit = if ($cleanupFailed -or $status -ceq 'failed') { 1 } elseif ($status -ceq 'product_timing_not_comparable') { 3 } else { 0 }
        if ($OwnerExitCode -ne $exit) { throw 'invalid' }
        $safe = [ordered]@{schema=1;mode='compact-product-timing';status=$value.status;stage=$stage;code=$code
            exit_code=$RunnerExitCode;detached=$value.detached;cleanup_completed=$value.cleanup_completed
            scale_benchmark=$null;snapshot_cleanup_confirmed=$evidence.cleanup_confirmed;native_error=0
            product_timing=$evidence;product_timing_order=$Order;fixture_files=100000}
        Assert-SameCompactTimingValue $value $safe
        return $safe
    } catch { throw 'COMPACT_PRODUCT_TIMING_FIXTURE_SUMMARY_INVALID' }
}
