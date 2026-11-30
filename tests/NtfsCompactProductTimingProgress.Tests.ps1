#requires -Version 7.4
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot '../scripts/ntfs-prototype/CompactProductTimingProgress.ps1')

$checks=0
function Assert-True([bool]$Condition,[string]$Code) {
    $script:checks++
    if (-not $Condition) { throw ('COMPACT_PROGRESS_TEST_FAILED:'+$Code) }
}
function Invoke-Read([string]$Text,[string]$Order='FCOOCF',[switch]$Cancel) {
    $stream=[IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($Text))
    $reader=[IO.StreamReader]::new($stream,[Text.Encoding]::UTF8)
    $report=[Text.StringBuilder]::new()
    $stop=[Threading.CancellationTokenSource]::new()
    try {
        if($Cancel){$stop.Cancel()}
        $notices=@(Read-CompactProductTimingReport -Reader $reader -Order $Order -Report $report -Cancellation $stop.Token)
        return [ordered]@{notices=$notices;report=$report.ToString()}
    } finally {$stop.Dispose();$reader.Dispose();$stream.Dispose()}
}
function Assert-Rejected([string]$Text,[string]$Expected,[string]$Order='FCOOCF',[switch]$Cancel) {
    $rejected=$false
    try {[void](Invoke-Read $Text $Order -Cancel:$Cancel)}
    catch {$rejected=if($Cancel){$true}else{$_.Exception.Message -like ('*'+$Expected+'*')}}
    Assert-True $rejected $Expected
}

$line=@{
    F='{"revision":"personal-ntfs-product-timing-v1","kind":"stage","mode":"F","stage":"Bridge_LaunchStarting"}'
    C='{"revision":"personal-ntfs-product-timing-v1","kind":"stage","mode":"C","stage":"Bridge_LaunchStarting"}'
    O='{"revision":"personal-ntfs-product-timing-v1","kind":"stage","mode":"O","stage":"Ordinary_Start"}'
}
foreach($order in @('FCOOCF','CFOOFC')){
    $rows=[Collections.Generic.List[string]]::new()
    foreach($mode in $order.ToCharArray()){$rows.Add($line[[string]$mode])}
    $text=($rows -join "`n")+"`n"
    $result=Invoke-Read $text $order
    Assert-True ($result.report -ceq $text) ('RetainsBytes'+$order)
    Assert-True ($result.notices.Count -eq 4) ('OnlyFastNotices'+$order)
    Assert-True (($result.notices -join ' ') -notmatch 'scope|path|AsukaLensFixture') ('NoPrivateNotices'+$order)
}
$wrong=$line.C+"`n"+$line.O+"`n"
Assert-True ((Invoke-Read $wrong).notices.Count -eq 0) 'NoNoticeForWrongOrder'
Assert-Rejected ([string]::new('x',65537)) 'COMPACT_PRODUCT_TIMING_LINE_LIMIT'
Assert-Rejected (([string]::new('a',64000)+"`n")*13) 'COMPACT_PRODUCT_TIMING_REPORT_LIMIT'
Assert-Rejected ($line.F+"`n") 'OperationCanceled' -Cancel
Write-Output "PASS compact timing progress checks=$checks; synthetic_only=True"
