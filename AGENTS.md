# Repository instructions

Start with AI-START-HERE.md, then PROJECT_INDEX.md and the selected project's README/AGENTS.md.
Use docs/ai/PROJECT-STANDARD.md for project structure and README expectations.
This is a repository for code and related artifacts the user creates, not a chat-summary archive.
For backups, preserve code/scripts and original assets created during the work.
For third-party tools/mods and machine configuration, a README with sources and what was done
is sufficient; do not bulk-copy downloads, installations or every file.
Existing research/history folders remain as imported; do not add one folder per conversation.
Keep actual source/build/config/test files accessible, with backups clearly separated.
Commit task changes on a non-main branch; read-only tasks require no commit.
Never modify or merge into main/master unless
the user specifically changes that instruction. Preserve unrelated user changes.
Use this repository as the source location. Installed programs and services are separate deployments.
A request to organize or back up projects does not authorize running installers, changing startup,
restarting services, applying EDID overrides, modifying saves, or switching displays.
Preserve provenance: existing source, extracted historical commands, new reusable adaptations,
third-party software, private data, and unverified research are different things.
Never infer success from an old command's exit code or from a copied binary.
Do not commit local-private/, credentials, pairing databases, raw personal exports, game saves,
crash dumps, or raw account history. No push is implied by a local commit.
Keep hardware/app IDs configurable in new work. Never hardcode versioned WindowsApps paths.
Do not run archived startup scripts or replay historical session commands automatically.
Use each project's current documentation for hardware-specific state and pending implementation.

## To-do maintenance

Whenever project work changes its status, update the root README's To do section,
the project's README and PROJECT_INDEX.md in the same change. Keep remaining work
and blockers accurate. When the requested project scope is completed and verified,
remove its row from the pending To do section, retain its project-inventory link,
and record the completion date, result and verification limits in the project README
and PROJECT_INDEX.md. Completing a planning/documentation task alone does not complete
a pending installation or implementation project. Preserve source-system provenance.

This maintenance guidance originated at BurgessServer on 2026-12-04.

## Concurrent work

Follow [the parallel-work README](docs/ai/parallel-work/README.md) for setup, coordination and prompts.
Before editing, establish the actual repository root, branch or detached HEAD, base commit,
working-tree state and task scope. Use one branch per task, not permanent branches per chat.
Each simultaneous implementation writer needs an isolated directory: a worktree, separate clone,
or isolated cloud checkout. Reuse an appropriate platform-managed isolated workspace; do not
create a redundant worktree. A separate chat/fork or different branch names in one checkout
do not provide filesystem isolation.
Agree on shared files, interfaces, dependencies and one integration owner before implementation.
Independent chats do not share conversation context or automatically see uncommitted work.
Stage only this task's reviewed changes. Hand off committed changes
with commit IDs, changed paths, dependencies and validation results. The designated integrator
combines changes in dependency order and validates the combined result.
Branches/worktrees do not isolate installed services, configuration, databases, ports or other
machine resources: assign one owner per shared live resource and serialize conflicting deployments.
Existing authorization, privacy, deployment and main/master restrictions still apply.
