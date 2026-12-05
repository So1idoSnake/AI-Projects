# Project index and provenance

Imported on 2026-11-20 from local workspace files, live shortcut metadata, and bounded reviews of relevant Codex conversations.
This is an inventory of recoverable work, not a claim to have found every historical command.

## Work that originated in 9800x3d_4090

- [Display Switcher](Display-Switcher/README.md) baseline backup and
  [AW3926QW profiles and recovery work](Display-Switcher/docs/AW3926QW-ATTENDED-RESULTS.md).
- Repository consolidation, project inventory, [rebuild instructions](REBUILD.md),
  and [GitHub sync setup](SYNC.md). The later
  [handheld import](docs/ai/HANDHELD-IMPORT.md) records the source and assets
  brought over from that device.
- [Original Xbox Double Agent setup and documentation](SplinterCell-Mods/docs/SCDA-XBERecomp.md),
  including the desktop title-screen check and Steam library customization.
- November 25 integration and verification on `main` (`e2d6934`), including
  the [Windows media server plan](windows-media-server/README.md) already on GitHub.

## Project inventory

| Project | Original workspace/date | Relevant conversation |
|---|---|---|
| [Windows media server](windows-media-server/README.md) | Originated at **BurgessServer**; November 2026, in this checkout's `windows-media-server/` folder | Local setup, watchdog, private app access and configuration-backup work; [origin and verification scope](windows-media-server/README.md#origin-and-scope) |
| Display-Switcher | 2026-09-05/why-x20 | Design monitor switching profiles; 01a07368-33c7-7cc1-b1d5-36ea9d8f1f55 |
| Windows-App-Startup | 2026-09-06/somewhere-you-created; 2026-10-15/rem | Bootup automation; 01a076c1-364a-7ae0-bcf3-b5ca112af425. Add Gemini to startup; 01a140f0-8816-7753-ac97-ba8426a8aa78 |
| AutoHDRForceTouch | 2026-10-17/c-users-micha-documents-codex-2026/work/AutoHDRForceTouch | Review RetroBat setup README; 01a14a25-55ae-78b3-826d-61aeccb77470; actual C# implementation recovered |
| RetroBat-Configuration | 2026-10-16/can-you-configure-retrobat-to-point | Configure RetroBat SD card paths; 01a1450f-536c-7632-8008-868ffc59ceae |
| [SplinterCell-Mods](SplinterCell-Mods/README.md) | 2026-10-17/i-m-downloading-games-on-steam; 2026-11-07/spl; 2026-11-22/https-github-com-tgp482-scda-xberecomp | Steam mod references and prior Conviction findings; [original Xbox Double Agent recomp runbook](SplinterCell-Mods/docs/SCDA-XBERecomp.md), including verified ISO copy, completed first-run compilation, and title-screen test |
| Sunshine-Streaming | 2026-10-31/why-isn-t-moonlight-working-from; 2026-10-24 and 25 | Diagnose Moonlight startup failure; 01a192f0-2d84-71c1-897a-f7147ac7d95e. Fix Sunshine Xbox Moonlight Access; 01a16f2f-32fa-74b3-9dd6-c8887745614e. Inspect PC for game streaming setup; 01a17439-0924-7881-8950-4a65fae604aa |
| Townfall-Mods | 2026-10-07/i-am-x20 | Install Townfall mods; 01a117c7-bfb3-7881-b436-33ca8051fa0f |
| Hogwarts-Save-Migration | 2026-08-30/referenced-chatgpt-conversation-this-is-an | Verify Hogwarts Legacy save import; 01a052df-2856-7c61-b248-c624bd71edef |
| Game-History-Inventory | 2026-10-04/i-want-you-to-inspect-my; final outputs in iCloudDrive | Inventory Single-Player Game History; 01a1083c-5b1a-7b01-8755-8e2d9e653598 |
| Gemini-Memory-Import | 2026-09-05/i-a | Review Gemini activity memories; 01a073e1-b4bb-7173-831e-ce4bd2b0f4d8 |
| Windows-Diagnostics | 2026-09-25/my-c; 2026-10-15/my-as,my-x20,thi | Fix Xbox wireless adapter detection; 01a0d9ab-8c04-7183-b4f2-5a478455d9e9. Fix Astro headset mic detection; 01a1405a-23f3-72c0-9115-7aa0b33b97b0. Diagnose PC hard crash; 01a14096-6327-77f1-a7e3-9088fc00f7f4. Troubleshoot an issue; 01a140d0-5f86-7921-b89c-5f637f5e2a85 |
| Display-HDR-Research | 2026-10-31/i-m-on-my-tv-is | Check Dolby Vision Support; 01a1933f-7e10-7c03-a0bf-739dafb38ce2 |
| AI-App-Configuration | 2026-09-23/codex-is-ignoring-1-unrecognized-configuration | Fix ignored Codex setting; 01a0d012-d813-7421-aa08-b2ed6d86000a |
| Windows-Personalization | 2026-10-26/what-x20 | Find Xbox green hex code; 01a17a17-48ab-7b93-9d32-a76572ed315e |

Workspace roots above are under C:/Users/micha/Documents/Codex/.
Private recovered command histories are partial, clearly marked, ignored by Git, and not install scripts.
No standalone collection/import generator was found for the game-history or Gemini-memory artifacts.
Do not describe their data files or historical shell transcripts as a maintained application.

The November 21 handheld import also extends Sunshine-Streaming with client notes
and two original rollback scripts from `2026-10-25/inspect-this-asus-rog-xbox-ally`
(Inspect handheld streaming VRR; 01a17441-acbb-7503-a083-c5c222aad34f), and
Windows-Personalization with two original edited wallpaper outputs from
`2026-10-16/files-mentioned-by-the-user-01e53133`
(Enhance photo and smooth gradients; 01a14757-a825-72d0-8d22-b15884e262cb).
See [the import record](docs/ai/HANDHELD-IMPORT.md) for scope and validation.

## Planned projects

| Project | Origin and date | Status and source |
|---|---|---|
| [PC Recomps](PC-Recomps/README.md) | Originated at **BurgessServer**, verified with hostname; 2026-12-04 | To do: The Bourne Conspiracy (Xbox 360 recomp) first; [RecompLauncher](https://recomplauncher.com/) is the main discovery source |

Keep planned-project status aligned with the root README's To do section and the
project README. On completion, record the date, result and verification here.
