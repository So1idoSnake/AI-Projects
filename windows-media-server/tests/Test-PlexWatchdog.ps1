# Originated at BurgessServer.
# Tests use disposable loopback servers and in-memory state; never stop or launch media apps.
$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path $PSScriptRoot -Parent) 'Keep-MediaServicesRunning.ps1'
$tokens = $null
$parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($source, [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors | Out-String) }
foreach ($functionName in @('Test-PlexIdentity', 'Get-PlexRecoveryDecision', 'Write-WatchdogEvent')) {
    $definition = $ast.Find({ param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $functionName
    }, $false)
    if (!$definition) { throw "Missing function $functionName" }
    . ([scriptblock]::Create($definition.Extent.Text))
}

function Assert-Equal($Actual, $Expected, [string]$Label) {
    if ($Actual -ne $Expected) { throw "$Label`: expected [$Expected], got [$Actual]" }
    Write-Output "PASS: $Label"
}

if (!('PlexIdentityFixture' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
public sealed class PlexIdentityFixture : IDisposable {
    private readonly TcpListener listener;
    private readonly Thread worker;
    private readonly ManualResetEvent release = new ManualResetEvent(false);
    public int Port { get; private set; }
    public PlexIdentityFixture(int status, string body, bool hang) {
        listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        worker = new Thread(() => {
            try {
                using (TcpClient client = listener.AcceptTcpClient()) {
                    NetworkStream stream = client.GetStream();
                    byte[] request = new byte[4096];
                    stream.ReadTimeout = 3000;
                    stream.Read(request, 0, request.Length);
                    if (hang) { release.WaitOne(3000); return; }
                    byte[] payload = Encoding.UTF8.GetBytes(body);
                    string headers = "HTTP/1.1 " + status + " Fixture\r\nContent-Type: application/xml\r\n" +
                        "Location: http://127.0.0.1:1/\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n\r\n";
                    byte[] prefix = Encoding.ASCII.GetBytes(headers);
                    stream.Write(prefix, 0, prefix.Length);
                    if (body == "stall-after-headers") { release.WaitOne(3000); return; }
                    stream.Write(payload, 0, payload.Length);
                }
            } catch (SocketException) { } catch (System.IO.IOException) { }
        });
        worker.IsBackground = true;
        worker.Start();
    }
    public void Dispose() { release.Set(); listener.Stop(); worker.Join(3500); release.Dispose(); }
}
'@
}
$validXml = '<MediaContainer machineIdentifier="fixture" version="1.0" />'
foreach ($case in @(
    @{ Name = 'valid identity'; Status = 200; Body = $validXml; Hang = $false; Expected = $true },
    @{ Name = 'HTTP error'; Status = 503; Body = $validXml; Hang = $false; Expected = $false },
    @{ Name = 'redirect rejected'; Status = 302; Body = $validXml; Hang = $false; Expected = $false },
    @{ Name = 'unrelated XML rejected'; Status = 200; Body = '<html />'; Hang = $false; Expected = $false },
    @{ Name = 'malformed XML rejected'; Status = 200; Body = '<'; Hang = $false; Expected = $false },
    @{ Name = 'external XML entities rejected'; Status = 200; Body = '<!DOCTYPE x [<!ENTITY x SYSTEM "file:///missing">]><MediaContainer>&x;</MediaContainer>'; Hang = $false; Expected = $false },
    @{ Name = 'listening port that never responds'; Status = 200; Body = ''; Hang = $true; Expected = $false },
    @{ Name = 'response body that never completes'; Status = 200; Body = 'stall-after-headers'; Hang = $false; Expected = $false }
)) {
    $fixture = New-Object PlexIdentityFixture($case.Status, $case.Body, $case.Hang)
    try {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $result = Test-PlexIdentity -Uri "http://127.0.0.1:$($fixture.Port)/identity" -TimeoutMilliseconds 500
        Assert-Equal $result.Healthy $case.Expected $case.Name
        if ($case.Hang -and $timer.Elapsed.TotalSeconds -gt 2) { throw 'Hung endpoint did not time out promptly.' }
    } finally { $fixture.Dispose() }
}

$now = [DateTimeOffset]::UtcNow
$started = $now.AddHours(-1)
$first = Get-PlexRecoveryDecision -Healthy $false -ProcessId 123 -StartedAt $started -Now $now
Assert-Equal $first.Action 'Retry' 'one failure never restarts Plex'
$second = Get-PlexRecoveryDecision -State $first.State -Healthy $false -ProcessId 123 -StartedAt $started -Now $now.AddMinutes(1)
Assert-Equal $second.Action 'Restart' 'two consecutive failures trigger recovery'
Assert-Equal $second.State.LastRestartUtc $now.AddMinutes(1).ToString('o') 'cooldown recorded before restart'
$healthy = Get-PlexRecoveryDecision -State $first.State -Healthy $true -ProcessId 123 -StartedAt $started -Now $now.AddMinutes(1)
Assert-Equal $healthy.State.ConsecutiveFailures 0 'successful response clears failure history'
$afterSuccess = Get-PlexRecoveryDecision -State $healthy.State -Healthy $false -ProcessId 123 -StartedAt $started -Now $now.AddMinutes(2)
Assert-Equal $afterSuccess.Action 'Retry' 'failure after success starts a new count'
$young = Get-PlexRecoveryDecision -State $first.State -Healthy $false -ProcessId 124 -StartedAt $now.AddSeconds(-30) -Now $now
Assert-Equal $young.Action 'StartupGrace' 'two-minute startup grace prevents premature restart'
$stale = Get-PlexRecoveryDecision -State $first.State -Healthy $false -ProcessId 123 -StartedAt $started -Now $now.AddMinutes(4)
Assert-Equal $stale.Action 'Retry' 'stale failure is not consecutive'
$changed = Get-PlexRecoveryDecision -State $first.State -Healthy $false -ProcessId 124 -StartedAt $started -Now $now.AddMinutes(1)
Assert-Equal $changed.Action 'Retry' 'new process does not inherit failure count'
$reused = Get-PlexRecoveryDecision -State $first.State -Healthy $false -ProcessId 123 -StartedAt $started.AddMinutes(1) -Now $now.AddMinutes(1)
Assert-Equal $reused.Action 'Retry' 'reused PID does not inherit failure count'
$coolFirst = Get-PlexRecoveryDecision -State $second.State -Healthy $false -ProcessId 124 -StartedAt $now.AddMinutes(1) -Now $now.AddMinutes(4)
$coolSecond = Get-PlexRecoveryDecision -State $coolFirst.State -Healthy $false -ProcessId 124 -StartedAt $now.AddMinutes(1) -Now $now.AddMinutes(5)
Assert-Equal $coolSecond.Action 'Cooldown' 'cooldown survives a changed process ID'
$retryLater = Get-PlexRecoveryDecision -State $coolSecond.State -Healthy $false -ProcessId 124 -StartedAt $now.AddMinutes(1) -Now $now.AddMinutes(11)
$restartLater = Get-PlexRecoveryDecision -State $retryLater.State -Healthy $false -ProcessId 124 -StartedAt $now.AddMinutes(1) -Now $now.AddMinutes(12)
Assert-Equal $restartLater.Action 'Restart' 'recovery is allowed again after cooldown'

# Execute the real application loop with fake process/shortcut operations. All state is temporary.
$applicationLoop = $ast.Find({ param($node)
    $node -is [Management.Automation.Language.ForEachStatementAst] -and $node.Variable.VariablePath.UserPath -eq 'app'
}, $false).Extent.Text
function Test-RecoveryScenario([string]$Scenario) {
    $temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    $watchdogDirectory = Join-Path $temporaryRoot ('plex-watchdog-tests-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($watchdogDirectory)
    try {
        $startupDirectory = $watchdogDirectory
        $target = Join-Path $watchdogDirectory 'fakePlex.exe'
        [IO.File]::WriteAllText($target, '')
        [IO.File]::WriteAllText((Join-Path $startupDirectory 'Plex Media Server.lnk'), '')
        $startedAt = [DateTimeOffset]::UtcNow.AddHours(-1)
        $running = [pscustomobject]@{ ProcessId = 123; CreationDate = $startedAt.UtcDateTime; ExecutablePath = $target }
        $processes = @($running)
        $listeners = @()
        $apps = @(@{ Name = 'Plex Media Server'; Shortcut = 'Plex Media Server.lnk'; Port = 32400 })
        $heldApps = if ($Scenario -eq 'Held') { @('Plex Media Server') } else { @() }
        $CheckOnly = $Scenario -eq 'CheckOnly'
        $problems = $false
        $context = @{ Stops = 0; Launches = 0; Snapshot = $false; Probes = 0 }
        $fakeProcess = [pscustomobject]@{ Id = 123; Path = $target; StartTime = $startedAt.LocalDateTime; HasExited = $false }
        if ($Scenario -eq 'ChangedProcess') { $fakeProcess.StartTime = $startedAt.AddMinutes(1).LocalDateTime }
        $fakeProcess | Add-Member ScriptMethod CloseMainWindow { return $false }
        $fakeProcess | Add-Member ScriptMethod WaitForExit { param($timeout) return $this.HasExited }
        $shell = [pscustomobject]@{ Target = $target }
        $shell | Add-Member ScriptMethod CreateShortcut { param($path)
            return [pscustomobject]@{ TargetPath = $this.Target; Arguments = '' }
        }
        $statePath = Join-Path $watchdogDirectory 'plex-health.json'
        $prior = Get-PlexRecoveryDecision -Healthy $false -ProcessId 123 -StartedAt $startedAt -Now ([DateTimeOffset]::UtcNow.AddMinutes(-1))
        $prior.State | ConvertTo-Json | Set-Content -LiteralPath $statePath -Encoding UTF8
        $before = [IO.File]::ReadAllText($statePath)
        function Test-PlexIdentity {
            $context.Probes++
            return [pscustomobject]@{ Healthy = ($context.Launches -gt 0 -and $Scenario -ne 'StillUnhealthy'); Reason = 'fixture timeout' }
        }
        function Save-PlexHangDiagnostics { param($ProcessId, $Reason, $HealthState) $context.Snapshot = $true }
        function Get-Process { [CmdletBinding()]param($Id) return $fakeProcess }
        function Stop-Process {
            [CmdletBinding()]param($Id, [switch]$Force)
            if (!$context.Snapshot) { throw 'Process would stop before evidence was captured.' }
            $savedState = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
            if (!$savedState.LastRestartUtc) { throw 'Process would stop before cooldown was persisted.' }
            $context.Stops++
            $fakeProcess.HasExited = $true
        }
        function Invoke-Item { [CmdletBinding()]param($LiteralPath) $context.Launches++ }
        function Start-Sleep { param($Seconds) }
        . ([scriptblock]::Create($applicationLoop)) | Out-Null
        switch ($Scenario) {
            'Recovery' {
                Assert-Equal $context.Stops 1 'hang recovery stops only the simulated server'
                Assert-Equal $context.Launches 1 'hang recovery relaunches through the existing shortcut'
                Assert-Equal $problems $false 'successful recovery verifies identity'
            }
            'StillUnhealthy' {
                Assert-Equal $context.Launches 1 'unhealthy recovery does not relaunch repeatedly'
                Assert-Equal $context.Probes 4 'recovery probes are bounded'
                Assert-Equal $problems $true 'failed recovery reports a problem'
            }
            'CheckOnly' {
                Assert-Equal $context.Stops 0 'CheckOnly never stops Plex'
                Assert-Equal $context.Launches 0 'CheckOnly never launches Plex'
                Assert-Equal ([IO.File]::ReadAllText($statePath)) $before 'CheckOnly leaves state untouched'
                Assert-Equal (Test-Path (Join-Path $watchdogDirectory 'watchdog.log')) $false 'CheckOnly writes no log'
            }
            'Held' {
                Assert-Equal $context.Probes 0 'hold list suppresses endpoint checks'
                Assert-Equal $context.Stops 0 'hold list suppresses restarts'
            }
            'ChangedProcess' {
                Assert-Equal $context.Stops 0 'changed process is never stopped'
                Assert-Equal $context.Launches 0 'changed process does not cause a duplicate launch'
                Assert-Equal $problems $true 'changed process is reported for another check'
            }
        }
    } finally {
        $resolvedTestPath = [IO.Path]::GetFullPath($watchdogDirectory)
        if (!$resolvedTestPath.StartsWith($temporaryRoot, [StringComparison]::OrdinalIgnoreCase) -or
            [IO.Path]::GetFileName($resolvedTestPath) -notlike 'plex-watchdog-tests-*') {
            throw 'Refusing cleanup outside the disposable test directory.'
        }
        Remove-Item -LiteralPath $resolvedTestPath -Recurse -Force
    }
}
foreach ($scenario in @('Recovery', 'StillUnhealthy', 'CheckOnly', 'Held', 'ChangedProcess')) { Test-RecoveryScenario $scenario }
Write-Output 'Plex watchdog tests passed. No media apps were restarted.'
