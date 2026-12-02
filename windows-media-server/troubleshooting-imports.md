# Diagnose download and import warnings

Originated at **BurgessServer**, December 2026. This is a reusable troubleshooting
guide based on observed Sonarr/NZBGet behavior, not an automatic repair script.
Use it before extending the [import watchdog](sonarr-import-watchdog.md).

## Establish the actual state

1. Read the complete **Activity → Queue** tooltip/status message. A colored icon
   or progress bar alone does not identify the fault.
2. Group rows by **downloadId**. A season pack can create many episode rows for
   one download; 19 progress bars can represent just two completed packs.
3. Check the downloader's live state: transferring, queued, repairing, unpacking,
   completed successfully, or failed. Downloading at 100% does not necessarily
   mean post-processing has finished.
4. Check Sonarr's history for that exact download ID: **grabbed** means submitted
   to the client; **downloadFolderImported** means imported. Compare expected
   episode IDs with actual import records and current episode/file IDs.
5. Verify the current library files and the completed-download folder. Confirm
   the drive is accessible before interpreting an absent folder as cleaned up.
   Plex playback proves an available file works, but it might be an older copy.

## Choose the matching correction

| Observation | Meaning and next action |
| --- | --- |
| Bytes are still transferring, or repair/unpack is active | Allow that stage to finish; observe progress before intervening. |
| Some expected episodes imported successfully, their library files are intact, and the source folder is empty/gone | A partial season pack can remain pending because an expected episode was absent. Verify the history difference, then ignore only the handled download. Missing episodes remain a separate acquisition task. This is the watchdog's narrow case. |
| `Episode 0x... was unexpected`, while the release is named `S06.EXTRAS` or similar | The pack contains Specials, but Sonarr associated it with regular-season episodes. Inspect file identities. For a request for regular episodes, preserve the extras, ignore the mistaken entry, and choose regular releases. Importing wanted Specials requires separate, correct episode mapping. |
| `Release in queue already meets cutoff`, but the existing entry is blocked | A mistaken queued pack can prevent valid replacements. Diagnose and clear that specific blocker before searching/grabbing the correct episodes. |
| No eligible files, with media or archives still present | Inspect names, extensions, extraction results, episode mapping, quality rejections, and access. Do not assume this is harmless leftover tracking. |
| Sonarr records a successful import but Plex does not show it | Verify the file's library destination, then Plex's library scan. Do not redownload solely because Plex has not indexed it yet. |

The no-eligible-files message is a symptom shared by several causes. Ignoring
every orange item would conceal real import failures.

## Apply a scoped fix and verify it

Preserve current settings and identify the exact series, season, and download
before changing them. Prefer a single manual correction before automating a case.

For the verified stale/incorrect download cases, Sonarr v4 provides this queue
ignore operation:

```text
DELETE /api/v3/queue/<current-queue-id>?removeFromClient=false&blocklist=false&skipRedownload=true&changeCategory=false
```

Use a freshly obtained queue ID and recheck its download ID/status before acting.
This records `downloadIgnored`; it does not import an episode, acquire a replacement,
or mark a missing episode present. The ordinary remove-from-client route can
request deletion of download data, so it is a different operation.

For recurring selection errors, a **tag-scoped release profile** can reject an
unwanted title term for one show. The observed Game Changer correction excluded
`EXTRAS` only for that show. Confirm that only the intended series has the tag,
then verify a fresh search rejects the unwanted release. Do not turn a show-specific
exception into a global exclusion without a separate reason and authorization.

Verify the outcome appropriate to the action:

- Queue cleanup: the target download disappears, imported files remain unchanged,
  and missing-episode monitoring stays as intended. Check another automatic refresh
  if there is a risk that client history will recreate the entry.
- Replacement acquisition: correct episode numbers and non-EXTRAS titles reach the
  downloader. Report **queued/downloading** separately from **imported/playable**.
- Import completion: check Sonarr import history, current file existence, and Plex
  indexing/playback when that is part of the requested outcome.

## Waiting, searching, and automation

Sonarr's 15-minute RSS check watches newly listed releases; it does not repeatedly
search the whole older catalog for every missing episode. A targeted episode or
season search can find an older release that waiting on RSS would not find.
Clearing a queue entry alone does not start such a search.

The existing watchdog requires successful NZBGet processing, verified imported
files, an empty/absent source, and matching observations at least an hour apart.
It leaves mapping conflicts, active jobs, leftover files, and uncertain cases for
review. Use its [runbook](sonarr-import-watchdog.md) for commands and logs; do not
expand its eligibility just to make a queue look clean.

Keep live credentials, API responses containing download URLs, original private
configuration, runtime observations, and diagnostic logs outside Git. Share the
diagnosis and tested behavior rather than raw account data. On another PC,
rediscover configuration paths, IDs, app versions, and storage roots.

## Evidence and related material

- [Sonarr v4 completion check](https://github.com/Sonarr/Sonarr/blob/v4.0.20.3014/src/NzbDrone.Core/Download/TrackedDownloads/TrackedDownloadAlreadyImported.cs)
- [Sonarr v4 queue ignore/removal behavior](https://github.com/Sonarr/Sonarr/blob/v4.0.20.3014/src/Sonarr.Api.V3/Queue/QueueController.cs#L307)
- [Sonarr FAQ: RSS and searching](https://wiki.servarr.com/sonarr/faq)
- [Matching incomplete-pack report on Reddit](https://www.reddit.com/r/sonarr/comments/1eblu6f/) — corroborating user experience, not a universal diagnosis.
- [Local Game Changer correction](download-setup.md#game-changer-regular-season-selection-correction--december-1-2026) — selection/queue correction was verified while replacement transfers were still in progress.

API semantics were reviewed against Sonarr **4.0.20.3014**. Recheck them after
significant updates; do not assume a future version or another importer is identical.
