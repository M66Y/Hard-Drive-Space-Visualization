#requires -Version 7.4
# Strict, path-free evidence for the test-only C97 Native supplement pair.
# KernelMatrixEvidence.ps1 supplies Assert-UniqueJsonKeys.
function ConvertTo-NativePairFixtureEvidence([string]$Json, [string]$Order, [int]$ExitCode) {
    try {
        if ($Order -cnotin @('original-first','candidate-first') -or $ExitCode -notin @(0,1,3)) { throw 'invalid' }
        Assert-UniqueJsonKeys $Json
        $value = ConvertFrom-Json -InputObject $Json -AsHashtable -NoEnumerate -Depth 8
        $fields = @('schema','revision','status','order','matched','snapshot_cleanup_confirmed',
            'unique_native_requests','original_native_ms','candidate_native_ms',
            'original_ancestor_attributes','candidate_ancestor_attributes',
            'original_leaf_opens','original_leaf_releases','candidate_leaf_opens','candidate_leaf_releases',
            'excluded_reparse_entries','failure_code')
        if ($value -isnot [Collections.IDictionary] -or $value.Count -ne $fields.Length) { throw 'invalid' }
        foreach ($key in $value.Keys) { if ($key -cnotin $fields) { throw 'invalid' } }
        if ($value.schema -isnot [int] -and $value.schema -isnot [long]) { throw 'invalid' }
        if ($value.schema -ne 1 -or $value.revision -isnot [string] -or
            $value.revision -cne 'native-supplement-pair-v1' -or $value.order -isnot [string] -or
            $value.order -cne $Order -or $value.status -isnot [string] -or
            $value.status -cnotin @('matched','failed') -or $value.matched -isnot [bool] -or
            $value.snapshot_cleanup_confirmed -isnot [bool] -or $value.failure_code -isnot [string]) { throw 'invalid' }
        foreach ($field in @('unique_native_requests','original_ancestor_attributes','candidate_ancestor_attributes',
            'original_leaf_opens','original_leaf_releases','candidate_leaf_opens','candidate_leaf_releases',
            'excluded_reparse_entries')) {
            $number = $value[$field]
            $maximum = if ($field -ceq 'excluded_reparse_entries') { 1048576 } elseif ($field -ceq 'unique_native_requests') { 20000 } else { 1000000 }
            if (($number -isnot [int] -and $number -isnot [long]) -or $number -lt 0 -or $number -gt $maximum) { throw 'invalid' }
        }
        foreach ($field in @('original_native_ms','candidate_native_ms')) {
            $number = $value[$field]
            if (($number -isnot [double] -and $number -isnot [int] -and $number -isnot [long]) -or
                -not [double]::IsFinite([double]$number) -or $number -lt 0 -or $number -gt 900000) { throw 'invalid' }
        }
        $isMatched = $value.status -ceq 'matched'
        if ($isMatched) {
            if ($ExitCode -ne 0 -or -not $value.matched -or -not $value.snapshot_cleanup_confirmed -or
                $value.failure_code -cne 'None' -or $value.unique_native_requests -lt 1 -or
                $value.original_leaf_opens -ne $value.unique_native_requests -or
                $value.candidate_leaf_opens -ne $value.unique_native_requests -or
                $value.original_leaf_opens -ne $value.original_leaf_releases -or
                $value.candidate_leaf_opens -ne $value.candidate_leaf_releases) { throw 'invalid' }
        } else {
            if ($value.matched -or $value.failure_code -cnotin @('InputRejected','FixtureRejected','LimitExceeded',
                'LookupFailed','Mismatch','Cancelled','CleanupUnconfirmed','ReportWriteFailed') -or
                (($ExitCode -eq 1) -ne $value.snapshot_cleanup_confirmed) -or
                (($value.failure_code -ceq 'CleanupUnconfirmed') -ne ($ExitCode -eq 3))) { throw 'invalid' }
            foreach ($field in @('unique_native_requests','original_native_ms','candidate_native_ms',
                'original_ancestor_attributes','candidate_ancestor_attributes','original_leaf_opens','original_leaf_releases',
                'candidate_leaf_opens','candidate_leaf_releases','excluded_reparse_entries')) {
                if ($value[$field] -ne 0) { throw 'invalid' }
            }
        }
        $safe = [ordered]@{}
        foreach ($field in $fields) { $safe[$field] = $value[$field] }
        return $safe
    } catch { throw 'NATIVE_PAIR_FIXTURE_EVIDENCE_INVALID' }
}

function Read-NativePairFixtureEvidence([string]$Path, [string]$Order, [int]$ExitCode) {
    try {
        $item = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
            $item.Length -lt 2 -or $item.Length -gt 65536) { throw 'invalid' }
        $json = [IO.File]::ReadAllText($item.FullName, [Text.UTF8Encoding]::new($false,$true))
        return ConvertTo-NativePairFixtureEvidence $json $Order $ExitCode
    } catch { throw 'NATIVE_PAIR_FIXTURE_EVIDENCE_INVALID' }
}

function Assert-NativePairMayClean([bool]$RunnerStopped, [bool]$SnapshotAttempted,
    [bool]$SnapshotCleanupConfirmed) {
    if (-not $RunnerStopped -or ($SnapshotAttempted -and -not $SnapshotCleanupConfirmed)) {
        throw 'NATIVE_PAIR_CLEANUP_UNSAFE'
    }
}
