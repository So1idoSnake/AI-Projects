# Sonarr import watchdog

Originated at **BurgessServer**, December 1, 2026. The first-party source is
[Watch-SonarrImports.ps1](Watch-SonarrImports.ps1), with decision checks in
[SonarrImportWatchdog.psm1](SonarrImportWatchdog.psm1) and offline regression checks
in [tests/Test-SonarrImportWatchdog.ps1](tests/Test-SonarrImportWatchdog.ps1).

## Purpose and boundaries

Sonarr can import every file supplied by a season pack yet keep it orange because
the pack omitted an episode that Sonarr expected. Its next attempt finds an empty
or already removed download folder and reports `No files found are eligible for import`.
On this server, 15 successful imports versus 16 grabbed episodes demonstrated the
condition. A single manual **ignore download** action cleared that entry, survived
the next automatic check, and preserved the 15 library files and monitoring of the
missing episode.

This watchdog automates only that narrowly verified case. It does not repair media,
find missing episodes, change monitoring, restart applications, act on torrents,
blocklist releases, remove NZBGet history, or delete download/library files. It is
separate from the existing `Windows Media Server Watchdog` service-restart task.

## Decision and action

Each run uses the local Sonarr v4 and NZBGet APIs and reads filesystem metadata.
Candidates must meet **all** of these conditions:

1. The download is Usenet, completed, `importPending`, and has only the specific
   no-eligible-files warning. NZBGet has exactly one matching `drone` download ID,
   a successful `tv` history record, successful/non-applicable processing stages,
   and no matching active download or post-processing job.
2. Sonarr and NZBGet agree on the completed folder. That folder is below the
   configured download root and is absent or contains only empty directories.
   Both configured roots must be accessible. Reparse points/junctions anywhere
   in a candidate path, leftover files (including archives/NFOs), overlapping
   roots, or paths outside the approved roots prevent action.
3. The grab history describes one season pack for one series and season. At least
   one expected episode has an import record for this exact download, and at least
   one expected episode still has only a grab record and no library file.
4. Every imported episode still references the same Sonarr file ID. Its current
   path matches the recorded import path, is inside the approved library root,
   and exists with a nonzero size exactly matching Sonarr's recorded size.
   Replaced/missing files or other episode-history outcomes require review.
5. The complete candidate fingerprint matches a previous successful observation
   at least **60 minutes** earlier, and the latest import is also at least that
   old. Another run within the hour cannot bypass this hold. A changed candidate,
   invalid clock ordering, or a run that observes an ineligible candidate resets
   the observation. The next applied action gets a fresh API/filesystem check.

One action handles the whole download, even when Sonarr displays a row for every
episode. It calls Sonarr's queue API with `removeFromClient=false`, `blocklist=false`,
`skipRedownload=true`, and `changeCategory=false`. In the reviewed Sonarr version,
this records `downloadIgnored` and stops tracking that download. It does not mark
the missing episode imported. The run then checks that the queue entry disappeared
and imported files retained their lengths and modification times.

Filesystem size/identity checks do not prove full video integrity. Failures and
uncertain cases produce local review/error records rather than broader cleanup.
No database edits, credential exports, or raw HTTP-error logging are used.

## Prerequisites and configuration

- Windows PowerShell 5.1 or later; Task Scheduler; native Sonarr v4 and NZBGet.
- Run as the Windows user who runs the media apps and can read their configuration.
- Default app data: `%LOCALAPPDATA%\WindowsMediaServer\Data`, containing
  `Sonarr\config.xml` and `NZBGet\nzbget.conf`. Credentials are read locally at run
  time, never copied to the repository, task arguments, or logs.
- Default approved roots: `E:\MediaServer\Downloads\Usenet\complete\tv` and
  `E:\MediaServer\Library\TV`. Rediscover and override these on another PC.
- Sonarr's local port/URL base/SSL selection and NZBGet's local HTTP control port
  are read from those configuration files. Requests use loopback only; HTTPS
  validation is not bypassed. NZBGet TV category is deliberately restricted to `tv`.
- API requests time out after 20 seconds, pagination is bounded, concurrent runs
  share an exclusive lock, and Task Scheduler ignores overlapping instances.

Optional parameters are `-DataRoot`, `-DownloadRoot`, `-LibraryRoot`,
`-StateDirectory`, and `-MinimumAgeMinutes` (minimum 60).

## Install, run, inspect, and disable

From this project directory, under the signed-in media-server account:

```powershell
# Default is report-only: reads APIs/media and updates local observations/logs.
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Watch-SonarrImports.ps1

# Installs source copies and an enabled task; starts its first observation now.
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Watch-SonarrImports.ps1 -InstallTask

# Run the installed task on demand, with the same timing and safety checks.
Start-ScheduledTask -TaskName 'Sonarr Import Watchdog'

# Inspect scheduling and last exit code (0 = completed; 1 = runtime/API error).
Get-ScheduledTask -TaskName 'Sonarr Import Watchdog'
Get-ScheduledTaskInfo -TaskName 'Sonarr Import Watchdog'

# Stop future automatic/on-demand task execution until re-enabled.
Disable-ScheduledTask -TaskName 'Sonarr Import Watchdog'
Enable-ScheduledTask -TaskName 'Sonarr Import Watchdog'
```

The task runs hourly and two minutes after sign-in, hidden, without elevation or a
stored Windows password, **while the owning Windows account is signed in**. It
does not wake the PC. Missed starts can run when the PC is available again. The
existing per-user media apps have the same signed-in-session dependency.

Install location: `%APPDATA%\WindowsMediaServer\SonarrImportWatchdog`. It contains
the installed `.ps1`/`.psm1`, `observations.json`, `watchdog.lock`, and
`watchdog.jsonl` (rotates to one `.previous` file at 2 MB). These runtime files stay
outside Git. Logs contain download identifiers and operational results; keep them
local. `waiting`, `would-ignore`, `ignored`, `review`, `error`, and `complete`
describe each outcome. Report-only observations can seed a later applied run.

An eligible entry normally clears one hourly run after its first observation;
a newly appearing warning can therefore take almost two hours. Repeated manual
runs honor the same hold. The on-demand task uses `-Apply`. Running the source
script directly requires `-Apply` to change Sonarr.

To remove the task while preserving logs and source:

```powershell
Unregister-ScheduledTask -TaskName 'Sonarr Import Watchdog' -Confirm:$false
```

To deploy updated source, rerun `-InstallTask` from the reviewed project checkout.
The task runs installed copies, so editing or switching Git branches alone does
not update it. Disable the task during maintenance. Restore the two files from
a known-good commit and rerun installation for code rollback. There is no
automatic reversal of prior ignores; restoring download tracking is a separate,
deliberate Sonarr operation. The NZBGet history and library files are preserved.

## Verification and current deployment

The offline test script exercises candidate eligibility, refusal of active jobs,
unpack warnings, unmatched IDs, changed/missing media, path traversal, junctions,
unavailable roots, leftover files, timing, clock rollback, report-only mode, exact
ignore flags, repeat-run idempotence, and overlapping-run locking. Its integration
fixture replaces HTTP commands and cannot access real media APIs.

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File .\tests\Test-SonarrImportWatchdog.ps1
```

On BurgessServer, live report-only checks against Sonarr 4.0.20.3014 found two
eligible completed packs and seeded real observations without changing either
download. The manual ignore described above already verified the chosen action
against a real completed pack. Deployment/task execution results are recorded
below after installation; an hourly cleanup is not claimed until it actually runs.

Deployment verified December 1, 2026: all **34** offline checks passed under
Windows PowerShell 5.1. The installed source/module hashes matched this checkout.
The task was enabled with an hourly `PT1H` repetition and a two-minute logon delay,
running as the ordinary signed-in media-server user. Its initial applied run at
**18:29 Eastern** exited **0**, found the same two eligible candidates, and made
no ignore requests because the observation hold had not elapsed. The next hourly
run was scheduled for **19:29 Eastern**. The real future cleanup remains subject
to revalidation then; no production timestamps were backdated to force a test.

A later on-demand run at **21:42 Eastern** on December 1 exited **0**, ignored two
eligible downloads, and verified preservation of their 14 imported files. It left
two mapping-conflict downloads untouched as designed. For those and other warning
types, use the [troubleshooting guide](troubleshooting-imports.md); queue cleanup
does not itself find or download missing episodes.

## Sources and maintenance

- [Exact-version Sonarr queue ignore action](https://github.com/Sonarr/Sonarr/blob/v4.0.20.3014/src/Sonarr.Api.V3/Queue/QueueController.cs#L307)
- [Exact-version completion check](https://github.com/Sonarr/Sonarr/blob/v4.0.20.3014/src/NzbDrone.Core/Download/TrackedDownloads/TrackedDownloadAlreadyImported.cs)
- [Sonarr guidance on lingering NZBGet history](https://forums.sonarr.tv/t/stuck-in-activity/19923)
- [Matching incomplete-pack report on Reddit](https://www.reddit.com/r/sonarr/comments/1eblu6f/)

The script refuses Sonarr major versions other than v4. Re-review API behavior
after significant updates. Keep the conservative rejection cases; do not turn
this into a generic orange-warning cleaner or automatically redownload whole packs.
