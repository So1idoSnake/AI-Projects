# Originated at BurgessServer. Clears only verified stale, partially imported NZBGet season packs.
# Requires Windows PowerShell 5.1 or later. Default mode reports; -Apply enables ignore actions.
[CmdletBinding()]
param(
    [switch]$Apply,
    [switch]$InstallTask,
    [string]$DataRoot = (Join-Path $env:LOCALAPPDATA 'WindowsMediaServer\Data'),
    [string]$DownloadRoot = 'E:\MediaServer\Downloads\Usenet\complete\tv',
    [string]$LibraryRoot = 'E:\MediaServer\Library\TV',
    [string]$StateDirectory = (Join-Path $env:APPDATA 'WindowsMediaServer\SonarrImportWatchdog'),
    [ValidateRange(60, 10080)][int]$MinimumAgeMinutes = 60
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$taskName = 'Sonarr Import Watchdog'
$modulePath = Join-Path $PSScriptRoot 'SonarrImportWatchdog.psm1'
Import-Module $modulePath -Force

if ($InstallTask) {
    [void][IO.Directory]::CreateDirectory($StateDirectory)
    $installedScript = Join-Path $StateDirectory 'Watch-SonarrImports.ps1'
    foreach ($name in @('Watch-SonarrImports.ps1', 'SonarrImportWatchdog.psm1')) {
        $source = Join-Path $PSScriptRoot $name
        $destination = Join-Path $StateDirectory $name
        if ([IO.Path]::GetFullPath($source) -ne [IO.Path]::GetFullPath($destination)) {
            Copy-Item -LiteralPath $source -Destination $destination -Force
        }
    }
    $arguments = '-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File "' + $installedScript + '" -Apply'
    foreach ($entry in @(@('DataRoot', $DataRoot), @('DownloadRoot', $DownloadRoot), @('LibraryRoot', $LibraryRoot), @('StateDirectory', $StateDirectory))) {
        if ($entry[1].Contains('"')) { throw 'Paths containing quotation marks are unsupported.' }
        $arguments += ' -' + $entry[0] + ' "' + $entry[1] + '"'
    }
    $arguments += ' -MinimumAgeMinutes ' + $MinimumAgeMinutes
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    $powershell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $action = New-ScheduledTaskAction -Execute $powershell -Argument $arguments -WorkingDirectory $StateDirectory
    $hourly = New-ScheduledTaskTrigger -Once -At (Get-Date).AddHours(1) -RepetitionInterval (New-TimeSpan -Hours 1)
    $logon = New-ScheduledTaskTrigger -AtLogOn -User $user
    $logon.Delay = 'PT2M'
    $settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 10) -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $hourly, $logon -Principal $principal -Settings $settings -Description 'Ignore verified, empty-source, partially imported NZBGet season packs after two observations at least an hour apart. Preserves media and missing-episode monitoring.' -Force | Out-Null
    Start-ScheduledTask -TaskName $taskName
    Write-Output "Installed and started $taskName. Run on demand with: Start-ScheduledTask -TaskName '$taskName'"
    return
}

[void][IO.Directory]::CreateDirectory($StateDirectory)
$lock = $null
try { $lock = [IO.File]::Open((Join-Path $StateDirectory 'watchdog.lock'), 'OpenOrCreate', 'ReadWrite', 'None') }
catch [IO.IOException] { Write-Output 'Another watchdog run is active; skipped.'; return }
$script:phase = 'initialization'
$script:sonarrBase = ''
$script:sonarrHeaders = @{}
$script:nzbUri = ''
$script:nzbHeaders = @{}

function Write-WatchdogLog {
    param([string]$Outcome, [string]$Message, [string]$DownloadId = '')
    $record = [pscustomobject]@{ TimeUtc = [DateTimeOffset]::UtcNow.ToString('o'); Outcome = $Outcome; DownloadId = $DownloadId; Message = $Message }
    $line = $record | ConvertTo-Json -Compress
    $logPath = Join-Path $StateDirectory 'watchdog.jsonl'
    if ((Test-Path -LiteralPath $logPath) -and (Get-Item -LiteralPath $logPath).Length -ge 2MB) {
        Move-Item -LiteralPath $logPath -Destination ($logPath + '.previous') -Force
    }
    Add-Content -LiteralPath $logPath -Value $line -Encoding UTF8
    Write-Output $line
}

function Invoke-SonarrApi {
    param([string]$Path, [string]$Method = 'Get')
    # Invoke-RestMethod can emit a JSON array as one pipeline object (notably in 5.1).
    # Returning a captured value explicitly enumerates collection endpoints once.
    $response = Invoke-RestMethod -Uri ($script:sonarrBase + '/api/v3/' + $Path) -Method $Method -Headers $script:sonarrHeaders -TimeoutSec 20
    return $response
}

function Get-SonarrPages {
    param([string]$Path)
    $all = @()
    for ($page = 1; $page -le 100; $page++) {
        $result = Invoke-SonarrApi ($Path + '&page=' + $page + '&pageSize=250')
        $all += @($result.records)
        if ($all.Count -ge $result.totalRecords) { return $all }
        if (@($result.records).Count -eq 0) { throw 'Incomplete API pagination.' }
    }
    throw 'API pagination limit reached; review manually.'
}

function Invoke-NzbRead {
    param([ValidateSet('history', 'listgroups')][string]$Method)
    $rpcParams = @()
    if ($Method -eq 'history') { $rpcParams = @($false) }
    $body = @{method = $Method; params = $rpcParams; id = 1} | ConvertTo-Json -Compress
    $response = Invoke-RestMethod -Uri $script:nzbUri -Method Post -Headers $script:nzbHeaders -ContentType 'application/json' -Body $body -TimeoutSec 20
    if ($response.PSObject.Properties['error'] -and $response.error) { throw 'NZBGet read request failed.' }
    return @($response.result)
}

function Get-CandidateSnapshot {
    param([string]$DownloadId)
    $queue = @(Get-SonarrPages 'queue?includeUnknownSeriesItems=true')
    $rows = @($queue | Where-Object { $_.downloadId -eq $DownloadId })
    if (!$rows.Count) { return $null }
    $seriesIds = @($rows.seriesId | Sort-Object -Unique)
    if ($seriesIds.Count -ne 1 -or $seriesIds[0] -le 0) { throw 'Ambiguous queued series.' }
    return [pscustomobject]@{
        QueueRows = $rows
        History = @(Get-SonarrPages ('history?sortKey=date&sortDirection=descending&downloadId=' + [Uri]::EscapeDataString($DownloadId)))
        Series = Invoke-SonarrApi ('series/' + $seriesIds[0])
        Episodes = @(Invoke-SonarrApi ('episode?seriesId=' + $seriesIds[0]))
        EpisodeFiles = @(Invoke-SonarrApi ('episodefile?seriesId=' + $seriesIds[0]))
        NzbHistory = @(Invoke-NzbRead 'history')
        NzbQueue = @(Invoke-NzbRead 'listgroups')
    }
}

try {
    $script:phase = 'reading local configuration'
    $sonarrConfig = [xml](Get-Content -LiteralPath (Join-Path $DataRoot 'Sonarr\config.xml') -Raw)
    $scheme = 'http'; $port = $sonarrConfig.Config.Port
    if ($sonarrConfig.Config.EnableSsl -eq 'True') { $scheme = 'https'; $port = $sonarrConfig.Config.SslPort }
    $script:sonarrBase = $scheme + '://127.0.0.1:' + $port + $sonarrConfig.Config.UrlBase
    $script:sonarrHeaders = @{ 'X-Api-Key' = [string]$sonarrConfig.Config.ApiKey }
    $nzbConfig = @{}
    Get-Content -LiteralPath (Join-Path $DataRoot 'NZBGet\nzbget.conf') | ForEach-Object {
        if ($_ -match '^([^#=]+)=(.*)$') { $nzbConfig[$matches[1].Trim()] = $matches[2] }
    }
    $script:nzbUri = 'http://127.0.0.1:' + $nzbConfig['ControlPort'] + '/jsonrpc'
    $auth = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($nzbConfig['ControlUsername'] + ':' + $nzbConfig['ControlPassword'])))
    $script:nzbHeaders = @{Authorization = 'Basic ' + $auth}
    $status = Invoke-SonarrApi 'system/status'
    if ($status.version -notlike '4.*') { throw 'Only the reviewed Sonarr v4 API is supported.' }
    $statePath = Join-Path $StateDirectory 'observations.json'
    $previous = @{}
    if (Test-Path -LiteralPath $statePath) {
        $saved = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        foreach ($property in $saved.PSObject.Properties) { $previous[$property.Name] = $property.Value }
    }
    $next = @{}
    $script:phase = 'reading download queue'
    $queue = @(Get-SonarrPages 'queue?includeUnknownSeriesItems=true')
    $ids = @($queue | Where-Object { $_.status -eq 'completed' -and $_.trackedDownloadStatus -eq 'warning' -and $_.protocol -eq 'usenet' } | Select-Object -ExpandProperty downloadId -Unique)
    foreach ($id in $ids) {
        try {
            $script:phase = 'verifying completed download'
            $snapshot = Get-CandidateSnapshot $id
            if (!$snapshot) { continue }
            $candidate = Get-SonarrImportCandidate $snapshot $DownloadRoot $LibraryRoot
            if (!$candidate.Eligible) { Write-WatchdogLog 'review' $candidate.Reason $id; continue }
            $observation = Get-SonarrObservation $candidate $previous[$id] ([DateTimeOffset]::UtcNow) $MinimumAgeMinutes
            $next[$id] = $observation
            if (!$observation.Ready) { Write-WatchdogLog 'waiting' 'Verified candidate; waiting for a matching observation at least an hour later.' $id; continue }
            if (!$Apply) { Write-WatchdogLog 'would-ignore' 'Verified stale partial season pack; report-only mode.' $id; continue }
            # Re-read API and disk state immediately before a single ignore request.
            $script:phase = 'rechecking candidate before ignore'
            $fresh = Get-CandidateSnapshot $id
            if (!$fresh) { continue }
            $recheck = Get-SonarrImportCandidate $fresh $DownloadRoot $LibraryRoot
            if (!$recheck.Eligible -or $recheck.Fingerprint -ne $candidate.Fingerprint) {
                $next.Remove($id)
                Write-WatchdogLog 'review' 'Candidate changed during verification; no action taken.' $id
                continue
            }
            $script:phase = 'ignoring verified download'
            $queueId = [int]$fresh.QueueRows[0].id
            Invoke-SonarrApi ('queue/' + $queueId + '?removeFromClient=false&blocklist=false&skipRedownload=true&changeCategory=false') 'Delete' | Out-Null
            $script:phase = 'checking ignore result'
            $remaining = @(Get-SonarrPages 'queue?includeUnknownSeriesItems=true' | Where-Object { $_.downloadId -eq $id })
            foreach ($file in $candidate.ImportedFiles) {
                $disk = Get-Item -LiteralPath $file.Path -ErrorAction Stop
                if ($disk.Length -ne $file.Size -or $disk.LastWriteTimeUtc.ToString('o') -ne $file.WriteTime) { throw 'Library verification changed after ignore.' }
            }
            if ($remaining.Count) { throw 'Download still appears in queue after ignore.' }
            $next.Remove($id)
            Write-WatchdogLog 'ignored' ('Cleared one download; preserved {0} imported files; {1} expected episodes still missing.' -f $candidate.ImportedFiles.Count, $candidate.MissingEpisodeIds.Count) $id
        } catch {
            # Sanitized diagnostic: raw HTTP errors can contain API keys or response bodies.
            Write-WatchdogLog 'error' ($script:phase + ' failed (' + $_.Exception.GetType().Name + '); no further action for this item.') $id
            $next.Remove($id)
            $script:hadError = $true
        }
    }
    $script:phase = 'saving observations'
    $temporary = Join-Path $StateDirectory 'observations.json.tmp'
    $next | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $temporary -Encoding UTF8
    Move-Item -LiteralPath $temporary -Destination $statePath -Force
    Write-WatchdogLog 'complete' ('Run finished; apply={0}; completed Usenet warnings inspected={1}.' -f [bool]$Apply, $ids.Count)
    if (Get-Variable -Name hadError -Scope Script -ErrorAction SilentlyContinue) { exit 1 }
} catch {
    Write-WatchdogLog 'error' ($script:phase + ' failed (' + $_.Exception.GetType().Name + '); stopped without further changes.')
    exit 1
} finally {
    if ($lock) { $lock.Dispose() }
}
