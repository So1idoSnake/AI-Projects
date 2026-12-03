# Windowless watchdog launcher

Originated at BurgessServer, December 2, 2026.

`powershell.exe -WindowStyle Hidden` can briefly display its console before hiding it.
The separate [C# launcher](../SilentPowerShellLauncher.cs) is built as a Windows GUI
executable with no user interface and starts Windows PowerShell using
`UseShellExecute = false` and `CreateNoWindow = true`. It waits for PowerShell and
returns its exit code, so Task Scheduler still tracks completion and failures.
The script's own file logging remains available; console output is not displayed.
Launcher startup failures return 125 and attempt to write `silent-launcher-errors.log`
beside the executable. Restarted media applications can still display their own windows.

## Install and rebuild

From this project folder on 64-bit Windows with the .NET Framework C# compiler:

```powershell
.\Install-SilentWatchdogLauncher.ps1 -WhatIf
.\Install-SilentWatchdogLauncher.ps1
```

The installer reads the existing task and preserves its PowerShell arguments, working
directory, Windows identity, settings and triggers. It only changes the action executable.
It does not edit or replace the deployed `Keep-MediaServicesRunning.ps1`. The binary is
built locally into the task's working directory. No third-party runtime is installed.

If the watchdog's own `-InstallTask` command is rerun, rerun this installer afterward:
the original installer directly selects `powershell.exe` again.

## Rollback

Each installation saves the previous task XML in a dated `silent-launcher-backup-*`
directory beside the installed script. To revert only the launcher while preserving later
health-check or scheduling changes, set the task action executable back to
`%WINDIR%\System32\WindowsPowerShell\v1.0\powershell.exe`, retaining its arguments
and working directory. Restoring the complete XML also restores its old settings and
should only be done if those changes are intended. Source is preserved in Git; local
task XML and runtime logs are not committed.

## Verification

Verified on BurgessServer on December 2, 2026:

- Built the launcher with the installed .NET Framework compiler.
- A temporary interactive scheduled task ran a script whose path contained spaces.
  It reported `GetConsoleWindow() = 0`, paused for ten seconds, and returned exit code 7.
  Computer Use listed no terminal window during the pause. Task Scheduler recorded 7,
  confirming that the launcher waited and propagated the script's exit code.
- Installed the launcher for `Windows Media Server Watchdog`. Its original task XML
  was saved locally in `silent-launcher-backup-20261202-230047-346/task.xml`.
- Compared task XML before and after: principal, settings, triggers and PowerShell
  arguments were unchanged. The deployed watchdog script's SHA-256 was unchanged.
- The real watchdog completed at 23:00:47 local time with result 0; Computer Use
  listed no terminal during its launch. The temporary test task and files were removed.

The ten-second delay existed only in the temporary test script, never in the live
watchdog. This verifies the watchdog's windowless launch; the original intermittent
popup was not conclusively attributed to this task. Other tasks, including the hourly
Sonarr import watchdog, retain their current launch configuration.

References: [PowerShell console flash explanation](https://github.com/PowerShell/PowerShell/issues/3028),
[Windows process creation flags](https://learn.microsoft.com/en-us/windows/win32/procthread/process-creation-flags).
