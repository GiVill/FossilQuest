param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$SourceLogDirectory = (Join-Path $env:LOCALAPPDATA 'Oculus'),
    [int]$UnityProcessId = 0,
    [ValidateRange(1,3600)][int]$DurationSeconds = 3600,
    [switch]$NoGpu
)

# Independent of Unity: survives an Editor crash. Read-only diagnostics, bounded to one hour/32 MiB.
$ErrorActionPreference = 'Stop'
$null = New-Item -ItemType Directory -Path $OutputDirectory -Force
$outputPath = Join-Path $OutputDirectory 'host.jsonl'
$stream = [IO.File]::Open($outputPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::ReadWrite)
$writer = New-Object IO.StreamWriter($stream, (New-Object Text.UTF8Encoding($false)))
$writer.AutoFlush = $true
$sources = @{}
$started = [DateTime]::UtcNow
$deadline = $started.AddSeconds($DurationSeconds)
$nextSlowSample = $started
$stopDeadline = $null
$previousPids = @{}
$lastHeartbeatState = ''
$eventCursor = [DateTime]::Now
$gpu = if (!$NoGpu) { Get-Command nvidia-smi.exe -ErrorAction SilentlyContinue } else { $null }

function Write-Record([string]$kind, $data) {
    $record = [ordered]@{ utc = [DateTime]::UtcNow.ToString('o'); kind = $kind; data = $data }
    $writer.WriteLine(($record | ConvertTo-Json -Depth 6 -Compress))
}

function Record-LinkLine([string]$line, [string]$fileName) {
    # Never copy full logs: they contain account tokens, device IDs, paths and analytics payloads.
    if ($line -match '\[Analytics\]') { return }
    $sourceTime = [regex]::Match($line, '\b\d{2}/\d{2} \d{2}:\d{2}:\d{2}\.\d{3}').Value
    if ($line -match 'Glitches:\s*(\d+),\s*Deadline:\s*(-?[\d.]+)ms,\s*Transmission:\s*([\d.]+)ms') {
        # Preserve only numeric measurements, never the source payload.
        Write-Record 'link_stream_metrics' @{ source=$fileName; sourceLocalTime=$sourceTime;
            glitches=[int]$Matches[1]; deadlineMs=[double]::Parse($Matches[2], [Globalization.CultureInfo]::InvariantCulture);
            transmissionMs=[double]::Parse($Matches[3], [Globalization.CultureInfo]::InvariantCulture) }
        return
    }
    $category = switch -Regex ($line) {
        'exited with error' { 'process_abnormal_exit'; break }
        'DXGI_ERROR|DeviceRemoved|device hung|device lost' { 'gpu_device_error'; break }
        'WinUsb_.*failed|USB device disconnected|oculus_xrs_pc_usb_disconnected' { 'usb_lost'; break }
        'USB device connected|oculus_xrs_pc_usb_connected' { 'usb_seen'; break }
        'timed? out|timeout|connection.*(lost|closed)|state to Disconnected' { 'transport_or_runtime_interruption'; break }
        'Mock Camera' { 'camera_mock'; break }
        'CameraStreaming.*(Error|failed)|Error getting camera' { 'camera_stream_error'; break }
        'Failed to find decode timing index' { 'video_timing_error'; break }
        'SetSessionState|Entered VrMode|vrapi_LeaveVrMode' { 'xr_session_transition'; break }
        'install potentially corrupt' { 'configuration_warning'; break }
        'NVENC.*(error|fail)|encod.*(error|fail)' { 'encoder_error'; break }
        '\{!ERROR!\}|\{WARNING\}' { 'runtime_warning_or_error'; break }
        default { '' }
    }
    if (!$category) { return }
    $codes = @([regex]::Matches($line, 'XR_SESSION_STATE_[A-Z_]+|DXGI_ERROR_[A-Z_]+|(?i)(?:Result[=: ]+|error[: ]+|failed: )-?\d+') | ForEach-Object { $_.Value })
    Write-Record 'link_event' @{ source=$fileName; sourceLocalTime=$sourceTime; category=$category; codes=$codes }
}

function Poll-LinkLogs {
    foreach ($prefix in @('Service_', 'Client_', 'LinkClient_')) {
        $file = Get-ChildItem -LiteralPath $SourceLogDirectory -Filter "$prefix*.txt" -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if (!$file) { continue }
        $key = $prefix
        if (!$sources.ContainsKey($key) -or $sources[$key].path -ne $file.FullName) {
            $rotated = $sources.ContainsKey($key)
            if ($rotated) { $sources[$key].reader.Dispose() }
            $inputStream = [IO.File]::Open($file.FullName, 'Open', 'Read', 'ReadWrite, Delete')
            # Existing logs start at EOF; new rotated logs start at the beginning.
            if (!$rotated) { $null = $inputStream.Seek(0, 'End') }
            $reader = New-Object IO.StreamReader($inputStream)
            $sources[$key] = @{ path=$file.FullName; reader=$reader }
            Write-Record 'log_source' @{ file=$file.Name; fromBeginning=$rotated }
        }
        $reader = $sources[$key].reader
        if ($reader.BaseStream.Length -lt $reader.BaseStream.Position) {
            $reader.DiscardBufferedData()
            $null = $reader.BaseStream.Seek(0, 'Begin')
            Write-Record 'log_truncated' @{ file=$file.Name }
        }
        for ($i=0; $i -lt 500; $i++) {
            $line = $reader.ReadLine()
            if ($null -eq $line) { break }
            Record-LinkLine $line $file.Name
        }
    }
}

function Sample-Gpu {
    if (!$gpu) { return }
    $process = New-Object Diagnostics.Process
    try {
        $process.StartInfo = New-Object Diagnostics.ProcessStartInfo
        $process.StartInfo.FileName = $gpu.Source
        $process.StartInfo.Arguments = '--query-gpu=name,driver_version,temperature.gpu,utilization.gpu,memory.used,memory.total --format=csv,noheader,nounits'
        $process.StartInfo.UseShellExecute = $false
        $process.StartInfo.CreateNoWindow = $true
        $process.StartInfo.RedirectStandardOutput = $true
        $process.StartInfo.RedirectStandardError = $true
        $null = $process.Start()
        if ($process.WaitForExit(1500)) {
            if ($process.ExitCode -eq 0) {
                Write-Record 'gpu' @{ csv=$process.StandardOutput.ReadToEnd().Trim(); columns='name,driver,temperatureC,utilizationPercent,usedMiB,totalMiB' }
            } else { Write-Record 'gpu_unavailable' @{ exitCode=$process.ExitCode } }
        } else { $process.Kill(); Write-Record 'gpu_timeout' @{} }
    } catch { Write-Record 'gpu_unavailable' @{ errorType=$_.Exception.GetType().Name } }
    finally { $process.Dispose() }
}

try {
    Write-Record 'monitor_start' @{ unityPid=$UnityProcessId; durationSeconds=$DurationSeconds; transport='not assumed; USB and Air Link share runtime logs' }
    while ([DateTime]::UtcNow -lt $deadline -and $stream.Position -lt 32MB) {
        $now = [DateTime]::UtcNow
        if (!$stopDeadline -and (Test-Path -LiteralPath (Join-Path $OutputDirectory 'stop.request'))) {
            $stopDeadline = $now.AddSeconds(10)
            Write-Record 'stop_requested' @{ graceSeconds=10 }
        }
        if ($stopDeadline -and $now -ge $stopDeadline) { break }
        try { Poll-LinkLogs } catch { Write-Record 'log_read_unavailable' @{ errorType=$_.Exception.GetType().Name } }

        $processRows = @()
        foreach ($name in @('OVRServer_x64','OculusDash','OculusClient','LinkClient','Unity')) {
            $items = @(Get-Process -Name $name -ErrorAction SilentlyContinue)
            if ($name -eq 'Unity' -and $UnityProcessId -gt 0) { $items = @($items | Where-Object Id -eq $UnityProcessId) }
            $ids = (@($items | ForEach-Object Id | Sort-Object) -join ',')
            if ($previousPids.ContainsKey($name) -and $previousPids[$name] -ne $ids) {
                Write-Record 'process_changed' @{ name=$name; previous=$previousPids[$name]; current=$ids }
            }
            $previousPids[$name] = $ids
            foreach ($item in $items) {
                try { $processRows += @{ name=$name; pid=$item.Id; workingSetMiB=[Math]::Round($item.WorkingSet64/1MB,1); responding=$item.Responding } }
                finally { $item.Dispose() }
            }
        }
        $heartbeat = Get-Item -LiteralPath (Join-Path $OutputDirectory 'unity.jsonl') -ErrorAction SilentlyContinue
        $age = if ($heartbeat) { [Math]::Round(($now-$heartbeat.LastWriteTimeUtc).TotalSeconds,1) } else { $null }
        $state = if (!$heartbeat) { 'not_started' } elseif ($age -gt 10) { 'stale' } else { 'fresh' }
        if ($lastHeartbeatState -ne $state) {
            Write-Record 'unity_heartbeat_state' @{ state=$state; ageSeconds=$age }
            $lastHeartbeatState = $state
        }
        Write-Record 'host_sample' @{ processes=$processRows; unityHeartbeatAgeSeconds=$age }
        if ($now -ge $nextSlowSample) {
            Sample-Gpu
            try {
                $until = [DateTime]::Now
                $crashes = @(Get-WinEvent -FilterHashtable @{LogName='Application'; Id=1000; StartTime=$eventCursor; EndTime=$until} -MaxEvents 30 -ErrorAction Stop)
                foreach ($crash in $crashes) {
                    [xml]$xml = $crash.ToXml()
                    $fields = @{}
                    foreach ($field in $xml.Event.EventData.Data) { $fields[[string]$field.Name] = [string]$field.'#text' }
                    if ($fields.AppName -match '^(Oculus.*|OVRServer.*|Unity|LinkClient)\.exe$') {
                        Write-Record 'windows_application_crash' @{ eventUtc=$crash.TimeCreated.ToUniversalTime().ToString('o'); app=$fields.AppName; module=$fields.ModuleName; exceptionCode=$fields.ExceptionCode }
                    }
                }
                $eventCursor = $until
            } catch {
                if ($_.FullyQualifiedErrorId -notmatch 'NoMatchingEventsFound') {
                    Write-Record 'windows_events_unavailable' @{ errorType=$_.Exception.GetType().Name }
                }
                $eventCursor = [DateTime]::Now
            }
            $nextSlowSample = $now.AddSeconds(10)
        }
        Start-Sleep -Seconds 2
    }
    Write-Record 'monitor_stop' @{ reason=$(if ($stopDeadline) {'requested'} elseif ($stream.Position -ge 32MB) {'size_limit'} else {'time_limit'}) }
} catch {
    Write-Record 'monitor_error' @{ errorType=$_.Exception.GetType().Name }
} finally {
    foreach ($source in $sources.Values) { $source.reader.Dispose() }
    $writer.Dispose()
}
