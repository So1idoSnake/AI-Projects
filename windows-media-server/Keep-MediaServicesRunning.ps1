# Originated at BurgessServer.
[CmdletBinding(DefaultParameterSetName = 'Watch')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Install')]
    [switch]$InstallTask,
    [Parameter(ParameterSetName = 'Install')]
    [ValidateSet('Plex Media Server', 'Prowlarr', 'Sonarr', 'Radarr', 'Radarr Small Movies', 'qBittorrent', 'NZBGet')]
    [string[]]$HoldApps,
    [Parameter(ParameterSetName = 'Watch')]
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'
$taskName = 'Windows Media Server Watchdog'
$watchdogDirectory = Join-Path $env:APPDATA 'WindowsMediaServer\Watchdog'
$holdFile = Join-Path $watchdogDirectory 'held-apps.txt'

if ($InstallTask) {
    $installedScript = Join-Path $watchdogDirectory 'Keep-MediaServicesRunning.ps1'
    [void][IO.Directory]::CreateDirectory($watchdogDirectory)
    if ($PSCommandPath -ne $installedScript) {
        Copy-Item -LiteralPath $PSCommandPath -Destination $installedScript
    }
    if ($PSBoundParameters.ContainsKey('HoldApps')) {
        Set-Content -LiteralPath $holdFile -Value $HoldApps -Encoding UTF8
    }

    $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    $powershell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $arguments = '-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File "' + $installedScript + '"'
    $action = New-ScheduledTaskAction -Execute $powershell -Argument $arguments -WorkingDirectory $watchdogDirectory
    $atLogon = New-ScheduledTaskTrigger -AtLogOn -User $user
    $atLogon.Delay = 'PT45S'
    $repeating = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 1)
    $settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Seconds 45) `
        -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $atLogon, $repeating -Principal $principal `
        -Settings $settings -Description 'Restarts stopped media applications in their normal Windows user session.' -Force | Out-Null
    Start-ScheduledTask -TaskName $taskName
    Write-Output "Registered and started $taskName."
    return
}

function Write-WatchdogEvent([string]$Message) {
    if (!$CheckOnly) {
        [void][IO.Directory]::CreateDirectory($watchdogDirectory)
        $file = Join-Path $watchdogDirectory 'watchdog.log'
        if ((Test-Path -LiteralPath $file) -and (Get-Item -LiteralPath $file).Length -ge 256KB) {
            Move-Item -LiteralPath $file -Destination ($file + '.previous') -Force
        }
        Add-Content -LiteralPath $file -Value ('{0:o} {1}' -f [DateTimeOffset]::Now, $Message) -Encoding UTF8
    }
    Write-Output $Message
}

function Test-TorrentVpn {
    $mullvad = Join-Path $env:ProgramFiles 'Mullvad VPN\resources\mullvad.exe'
    if (!(Test-Path -LiteralPath $mullvad -PathType Leaf)) { return $false }
    $status = & $mullvad status 2>$null | Select-Object -First 1
    if ($LASTEXITCODE -ne 0 -or $status -notmatch '^Connected\b') { return $false }

    $profile = Join-Path $env:APPDATA 'qBittorrent\qBittorrent.ini'
    if (!(Test-Path -LiteralPath $profile -PathType Leaf)) { return $false }
    $adapters = @(Get-NetAdapter -Name 'Mullvad' -ErrorAction SilentlyContinue | Where-Object Status -eq 'Up')
    if ($adapters.Count -ne 1 -or !$adapters[0].InterfaceName) { return $false }
    $lines = Get-Content -LiteralPath $profile
    return ('Session\InterfaceName=Mullvad' -in $lines -and ('Session\Interface=' + $adapters[0].InterfaceName) -in $lines)
}

function Test-PlexIdentity {
    param([string]$Uri = 'http://127.0.0.1:32400/identity', [int]$TimeoutMilliseconds = 5000)
    $client = $null
    $handler = $null
    $response = $null
    $reader = $null
    $textReader = $null
    try {
        Add-Type -AssemblyName System.Net.Http
        $handler = New-Object Net.Http.HttpClientHandler
        $handler.UseProxy = $false
        $handler.AllowAutoRedirect = $false
        $client = New-Object Net.Http.HttpClient($handler)
        $client.Timeout = [TimeSpan]::FromMilliseconds($TimeoutMilliseconds)
        $client.MaxResponseContentBufferSize = 64KB
        # Default ResponseContentRead applies the timeout to headers AND the complete body.
        $response = $client.GetAsync($Uri).GetAwaiter().GetResult()
        if ([int]$response.StatusCode -ne 200) { throw 'Identity did not return HTTP 200.' }
        $settings = New-Object Xml.XmlReaderSettings
        $settings.DtdProcessing = [Xml.DtdProcessing]::Prohibit
        $settings.XmlResolver = $null
        $settings.MaxCharactersInDocument = 64KB
        $textReader = New-Object IO.StringReader($response.Content.ReadAsStringAsync().GetAwaiter().GetResult())
        $reader = [Xml.XmlReader]::Create($textReader, $settings)
        $document = New-Object Xml.XmlDocument
        $document.XmlResolver = $null
        $document.Load($reader)
        if ($document.DocumentElement.Name -ne 'MediaContainer' -or
            !$document.DocumentElement.GetAttribute('machineIdentifier') -or
            !$document.DocumentElement.GetAttribute('version')) {
            throw 'Identity returned an unexpected XML document.'
        }
        return [pscustomobject]@{ Healthy = $true; Reason = 'HTTP 200 and valid Plex identity XML' }
    } catch {
        return [pscustomobject]@{ Healthy = $false; Reason = $_.Exception.Message }
    } finally {
        if ($reader) { $reader.Dispose() }
        if ($textReader) { $textReader.Dispose() }
        if ($response) { $response.Dispose() }
        if ($client) { $client.Dispose() }
        if ($handler) { $handler.Dispose() }
    }
}

function Get-PlexRecoveryDecision {
    param([hashtable]$State, [bool]$Healthy, [int]$ProcessId,
        [DateTimeOffset]$StartedAt, [DateTimeOffset]$Now = [DateTimeOffset]::UtcNow)
    if (!$State) { $State = @{} }
    $next = @{
        ProcessId = $ProcessId; ProcessStartedUtc = $StartedAt.ToUniversalTime().ToString('o')
        ConsecutiveFailures = 0; LastFailureUtc = $null; LastRestartUtc = $State.LastRestartUtc
    }
    $action = 'Healthy'
    if (!$Healthy) {
        if (($Now - $StartedAt).TotalSeconds -lt 120) {
            $action = 'StartupGrace'
        } else {
            $previousFailure = [DateTimeOffset]::MinValue
            $recentFailure = [DateTimeOffset]::TryParse([string]$State.LastFailureUtc, [ref]$previousFailure) -and
                ($Now - $previousFailure).TotalSeconds -ge 0 -and ($Now - $previousFailure).TotalSeconds -le 180
            if ($State.ProcessId -eq $ProcessId -and $State.ProcessStartedUtc -eq $next.ProcessStartedUtc -and $recentFailure) {
                $next.ConsecutiveFailures = [Math]::Min(2, [int]$State.ConsecutiveFailures + 1)
            } else { $next.ConsecutiveFailures = 1 }
            $next.LastFailureUtc = $Now.ToUniversalTime().ToString('o')
            $action = 'Retry'
            if ($next.ConsecutiveFailures -ge 2) {
                $lastRestart = [DateTimeOffset]::MinValue
                if ([DateTimeOffset]::TryParse([string]$State.LastRestartUtc, [ref]$lastRestart) -and
                    ($Now - $lastRestart).TotalSeconds -lt 600) {
                    $action = 'Cooldown'
                } else {
                    $action = 'Restart'
                    # Persist before touching the process, including when a restart attempt fails.
                    $next.LastRestartUtc = $Now.ToUniversalTime().ToString('o')
                    $next.ConsecutiveFailures = 0
                    $next.LastFailureUtc = $null
                }
            }
        }
    }
    return [pscustomobject]@{ Action = $action; State = $next }
}

function Save-PlexHangDiagnostics {
    param([int]$ProcessId, [string]$Reason, [hashtable]$HealthState)
    # Local-only, bounded snapshot: replace the previous incident rather than accumulating raw logs.
    $directory = Join-Path $watchdogDirectory 'plex-last-hang'
    [void][IO.Directory]::CreateDirectory($directory)
    $process = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    [ordered]@{
        CapturedUtc = [DateTimeOffset]::UtcNow.ToString('o'); Reason = $Reason
        Process = $process | Select-Object Id,ProcessName,StartTime,CPU,Handles,WorkingSet64
        HealthState = $HealthState
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $directory 'process.json') -Encoding UTF8
    $logDirectory = Join-Path $env:LOCALAPPDATA 'Plex Media Server\Logs'
    foreach ($logName in @('Plex Media Server.log', 'Plex Media Server.1.log')) {
        $logPath = Join-Path $logDirectory $logName
        if (Test-Path -LiteralPath $logPath) {
            Get-Content -LiteralPath $logPath -Tail 300 |
                Set-Content -LiteralPath (Join-Path $directory ($logName + '.tail.txt')) -Encoding UTF8
        }
    }
}

$apps = @(
    @{ Name = 'Plex Media Server'; Shortcut = 'Plex Media Server.lnk'; Port = 32400 },
    @{ Name = 'Prowlarr'; Shortcut = 'Windows Media Server - Prowlarr.lnk'; Port = 9696 },
    @{ Name = 'Sonarr'; Shortcut = 'Windows Media Server - Sonarr.lnk'; Port = 8989 },
    @{ Name = 'Radarr'; Shortcut = 'Windows Media Server - Radarr.lnk'; Port = 7878 },
    @{ Name = 'Radarr Small Movies'; Shortcut = 'Windows Media Server - Radarr Small Movies.lnk'; Port = 7879 },
    @{ Name = 'NZBGet'; Shortcut = 'Windows Media Server - NZBGet.lnk'; Port = 6789 },
    @{ Name = 'qBittorrent'; Shortcut = 'Windows Media Server - qBittorrent.lnk'; Port = 8080 }
)

$startupDirectory = [Environment]::GetFolderPath('Startup')
$shell = New-Object -ComObject WScript.Shell
$sessionId = (Get-Process -Id $PID).SessionId
$processes = @(Get-CimInstance Win32_Process -Filter "SessionId = $sessionId")
$listeners = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
$problems = $false
$heldApps = if (Test-Path -LiteralPath $holdFile) { Get-Content -LiteralPath $holdFile }

foreach ($app in $apps) {
    $name = $app.Name
    if ($name -in $heldApps) {
        if ($CheckOnly) { Write-Output "$name is on hold." }
        continue
    }
    try {
        $path = Join-Path $startupDirectory $app.Shortcut
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw 'The Startup shortcut is missing.' }
        $shortcut = $shell.CreateShortcut($path)
        if (!(Test-Path -LiteralPath $shortcut.TargetPath -PathType Leaf)) { throw 'The Startup shortcut target is missing.' }

        $expectedArguments = $shortcut.Arguments
        $running = $processes | Where-Object {
            $_.ExecutablePath -eq $shortcut.TargetPath -and (!$expectedArguments -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($expectedArguments, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        } | Select-Object -First 1
        # The home LAN port proxy shares the media app ports. Only the app listener counts here.
        $listener = $listeners | Where-Object {
            $_.Port -eq $app.Port -and ($name -eq 'Plex Media Server' -or [Net.IPAddress]::IsLoopback($_.Address))
        } | Select-Object -First 1

        if ($name -eq 'Plex Media Server' -and $running) {
            $statePath = Join-Path $watchdogDirectory 'plex-health.json'
            $state = @{}
            if (Test-Path -LiteralPath $statePath) {
                try {
                    $saved = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
                    foreach ($property in $saved.PSObject.Properties) { $state[$property.Name] = $property.Value }
                } catch { Write-WatchdogEvent 'Plex health state could not be read; starting a fresh failure count.' }
            }
            $startedAt = [DateTimeOffset]$running.CreationDate
            $health = Test-PlexIdentity
            $decision = Get-PlexRecoveryDecision -State $state -Healthy $health.Healthy -ProcessId $running.ProcessId -StartedAt $startedAt
            if (!$CheckOnly) {
                [void][IO.Directory]::CreateDirectory($watchdogDirectory)
                $temporaryState = $statePath + '.tmp'
                $decision.State | ConvertTo-Json | Set-Content -LiteralPath $temporaryState -Encoding UTF8
                Move-Item -LiteralPath $temporaryState -Destination $statePath -Force
            }
            if ($decision.Action -eq 'Healthy') {
                if ($state.ConsecutiveFailures -gt 0) { Write-WatchdogEvent 'Plex identity recovered; cleared the failure count.' }
                if ($CheckOnly) { Write-Output 'Plex Media Server responds to /identity (HTTP 200, valid XML).' }
                continue
            }
            if ($CheckOnly) {
                Write-Output "Plex identity failed; decision would be $($decision.Action). $($health.Reason)"
                $problems = $true
                continue
            }
            Write-WatchdogEvent "Plex identity failed; decision: $($decision.Action). $($health.Reason)"
            if ($decision.Action -ne 'Restart') { $problems = $true; continue }
            try { Save-PlexHangDiagnostics -ProcessId $running.ProcessId -Reason $health.Reason -HealthState $decision.State }
            catch { Write-WatchdogEvent "Plex diagnostic snapshot failed. $($_.Exception.Message)" }
            $plexProcess = Get-Process -Id $running.ProcessId -ErrorAction Stop
            if ($plexProcess.Path -ne $shortcut.TargetPath -or
                [Math]::Abs(($plexProcess.StartTime.ToUniversalTime() - $startedAt.UtcDateTime).TotalMilliseconds) -gt 1) {
                throw 'Plex process changed during the health check; leaving it for the next run.'
            }
            if ($plexProcess.CloseMainWindow()) { [void]$plexProcess.WaitForExit(3000) }
            if (!$plexProcess.HasExited) {
                Stop-Process -Id $plexProcess.Id -Force
                [void]$plexProcess.WaitForExit(3000)
            }
            if (!$plexProcess.HasExited) { throw 'Plex did not stop; no duplicate process will be launched.' }
            Invoke-Item -LiteralPath $path
            Write-WatchdogEvent 'Restarted Plex after two failed identity checks; ten-minute restart cooldown started.'
            $recovered = $false
            for ($attempt = 0; $attempt -lt 3; $attempt++) {
                Start-Sleep -Seconds 1
                $recovery = Test-PlexIdentity
                if ($recovery.Healthy) { $recovered = $true; break }
            }
            if ($recovered) { Write-WatchdogEvent 'Plex identity responds after restart.' }
            else { Write-WatchdogEvent 'Plex is not responding yet after restart; the next scheduled run will check again.'; $problems = $true }
            continue
        }
        if ($running -and $listener) {
            if ($CheckOnly) { Write-Output "$name is running on port $($app.Port)." }
            continue
        }
        if ($running) { throw "The process is running, but port $($app.Port) is unavailable." }
        if ($listener) { throw "Port $($app.Port) is already in use." }
        if ($name -eq 'qBittorrent' -and !(Test-TorrentVpn)) {
            throw 'Waiting for a connected Mullvad tunnel and the matching qBittorrent interface setting.'
        }
        if ($CheckOnly) {
            Write-Output "$name is stopped and can be restarted."
            $problems = $true
            continue
        }

        Invoke-Item -LiteralPath $path
        Write-WatchdogEvent "Requested restart for $name."
    } catch {
        Write-WatchdogEvent "$name needs attention. $($_.Exception.Message)"
        $problems = $true
    }
}

if ($problems) { exit 1 }
