# Windows home media server

Originated at **BurgessServer**. See [origin and scope](#origin-and-scope) for the locally created work and verification limits.

The server runs on the existing Windows desktop and NTFS drives. Plex is the only service published through the router. File shares stay on the home network. The owner can use Sonarr and regular Radarr from the home network or over private Tailscale HTTPS. The download pipeline uses native Windows apps and manual release selection.

| Area | Status |
| --- | --- |
| Windows file sharing | `Transfer` and `Game Archive` use a named non-admin account. The SMB firewall rule is scoped to the wired home network. The custom drive-root shares were retired. |
| Plex | Direct remote playback was verified from an iPhone on cellular with Mullvad connected. Video transcoding is disabled. The tested iPhone client needed Force Direct Play. |
| Torrent workflow | Phone access to regular Radarr, Knaben interactive search, qBittorrent downloads, Radarr imports, and Plex indexing were verified with 1080p and 4K HDR movies. Sonarr and Small Movies are configured. Their full download and import checks are pending. |
| Owner access over cellular | The owner's iPhone reached both private Tailscale sign-in pages over cellular with Wi-Fi off. Both app logins were verified through Tailscale HTTPS. |
| Usenet | NZBGet 26.3 uses Newshosting over certificate-verified TLS. DrunkenSlug, altHUB, and NinjaCentral are connected through Prowlarr to Sonarr and both Radarr instances. Sonarr Usenet download/import and Plex playback were verified November 30. Both Radarr Usenet routes remain pending. A dedicated [import watchdog](sonarr-import-watchdog.md) handles verified incomplete-pack queue leftovers. |
| Backup and profiles | The configuration before the profile overhaul is preserved in a sanitized Git snapshot and private native recovery set. See [backup and recovery](backup-and-restore.md). |
| Family requests | Stock Seerr review and family access are planned. |

## Origin and scope

The first-party PowerShell scripts, `DownloadPlan.psd1`, setup and recovery documentation, watchdog, and media-app login helper originated at BurgessServer. The November 27 sanitized configuration snapshot was captured here; the media applications themselves are third-party software.

Local Git history records this work on `docs/windows-media-server-plan`, `projects/media-server-watchdog`, and `backup/media-server-before-profiles-2026-11-27`. Their commits, including the remaining local documentation history, were merged into `main` on November 27 through `integration/merge-all-2026-11-27`. Removing a merged branch leaves its code, documentation and snapshot in `main`.

The origin label identifies where the work was created. It does not establish that the pending download/import checks or planned Seerr work above are complete, and it does not assign BurgessServer as the origin of projects imported from other PCs. The December 1 Sonarr import watchdog and its tests/runbook also originated at BurgessServer.

## Next exploration — November 29, 2026

Originated at **BurgessServer**. Keep this plan as context on `main` and retain `docs/windows-media-server-plan` for follow-up. The owner wants to explore media handling after Plex's changes and user login/access.

- **Metadata and media handling:** continue the earlier research with Plex and Plex Media Server as current constraints. Compare a read-only metadata auditor, custom metadata providers, NFO export, selective Plex API updates, episode mapping and Kometa integration. Preserve existing metadata customizations and resolve episode identity and ordering before proposing library changes. Earlier research is in **Research movie and TV metadata** (`01a22844-6a76-75d2-919a-de2fd0b86904`); its implementation ideas have not been tested against this library.
- **User login/access:** explore sign-in and permissions for the owner and other users. Clarify playback access, a request interface and administrative access separately, including home-network and remote use, before selecting an authentication design.

These are open research topics. Subsequent November 30 verification established the Sonarr Usenet import/playback route; Sonarr torrent, Small Movies, and both Radarr Usenet end-to-end checks remain pending. Retaining the exploration context does not mark those routes complete.

## Team and access preflight

- Assign an orchestrator to track dependencies and readiness, a UI designer to review Seerr later, and Windows, media-integration, and verification agents as needed. Choose models and reasoning effort based on each role.
- Before building, each agent reports the tools, exact resources and operations, minimum access, user approvals, verification steps, and fallbacks they need. The orchestrator deduplicates the responses and bundles required sign-ins, approvals, and device checks into one attended window where possible.
- Verify GitHub repository write access, Windows elevation, router admin access, Plex and Mullvad sessions, indexer and Usenet access, and suitable test devices. Identify optional family accounts and private access separately. Use provider sign-in, a connected app, or a local secret store for credentials. Keep passwords and tokens out of the README, commits, and agent handoffs.

## 1. Secure Windows and verify device access

- Keep `Transfer` writable and `Game Archive` read-only for the existing non-admin `ShareUser` account. Limit both share and NTFS permissions and preserve local owner, administrator, and system access. Back up the original configuration. Validate the intended shares before retiring the custom drive-root shares, `Users`, and the duplicate `All` share. Disable the built-in Guest account.
- Use the desktop for whole-drive maintenance. For work from another device, create a temporary, home-network-only share for a named maintenance account and remove it after the job. Use the smallest folder that covers the work, or the data-drive root when needed.
- Reserve the server's current LAN IP on the router. Scope the Windows SMB rule on TCP `445` to the home subnet and keep Remote Desktop disabled. Confirm a single explicit router mapping to Plex TCP `32400`, with no public SMB or admin app ports. Keep Windows Firewall, Defender, and Plex two-factor authentication enabled. [Microsoft SMB guidance](https://learn.microsoft.com/en-us/windows-server/storage/file-server/smb-secure-traffic) · [Plex Remote Access](https://support.plex.tv/articles/200289506-remote-access/)
- Confirm the named user can write to `Transfer` and read `Game Archive`, while guest access and retired shares are denied. The owner has already confirmed baseline LAN file access. Test Plex on a home device and a phone using cellular data, and verify that the remote Plex connection is direct with Mullvad connected. Preserve Mullvad LAN sharing and the Plex split-tunnel exclusion.
- Keep Plex video transcoding disabled. Use Direct Play or Direct Stream with the original video track, and allow Plex to convert audio when the client requires it. For iPhone cellular checks, start at Original quality with a compatible title and subtitles off. Force Direct Play if the app still asks for conversion. This worked in the initial 5G test with Mullvad connected. [Plex Direct Play and Direct Stream](https://support.plex.tv/articles/200250387-streaming-media-direct-play-and-direct-stream/)

### Check the Windows setup

Run [Test-Setup.ps1](Test-Setup.ps1) on the server under the Windows account that runs Plex. Supply the wired adapter name and the network address of the home subnet in CIDR notation.

```powershell
.\Test-Setup.ps1 -LanInterface '<wired adapter name>' -LanSubnet '<home subnet in CIDR>'
```

The script reads the SMB share and NTFS root permissions, the active SMB firewall rule and other rules that explicitly include TCP `445`, Guest and Remote Desktop settings, and local Plex configuration and health. It returns exit code `1` when a check needs review and `0` when the local checks pass. It leaves all settings as they are and uses no credentials. A separate firewall audit is needed to assess wildcard and dynamic rules.

Repeat the device checks after changes to the router, firewall, or VPN. On a LAN client signed in as `ShareUser`, open `Game Archive`, then create and delete a test file in `Transfer`. Confirm the archive rejects writes. With Wi-Fi off on the iPhone, play a compatible title from the personal Plex library and check the Plex dashboard for a direct connection. In Deco, confirm the wired adapter's address reservation, the single TCP rule to Plex, and any IPv6 exceptions for the server.

## 2. Build and verify the download pipeline

For queue warnings, missing imports, unexpected Extras/Specials, or files not yet visible in Plex, use the [download/import troubleshooting guide](troubleshooting-imports.md). It separates active processing, stale tracking, episode-mapping conflicts, and Plex indexing before selecting a correction.

Use the [download setup runbook](download-setup.md) for phone access, manual release selection, and import troubleshooting. The [download plan](DownloadPlan.psd1) holds the routes, folders, and ports for setup and recovery. Preview the layout from the project folder in PowerShell.

```powershell
.\Prepare-DownloadSetup.ps1
```

The preview checks the local NTFS path and reports observed TCP listeners. Once live setup is authorized, `-CreateFolders -WhatIf` previews the creation and `-CreateFolders` creates missing directories. Add `-TorrentOnly` to stage the torrent routes for the Knaben trial. If you override `-MediaRoot`, use an existing parent on a fixed local NTFS drive. [Torrent trial workflow](download-setup.md#torrent-only-trial)

Prowlarr syncs Knaben to Sonarr and both Radarr instances. These apps send selected releases to qBittorrent, then import finished files. NZBGet is the installed Usenet client using Newshosting. DrunkenSlug, altHUB, and NinjaCentral use the Standard Prowlarr sync profile for RSS, automatic, and interactive searches. Knaben keeps its manual trial profile. Staging and library data use local paths under `E:\MediaServer`. [Prowlarr quick start](https://wiki.servarr.com/en/prowlarr/quick-start-guide) · [Radarr quick start](https://wiki.servarr.com/en/radarr/quick-start-guide)

| App | Local port | Download category | Import destination |
| --- | --- | --- | --- |
| Sonarr | `8989` | `tv` | `Library\TV` |
| Radarr | `7878` | `movies` | `Library\Movies` |
| Radarr Small Movies | `7879` | `movies-small` | `Library\Small Movies` |

- Stage files under `Downloads\Torrents` and `Downloads\Usenet`, with category subfolders and separate incomplete folders. Keep staging and imports on the same NTFS volume for hardlinks and moves. Preserve the existing qBittorrent queue and Plex paths. Start with completed-download handling on and automatic cleanup off.
- Keep the apps bound to `127.0.0.1` with authentication required. Windows forwards the three picker ports in the table only on the reserved home LAN address, with firewall rules scoped to the wired adapter and home subnet. Prowlarr on `9696` and qBittorrent on `8080` remain desktop-only. NZBGet on `6789` remains desktop-only.
- Keep Mullvad auto-connect enabled, bind qBittorrent to the Mullvad interface, and disable qBittorrent automatic port mapping. Set **Tools → On Downloads Done → Do Nothing** so Radarr and Sonarr can reach qBittorrent after transfers finish. Use certificate-verified TLS for Usenet when configured. The download apps use per-user startup shortcuts and start without elevation after Windows sign-in. [qBittorrent VPN binding](https://github.com/qbittorrent/wiki/blob/master/How-to-bind-your-vpn-to-prevent-ip-leaks.md) · [NZBGet certificate verification](https://nzbget.com/documentation/certificate-verification/)
- Keep Small Movies opt-in. Give the second Radarr instance separate app data, a dedicated category, and a starter 720p/1080p profile capped at 3 GB per release. Use interactive search for individual requests. Keep library mirroring, automatic grabs, and upgrades off. Keep `E:\SmallMovies` in its existing Plex library and add the new import root as **Travel Movies**. [Radarr multiple instances](https://wiki.servarr.com/radarr/installation/multiple-instances) · [Radarr profiles](https://wiki.servarr.com/radarr/settings)
- Choose small copies that are already encoded for travel devices. Start with SDR H.264 video and stereo AAC in an MP4 container where available. Confirm the imported file's codecs and test playback on the travel device at Original quality before relying on it offline.
- Finish the [verification checklist](download-setup.md#4-verify-before-enabling-ordinary-use) before treating the remaining routes as ready. Back up working configuration separately from writable shares.

### Backup before profile changes

[Backup-Setup.ps1](Backup-Setup.ps1) captures native app recovery archives privately and exports sanitized settings for Git. The [backup and restore guide](backup-and-restore.md) explains scope, consistency, local-only credentials/databases, and recovery steps. The [November 27 baseline](backups/2026-11-27-before-profiles) includes the existing quality profiles before overhaul.

### Private Sonarr and Radarr access

Tailscale Serve proxies HTTPS port `443` to Sonarr on Windows loopback port `8989` and HTTPS port `8443` to regular Radarr on loopback port `7878`. Both routes are tailnet-only. The Windows server and the owner's iPhone use the same tailnet. Small Movies stays on the home LAN, and Plex remote playback uses its existing router rule.

See [iPhone access and password changes](download-setup.md#open-sonarr-and-radarr-on-the-iphone) for finding the actual URLs, checking cellular access and keeping separate logins in a password manager. After changing VPN settings, repeat the cellular login checks and verify that qBittorrent is still bound to Mullvad and Plex still plays directly over cellular. [Tailscale Serve](https://tailscale.com/docs/features/tailscale-serve) · [VPN compatibility](https://tailscale.com/docs/reference/faq/other-vpns)

### Keep the Windows apps running

[Keep-MediaServicesRunning.ps1](Keep-MediaServicesRunning.ps1) uses the existing per-user Startup shortcuts. Its scheduled task checks the apps at sign-in and every minute while the Windows account is signed in. It restarts stopped apps and logs port conflicts or running processes that lack a listener. A qBittorrent launch requires an active Mullvad connection and its matching interface setting. Tailscale and Mullvad run as separate Windows services with their own crash recovery.

Run from the project folder under the Windows account that owns the Startup shortcuts.

```powershell
.\Keep-MediaServicesRunning.ps1 -InstallTask
.\Keep-MediaServicesRunning.ps1 -CheckOnly
```

The installed copy and local log are under `%APPDATA%\WindowsMediaServer\Watchdog`. Add `-HoldApps Prowlarr` when installing if Windows is blocking Prowlarr. The hold is stored in `held-apps.txt`. Once the app can start, remove its line to resume its checks. Use Task Scheduler to disable **Windows Media Server Watchdog** before intentionally stopping the apps for maintenance.

### Clear verified stale Sonarr season-pack entries

[Watch-SonarrImports.ps1](Watch-SonarrImports.ps1) is a separate hourly/on-demand task. It ignores only successful NZBGet season packs whose available files were imported intact, whose source is empty or gone, and whose matching warning remains across observations at least an hour apart. It preserves media, NZBGet history, and missing-episode monitoring. See the [import watchdog runbook](sonarr-import-watchdog.md) for installation, on-demand commands, logs, tests, and disabling the task. This does not search for missing episodes or change the 15-minute RSS interval.

## 3. Review the request interface and family access later

- Pilot stock Seerr on Windows at `127.0.0.1:5055` after the pipeline passes. Connect it to Plex, Sonarr, and regular Radarr. Keep travel requests owner-only and require approval before family requests enter a download queue. [Seerr Windows setup](https://docs.seerr.dev/getting-started/buildfromsource/#windows)
- Review the stock Seerr look and workflow on desktop and phone. Test title search, availability, request submission, and status. Keep stock Seerr if it meets those needs. Reserve AI-assisted mockups for a specific usability problem, and build an extension only if the mockup solves it. Keep credentials and approval controls server-side. [Request interface review brief](request-interface.md)
- Keep texting as the fallback. An optional Plex Watchlist pilot lets each parent make requests from the Plex app after a one-time Seerr login and opt-in. Keep auto-approval disabled. If a separate request page is preferred, test invite-only Tailscale Serve with Mullvad before enabling it. Limit access to the request page and verify that an uninvited device cannot open it. [Seerr Watchlist requests](https://docs.seerr.dev/using-seerr/plex/watchlist-auto-request/) · [Tailscale Serve](https://tailscale.com/docs/features/tailscale-serve)
