# Integration check: Windows PowerShell 5.1, appended/rotated/truncated logs, redaction and clean stop.
$ErrorActionPreference = 'Stop'
$workspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$fixture = Join-Path $workspace ('Logs/LinkDiagnosticsChecks/fixture-' + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $fixture 'source'
$output = Join-Path $fixture 'output'
$null = New-Item -ItemType Directory -Path $source,$output -Force
$file = Join-Path $source 'Service_test1.txt'
[IO.File]::WriteAllText($file, "12/09 10:00:00.000 OLD_ENTRY USB device disconnected`n")
$shell = Join-Path $env:SystemRoot 'System32/WindowsPowerShell/v1.0/powershell.exe'
$script = Join-Path $PSScriptRoot 'Watch-Link.ps1'
$arguments = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + $script +
    '" -OutputDirectory "' + $output + '" -SourceLogDirectory "' + $source +
    '" -DurationSeconds 35 -NoGpu'
$process = Start-Process -FilePath $shell -ArgumentList $arguments -WindowStyle Hidden -PassThru
$hostLog = Join-Path $output 'host.jsonl'

function Read-SharedText([string]$path) {
    $stream = [IO.File]::Open($path, 'Open', 'Read', 'ReadWrite')
    $reader = [IO.StreamReader]::new($stream)
    try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}

function Wait-For([string]$pattern) {
    $limit = [DateTime]::UtcNow.AddSeconds(12)
    while ([DateTime]::UtcNow -lt $limit) {
        if ((Test-Path $hostLog) -and ((Read-SharedText $hostLog) -match $pattern)) { return }
        if ($process.HasExited) { throw 'Monitor exited before expected event.' }
        Start-Sleep -Milliseconds 200
    }
    throw "Missing event: $pattern"
}

try {
    Wait-For 'log_source'
    if ((Read-SharedText $hostLog) -match 'usb_lost') { throw 'Historical lines must not be imported.' }
    [IO.File]::AppendAllText($file, "12/09 10:01:00.000 USB device disconnected secret=DO_NOT_COPY_TEST_SECRET`n")
    Wait-For 'usb_lost'
    [IO.File]::AppendAllText($file, "12/09 10:01:01.000 Glitches: 52, Deadline: -8470.68ms, Transmission: 8491.05ms, secret=DO_NOT_COPY_TEST_SECRET`n12/09 10:01:02.000 Failed to find decode timing index.`n")
    Wait-For 'link_stream_metrics'
    Wait-For 'video_timing_error'
    $newFile = Join-Path $source 'Service_test2.txt'
    [IO.File]::WriteAllText($newFile, "12/09 10:02:00.000 App oculus-client has exited with error: 3221225477`n")
    Wait-For 'process_abnormal_exit'
    [IO.File]::WriteAllText($newFile, "Mock Camera`n")
    Wait-For 'log_truncated'
    Wait-For 'camera_mock'
    [IO.File]::WriteAllText((Join-Path $output 'unity.jsonl'), "{}`n")
    Wait-For '"state":"fresh"'
    [IO.File]::SetLastWriteTimeUtc((Join-Path $output 'unity.jsonl'), [DateTime]::UtcNow.AddSeconds(-20))
    Wait-For '"state":"stale"'
    [IO.File]::WriteAllText((Join-Path $output 'stop.request'), 'test')
    if (!$process.WaitForExit(16000)) { throw 'Stop grace period exceeded.' }
    if ($process.ExitCode -ne 0) { throw 'Monitor process failed.' }
    $text = [IO.File]::ReadAllText($hostLog)
    $records = @(Get-Content $hostLog | ForEach-Object { $_ | ConvertFrom-Json })
    if ($text -match 'DO_NOT_COPY_TEST_SECRET|OLD_ENTRY') { throw 'Raw source data leaked.' }
    if ($records.kind -contains 'monitor_error') { throw 'Monitor reported an internal error.' }
    $metrics = $records | Where-Object kind -eq 'link_stream_metrics' | Select-Object -First 1
    if ($metrics.data.glitches -ne 52 -or $metrics.data.transmissionMs -ne 8491.05 -or $metrics.data.deadlineMs -ne -8470.68) { throw 'Stream metrics parsed incorrectly.' }
    if ($records[-1].kind -ne 'monitor_stop' -or $records[-1].data.reason -ne 'requested') { throw 'Missing orderly stop.' }
    Write-Output "PASS: $($records.Count) JSON records; append, rotation, truncation, heartbeat, redaction, stop."
    Write-Output "Test artifacts: $fixture"
} finally {
    if (!$process.HasExited) { $process.Kill() }
    $process.Dispose()
}
