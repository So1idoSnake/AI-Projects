# Windows app startup

Creates ordinary per-user Windows Startup-folder shortcuts. This is the successful approach
used for ChatGPT, Xbox and later Gemini, replacing the earlier scheduled-task/VBS/PowerShell
launch chain. The setup script is run once, not persistently at sign-in.

## Windows handheld startup

### ChatGPT

1. Install and open the ChatGPT desktop app.
2. In Windows, open **Settings > Apps > Startup** and turn **ChatGPT** on.
3. At the next Windows sign-in, check that ChatGPT starts. Windows controls when
   it launches and the app may start in the background.

Use ChatGPT's built-in startup registration when it appears in Settings. If it
is absent, use the Startup-folder procedure below and select only ChatGPT.
Use one startup method per app.

### Steam Big Picture

1. In Steam, open **Settings > Interface**. Turn on **Run Steam when my computer
   starts** and **Start Steam in Big Picture Mode**.
2. In Windows, open **Settings > Gaming > Xbox mode** and turn **Enter Xbox mode
   on startup** off. This keeps Windows from opening Xbox as the handheld's home
   app at sign-in. Xbox mode can still be opened manually.
3. In **Settings > Apps > Startup**, verify **Steam** is on and **Xbox** is off
   for a Steam-first setup. If the older Startup-folder setup created an Xbox
   shortcut, remove that shortcut to keep the Xbox app from launching separately.
4. Restart and sign in. Steam should open to the Big Picture home screen.

On December 19, 2026, Steam Big Picture opened after a restart on the Windows
handheld after Xbox mode startup was turned off. ChatGPT was enabled in Windows
Startup Apps and its desktop process was running after that sign-in.

See [Microsoft's startup app guide](https://support.microsoft.com/en-us/windows/experience/startup-boot/configure-startup-applications-in-windows)
and [Xbox mode guide](https://support.microsoft.com/en-us/servicing/os/windows/docs/2025/10/windows-gaming-full-screen-experience?frmapp=yes).

## Reuse on a fresh PC

1. Install the apps and run them normally once.
2. Review scripts/Set-StartupApps.ps1 and docs/ORIGINAL_GUIDE.md.
3. Preview: `powershell -NoProfile -File .\scripts\Set-StartupApps.ps1`.
4. From an existing PowerShell session, apply the selected apps:
   `& .\scripts\Set-StartupApps.ps1 -Apps @('ChatGPT','Xbox','Gemini') -Apply`.
5. Test the shortcuts separately, then verify the next actual Windows sign-in yourself.
   Windows controls timing; no precise launch delay is promised.

The reusable script was extracted/adapted from the successful guide during repository import.
It discovers installed app IDs, refuses ambiguous app matches, and does not remove unrelated
startup items, stop apps, or silently overwrite a conflicting shortcut. It is preview-only
without -Apply and supports -WhatIf.

## Original applications and observed shortcuts, 2026-11-20

| Application | Shortcut target | Arguments |
|---|---|---|
| ChatGPT | Windows explorer.exe | shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App |
| Xbox full UI | Windows explorer.exe | shell:AppsFolder\Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App |
| Gemini | Windows explorer.exe | shell:AppsFolder\com.google.gemini.windows |

Gemini's ID resembles a desktop app ID rather than an MSIX family; treat it as the installed
Start-app identifier, not proof that Gemini is packaged.
RTSS and Gaming Display Controller also have independent startup shortcuts, but are owned
by the display/streaming setup and are outside this generic script's selected-app scope.

Xbox's native startup registration historically launched its tray component rather than the
full UI; the explicit app shortcut solved the desired behavior. Windows may delay Startup items.

## Historical code

legacy/ contains the three original launcher/installer files recovered from the old workspace.
They are superseded, contain original-machine paths, and must not be run as the recommended setup.
They were moved here without changing their contents; no current shortcut targeted those files.
The full prior procedure is preserved in docs/ORIGINAL_GUIDE.md.
