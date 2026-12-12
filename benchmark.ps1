param([Parameter(Mandatory=$true)][string[]]$Executable)
$ErrorActionPreference = 'Stop'
foreach ($item in $Executable) {
    $app = (Resolve-Path -LiteralPath $item).Path
    $log = Join-Path $env:TEMP ("snkwz-benchmark-" + [Guid]::NewGuid().ToString('N') + ".txt")
    $stopwatch = [Diagnostics.Stopwatch]::StartNew()
    $cpu = 0.0
    $peak = 0L
    try {
        $process = Start-Process -WindowStyle Hidden -FilePath $app -ArgumentList @('--read-only-audit', ('"' + $log + '"')) -PassThru
        try {
            while (!$process.WaitForExit(150)) {
                if ($stopwatch.Elapsed.TotalMinutes -gt 5) { throw 'Read-only benchmark did not finish within five minutes.' }
                $process.Refresh()
                try {
                    $cpu = [Math]::Max($cpu, $process.TotalProcessorTime.TotalSeconds)
                    $peak = [Math]::Max($peak, $process.PeakWorkingSet64)
                } catch [InvalidOperationException] { }
            }
            if ($process.ExitCode -ne 0) { throw "Read-only audit failed with exit code $($process.ExitCode)." }
        } finally { $process.Dispose() }
        "Version $((Get-Item -LiteralPath $app).VersionInfo.ProductVersion)"
        "Process wall seconds $([Math]::Round($stopwatch.Elapsed.TotalSeconds, 2)); sampled CPU seconds $([Math]::Round($cpu, 2)); peak working set MiB $([Math]::Round($peak / 1MB, 1))"
        Get-Content -Raw -Encoding UTF8 -LiteralPath $log
    } finally {
        if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log }
    }
}
