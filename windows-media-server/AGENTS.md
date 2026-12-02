# Windows media server instructions

Originated at **BurgessServer**. Follow the [root instructions](../AGENTS.md) and
start with this project's [README](README.md).

- For download, queue, import, or Plex visibility problems, read
  [troubleshooting-imports.md](troubleshooting-imports.md) before choosing a repair.
- Keep repository source separate from installed apps and scheduled-task copies.
  Use the relevant runbook when deploying; source edits alone do not update tasks.
- Preserve media, client history, monitoring, and unrelated shows unless a requested
  fix specifically requires a change. Match actions to current evidence and scope.
- The [import watchdog](sonarr-import-watchdog.md) intentionally handles only a
  verified stale partial-pack case. Mapping conflicts and generic orange warnings
  must not be added to automatic cleanup without a separately validated design.
- Keep credentials, raw API/download URLs, runtime state, and logs out of Git.
