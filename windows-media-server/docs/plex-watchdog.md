# Plex health checks and rollback

Originated at **BurgessServer**, December 2, 2026.

The existing Windows Media Server Watchdog task runs every minute in the signed-in
Windows user's session. Previously, a running process plus a listening TCP port
counted as healthy. The December 2 outage satisfied both checks while HTTP requests
timed out. The added check uses only `/identity`; it requires no Plex token.

## Recovery behavior

- Request `http://127.0.0.1:32400/identity`, bypassing HTTP proxies and rejecting redirects.
  The five-second timeout includes receiving the complete response body. Require
  HTTP 200 and a Plex `MediaContainer` XML document with version and machine identifier.
- Count failures across scheduled runs in `plex-health.json`. Two consecutive
  failed checks of the same process trigger recovery, typically about one to two
  minutes after a hang. A successful response resets the count. Counts expire if
  checks are more than three minutes apart or the process changes.
- Allow two minutes after process startup before counting failures. Record restart
  attempts before stopping Plex and allow no more than one hang restart in ten minutes,
  including when an attempted restart fails. Missing-process launches retain the
  watchdog's previous behavior.
- Before recovery, save selected process information and the last 300 lines of each
  of the two latest server logs under `%APPDATA%\WindowsMediaServer\Watchdog\plex-last-hang`.
  The next incident overwrites this snapshot. Raw logs remain local and may contain
  private information; do not commit them.
- Verify the process path and start time, try a graceful close, and force-stop the
  stalled server if necessary. Relaunch using its existing Startup shortcut and
  check identity again. Only the Plex server process is stopped. Watchdog events go
  to the existing rotating `watchdog.log`.

This restarts the server, interrupting every stream using it. A player may need
the user to select Resume. Its saved position can lag behind playback if progress
updates were blocked during the hang. An identity response establishes HTTP
responsiveness; it does not verify a particular video, library, disk or remote route.
The scheduled task's existing 45-second execution limit and single-instance policy remain.
The hold list still suppresses Plex checks and restarts during intentional maintenance.

## Verification

Run with Windows PowerShell 5.1 from the project directory:

```powershell
.\tests\Test-PlexWatchdog.ps1
.\Keep-MediaServicesRunning.ps1 -CheckOnly
```

The automated checks use disposable loopback servers to cover valid identity XML,
HTTP errors, redirects, invalid XML, forbidden external XML entities, a listening
port that never responds, and a body that never completes. In-memory recovery tests
cover consecutive failures, success resets, startup grace, stale observations,
changed processes and restart cooldown. They never restart media apps.

`-CheckOnly` probes real applications but writes no state or logs and never restarts
anything. On BurgessServer the live check passed with the existing Plex PID unchanged.
The real failure recovery is tested separately with simulated application commands;
Plex itself is not deliberately hung or restarted for validation.
After deployment on December 2, the installed scheduled task completed with result
`0`, recorded zero consecutive Plex failures and no restart attempt, and preserved
the existing Plex process. The installed source and exact rollback backup were
verified by SHA-256 against their respective originals.

## Deployment and rollback

Repository source is `Keep-MediaServicesRunning.ps1`. Its installed deployment is
`%APPDATA%\WindowsMediaServer\Watchdog\Keep-MediaServicesRunning.ps1`; Task Scheduler
executes that installed path. Updating the installed file updates the next run without
re-registering the task or changing its schedule. Standard fresh installation still
uses `Keep-MediaServicesRunning.ps1 -InstallTask` as described in the README.

Feature branch: `projects/plex-health-watchdog`. The pre-change source is preserved on
`backup/plex-watchdog-before-health-2026-12-02` at commit
`516b36d8c0fac33dbf6760b7ce2acda4c8cbd5c6`. The exact previous installed script
(which lacks only the repository's provenance comment) is backed up locally at
`%APPDATA%\WindowsMediaServer\Watchdog\backups\before-plex-health-2026-12-02\Keep-MediaServicesRunning.ps1`.

To restore that installed backup atomically in PowerShell:

```powershell
$directory = Join-Path $env:APPDATA 'WindowsMediaServer\Watchdog'
$backup = Join-Path $directory 'backups\before-plex-health-2026-12-02\Keep-MediaServicesRunning.ps1'
$installed = Join-Path $directory 'Keep-MediaServicesRunning.ps1'
$restore = Join-Path $directory 'plex-rollback.tmp'
Copy-Item -LiteralPath $backup -Destination $restore
[IO.File]::Replace($restore, $installed, $null)
```

The next scheduled run uses the restored script. If a check is already executing,
it can finish using the version it loaded. The older script ignores `plex-health.json`;
the hold list and schedule remain intact. No merge into `main` is needed to deploy
or roll back this feature. Revert the feature commit separately if later merged.
