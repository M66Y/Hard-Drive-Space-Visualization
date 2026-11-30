#requires -Version 7.4
# Bounded stdout capture. Only exact fixed stage markers become user notices;
# all report JSON remains in memory for strict validation by both processes.
function Read-CompactProductTimingReport {
    param(
        [Parameter(Mandatory)][IO.StreamReader]$Reader,
        [Parameter(Mandatory)][ValidateSet('FCOOCF','CFOOFC')][string]$Order,
        [Parameter(Mandatory)][Text.StringBuilder]$Report,
        [Parameter(Mandatory)][Threading.CancellationToken]$Cancellation
    )
    $starts = @{
        F = '{"revision":"personal-ntfs-product-timing-v1","kind":"stage","mode":"F","stage":"Bridge_LaunchStarting"}'
        C = '{"revision":"personal-ntfs-product-timing-v1","kind":"stage","mode":"C","stage":"Bridge_LaunchStarting"}'
        O = '{"revision":"personal-ntfs-product-timing-v1","kind":"stage","mode":"O","stage":"Ordinary_Start"}'
    }
    $maximum = 786432
    $buffer = [char[]]::new(4096)
    $memory = [Memory[char]]::new($buffer)
    $round = 0
    $lineStart = 0
    while ($true) {
        $Cancellation.ThrowIfCancellationRequested()
        $read = $Reader.ReadAsync($memory, $Cancellation).AsTask().WaitAsync($Cancellation).GetAwaiter().GetResult()
        if ($read -eq 0) { break }
        $offset = $Report.Length
        if ($read -gt $maximum - $offset) { throw 'COMPACT_PRODUCT_TIMING_REPORT_LIMIT' }
        $chunk = [string]::new($buffer, 0, $read)
        [void]$Report.Append($chunk)
        for ($end = $chunk.IndexOf("`n"); $end -ge 0; $end = $chunk.IndexOf("`n", $end + 1)) {
            $length = $offset + $end - $lineStart
            if ($length -gt 65536) { throw 'COMPACT_PRODUCT_TIMING_LINE_LIMIT' }
            if ($round -lt $Order.Length -and $length -le 128) {
                $line = $Report.ToString($lineStart, $length).TrimEnd([char]13)
                $mode = [string]$Order[$round]
                if ($line -ceq $starts[$mode]) {
                    $round++
                    if ($mode -cne 'O') {
                        Write-Output "COMPACT_PRODUCT_TIMING: Fast scan $round/$($Order.Length) requesting administrator permission"
                    }
                }
            }
            $lineStart = $offset + $end + 1
        }
        if ($Report.Length - $lineStart -gt 65536) { throw 'COMPACT_PRODUCT_TIMING_LINE_LIMIT' }
    }
    if ([Text.Encoding]::UTF8.GetByteCount($Report.ToString()) -gt $maximum) { throw 'COMPACT_PRODUCT_TIMING_REPORT_LIMIT' }
}
