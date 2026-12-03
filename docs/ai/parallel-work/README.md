# Two AI chats working on one repository or machine

Use one task branch and one isolated working directory per simultaneous implementation writer.
Choose a shared base, agree on ownership, exchange committed checkpoints, and name one integrator.
Separate chats, forked conversations and different branch names alone do not isolate files in
one checkout. Work on the same feature can still use separate branches.

Originated at **BurgessServer**, verified from the executing computer's name on 2026-12-02.
This is repository workflow documentation, not an application or deployment procedure.
It is usable on other machines; rediscover their paths and runtime resources.

## Read first and understand the boundaries

Repository: https://github.com/So1idoSnake/AI-Projects.
Read [root AGENTS.md](../../../AGENTS.md), [AI-START-HERE.md](../../../AI-START-HERE.md),
[PROJECT_INDEX.md](../../../PROJECT_INDEX.md), [README.md](../../../README.md),
[SYNC.md](../../../SYNC.md), [PROJECT-STANDARD.md](../PROJECT-STANDARD.md), and the selected
project's README, AGENTS.md and applicable nested instructions before writing.

Three things have different jobs:

| Mechanism | What it provides |
|---|---|
| Repository instructions such as AGENTS.md | Standing agent guidance and navigation. They do not mechanically enforce filesystem isolation. |
| Per-chat assignment prompts below | This task's goal, directory, base, ownership, dependencies and authorization. Carry them explicitly between independent chats. |
| GitHub rulesets and branch protection | Enforced merge requirements when configured. Inspect the actual PR requirements; do not assume this README installs or changes them. |

Existing restrictions continue to apply. Work on non-main task branches, preserve unrelated edits,
and never merge into or push to main/master without a new explicit user instruction. Naming an
integrator does not grant merge or deployment authority. Opening a PR does not change main or
update existing task branches. A source branch change does not update an installed deployment.

Do not commit credentials, tokens, pairing databases, personal exports, saves, raw logs or other
excluded private data. Do not copy third-party installations into source control. Preserve imported
source provenance; identify later contributions separately. This workflow does not authorize changes
to branch protection, app permissions, global AI configuration, scheduled sync, installed apps,
services or scheduled tasks. Documentation work does not authorize touching running media apps
or server configuration.

## Choose the collaboration pattern

| Relationship | Workspace and branch plan | Coordination and integration |
|---|---|---|
| A. Completely separate tasks | Two task worktrees/branches from an explicitly selected stable base, usually a fetched main commit. | Separate PRs. Integrate individually when authorized; validate each against the updated target after the earlier PR lands. |
| B. Related, independently buildable tasks | Sibling task branches/worktrees from the same agreed base. Sharing a feature does not require sharing a branch. | Agree on interfaces, data formats and shared-file ownership first. If needed, make a small foundation PR for shared prerequisites, then base both tasks on its agreed checkpoint or merged result. Validate each task independently and together. |
| C. Directly dependent tasks | A commits a usable foundation checkpoint; B starts a separate task worktree from that exact commit. | Stack PRs: A targets main, B targets A. Integrate the foundation first, deliberately refresh B, inspect its new diff and validate before integration. |
| D. Tightly coupled work | When both chats repeatedly change the same functions or design decisions, use one implementation writer at a time. | The other chat researches, reviews or proposes patches without editing. For components that must ship together and cannot be validated independently, one integrator may own a temporary integration branch and a combined PR. No permanent develop/integration branch is needed for ordinary two-chat work. |
| E. Implementation plus review/research | A read-only helper needs no implementation branch. Give it an exact commit or stable diff. | Findings identify the reviewed version. If the helper starts editing source, it becomes a writer and needs an isolated workspace or an explicit, serialized handoff of the writer's workspace. |

If task overlap grows, change the ownership agreement before more edits. Do not rely on simultaneous
editing of different lines in the same file. Shared root docs, dependency manifests and lock files
need an owner too; a small shared prerequisite is often easier than resolving overlapping changes.

## Local prerequisites and initial inventory

Use an existing Git installation, a terminal, repository access and working GitHub authentication.
GitHub CLI (`gh`) is optional: commands below that use it can be performed in the GitHub PR UI
or through an authorized connector. If installing tools or configuring authentication is needed,
handle that as a separate setup task; never paste tokens into prompts or checked-in files.

Locate the real checkout with the file browser or your known workspace locations. The recorded
`C:/Github/AI-Projects` path is historical context, not proof of today's location. If there is no
checkout, clone to a new directory you own (example works in PowerShell and POSIX shells):

```sh
git clone https://github.com/So1idoSnake/AI-Projects.git AI-Projects
cd AI-Projects
```

In an existing checkout, change to its actual path first. These commands are read-only and work
in PowerShell and ordinary POSIX shells:

```sh
git rev-parse --show-toplevel
git remote -v
git branch --show-current
git rev-parse HEAD
git status --short --branch
git diff --stat
git diff --cached --stat
git ls-files --others --exclude-standard
git worktree list --porcelain
git branch -avv
```

An empty branch name means detached HEAD; record the SHA and workspace owner. Do not attach or
rename a platform-managed workspace just for naming consistency. Reuse it when it is already
isolated and belongs to this task; before committing, establish a suitable task branch using the
platform's supported workflow. Otherwise create a new worktree. Never switch, reset, clean, stash,
commit, delete or otherwise disturb another chat's checkout, even if its status is currently clean.
Registered worktrees do not reveal separate clones or all active chats: confirm ownership explicitly.

Fetch current remote heads without switching or updating another checkout's files:

```sh
git fetch origin 'refs/heads/*:refs/remotes/origin/*'
git branch -r
```

This explicit refspec also works when the clone's fetch configuration tracks only selected branches.
It updates shared remote-tracking refs, not local task branches. Coordinate Git metadata operations
if another fetch is active; retry a lock failure after it finishes, never remove its lock file.
If a remote ref was rewritten and fetch refuses, inspect that change rather than forcing an update.
Keep network operations bounded and noninteractive per SYNC.md. For example, in PowerShell:

```powershell
$env:GIT_TERMINAL_PROMPT = '0'
$env:GCM_INTERACTIVE = 'never'
git -c credential.interactive=never -c http.lowSpeedLimit=1 -c http.lowSpeedTime=30 fetch origin 'refs/heads/*:refs/remotes/origin/*'
```

Inspect open PRs and existing guidance before adding competing work:

```sh
gh pr list --repo So1idoSnake/AI-Projects --state open --limit 100
git log -5 --oneline origin/main
git ls-tree -r --name-only origin/main docs/ai
```

Also inspect local/unmerged branches relevant to the task with `git log`, `git diff` and `git grep`
against those refs. For example, replace the example branch with an actual ref from the inventory:

```sh
git diff --name-only origin/main origin/projects/example-task -- docs/ai AGENTS.md
git grep -n -i worktree origin/projects/example-task -- '*.md'
```

## Agree on a small coordination record

Put this in both assignments or an existing issue/PR; keep private runtime details out of public
GitHub content. Independent chats do not share conversation history and do not automatically see
each other's uncommitted edits. Pass updated agreements and checkpoints explicitly.

```text
Repository and machine:
Target branch and selected base SHA:
Chat A: goal, actual directory, task branch, owned paths/components:
Chat B: goal, actual directory, task branch, owned paths/components:
Shared files and their single owner:
Interface/data-format contract (names, inputs/outputs, compatibility):
Dependency order and foundation checkpoint, if any:
Runtime resources, allowed changes and single owner of each (default: none):
Validation for each task and the combined result:
Integration owner and current merge authorization:
```

An integration owner can also implement A. Keep its integration work sequential with its own
implementation work or use another task-owned isolated directory. Do not integrate in B's active
workspace or move B's branch ref while B is writing.

## Create two sibling task worktrees

These are examples, not a script to run in full on every task. Choose unused descriptive `projects/*`
names and unused sibling directories. Run from the discovered repository root. Pick the base only
after reviewing its state and agreeing that it is stable for both assignments.

PowerShell:

```powershell
$taskBase = git rev-parse origin/main
git show --no-patch --oneline $taskBase
# Record this exact SHA in both prompts before proceeding.
git worktree add --no-track -b projects/catalog-validation ../AI-Projects-catalog-validation $taskBase
git worktree add --no-track -b projects/status-documentation ../AI-Projects-status-documentation $taskBase
```

POSIX shell equivalent:

```sh
task_base=$(git rev-parse origin/main)
git show --no-patch --oneline "$task_base"
# Record this exact SHA in both prompts before proceeding.
git worktree add --no-track -b projects/catalog-validation ../AI-Projects-catalog-validation "$task_base"
git worktree add --no-track -b projects/status-documentation ../AI-Projects-status-documentation "$task_base"
```

`--no-track` avoids treating main as the task's push upstream. Publish each task to its own branch
later. Point each chat at its actual new directory and have it repeat the context checks and policy
reading there. Do not force the same branch into multiple worktrees. For a separate clone/cloud
checkout, fetch and select the same exact base there; a separate conversation is insufficient.

New worktrees contain committed tracked files at the chosen commit. They do not inherit another
checkout's uncommitted edits or ordinary ignored local configuration. Dependencies, build outputs,
environment variables and local configuration may need setup separately using the project's README.
Do not blindly copy `.env` files, secrets, databases or `local-private/`. Use distinct test resources.
Worktrees have separate HEADs and indexes but share branch refs and much Git configuration;
coordinate repository configuration changes rather than assuming those are isolated.

## Start dependent work from A's committed foundation

A first produces a usable, reviewed and validated checkpoint in its own worktree. It stages only
its owned files, commits, and supplies the full SHA, changed paths, interface contract and results.
B must not start from A's dirty working directory or an unspecified moving branch tip.

Example run from the repository root after receiving A's checkpoint. Replace the quoted placeholder
with its full commit ID; the example foundation branch is `projects/catalog-foundation`.

```sh
git show --stat 'FOUNDATION_FULL_SHA'
git worktree add --no-track -b projects/catalog-consumer ../AI-Projects-catalog-consumer 'FOUNDATION_FULL_SHA'
```

In a separate clone, A must publish first and B must fetch before this commit is available.
Verify the SHA against A's handoff. A should keep later foundation work as additive commits and
communicate when the contract changes. B deliberately incorporates an agreed new checkpoint in
its own clean workspace, revalidates and reports the new dependency. Repeated cherry-picking back
and forth is not the default synchronization method.

After publishing both branches, create ordinary PRs with explicit bases (CLI examples):

```sh
gh pr create --repo So1idoSnake/AI-Projects --head projects/catalog-foundation --base main --title 'Add catalog foundation' --body-file foundation-pr.md
gh pr create --repo So1idoSnake/AI-Projects --head projects/catalog-consumer --base projects/catalog-foundation --title 'Add catalog consumer' --body-file consumer-pr.md
```

Prepare the description files outside the source tree, or deliberately manage them as local-only
files; never accidentally stage them. Describe the dependency and checkpoint in B's PR. Ordinary
PR base selection is sufficient; this workflow does not require a stack extension or auto-rebasing.
If using platform stack automation, coordinate any automatic branch rewrites with active writers.

To refresh B while A is still open, pause B's writer, ensure its edits are committed by their owner
and its workspace is clean, fetch, and inspect the new A checkpoint. In B's workspace, a deliberate
`git merge 'NEW_FOUNDATION_FULL_SHA'` preserves history. Resolve conflicts with the file owners and
validate before committing/pushing. If anything is ambiguous, leave the operation for the owners;
do not resolve by destructive reset, automatic stash or force push.

Do not rebase a branch while another chat is actively writing to it. Rewriting a published foundation
can invalidate dependent history and reviews. Prefer additive updates; a deliberate rebase requires
all affected writers to pause and an agreed plan, not a routine coordination shortcut.

Once A is merged with separate authorization, fetch main and inspect how it was integrated.
For a history-preserving merge, B can merge the updated `origin/main` in its own clean workspace,
retarget its PR to main, inspect the remaining diff and validate. After squash/rebase merges, A's
original commits may not be ancestors of main. Pause B and choose deliberately: either merge the
updated target and resolve duplicate foundation changes, or create a fresh task branch/worktree
from the new main and transfer only B's reviewed layer once. Preserve the old branch and checkpoint
until the replacement is verified. Do not blindly replay A or repeatedly cherry-pick between tasks.

## Commit, publish and hand off

Run these in the task's own worktree. Inspect staged as well as unstaged changes; filenames below
are placeholders for exact owned paths, not permission to stage everything:

```sh
git status --short --branch
git diff --name-only
git diff
git diff --cached
git diff --check
git add -- path/to/owned-file path/to/another-owned-file
git diff --cached --name-status
git diff --cached --check
git diff --cached
git commit -m 'Describe the task change'
git rev-parse HEAD
git show --stat HEAD
```

Run the project's relevant checks before committing and record their actual results and limits.
For documentation, check changed paths, links, examples, instruction consistency and whitespace;
do not add artificial application tests or run unrelated live experiments. Avoid broad staging such
as `git add .` or `git add -A`. If a file contains mixed ownership, coordinate a split with its owner
and review selected hunks; do not commit someone else's changes to simplify the handoff.

Publish from each corresponding task directory with upstream tracking (example for the first sibling):

```sh
git push --set-upstream origin projects/catalog-validation
git rev-parse HEAD
git ls-remote --heads origin refs/heads/projects/catalog-validation
```

Compare the full hashes; a local commit alone is not successful remote publication. Missing
authentication is a blocker to report, not a reason to expose credentials or change permissions.
Use ordinary fast-forward pushes only. SYNC.md permits committed `projects/*` and `backup/*`
same-name pushes; do not change schedules or assume every new clone is included in a scheduled
sync. This README uses `projects/*` for task branches, leaving backup behavior intact.

Send a self-contained handoff to the integrator:

```text
Goal and result:
Repository / machine / actual worktree / task branch:
Base branch and full base SHA:
Full handoff commit SHA(s), in order:
Changed paths and interface changes:
Dependencies (exact foundation SHA, prerequisite PRs, pending updates):
Validation commands, outcomes and limits:
Runtime changes performed / allowed (normally none):
PR URL and exact remote head verified (or publication blocker):
Remaining risks or decisions:
Integration owner; current merge authorization:
```

## Review and integrate through PRs

For siblings, use separate PRs against main. In the PR UI choose the explicit base/head, inspect
the files and commits, and record validation. With `gh`, equivalent review commands are:

```sh
gh pr create --repo So1idoSnake/AI-Projects --head projects/catalog-validation --base main --title 'Validate catalog data' --body-file task-pr.md
gh pr view 123 --repo So1idoSnake/AI-Projects
gh pr diff 123 --repo So1idoSnake/AI-Projects
gh pr checks 123 --repo So1idoSnake/AI-Projects
```

Replace PR number 123 with the actual PR. Review a stated head SHA or saved base-to-head diff,
not files moving under an active writer. A read-only helper can use `git show 'HANDOFF_FULL_SHA'`
and `git diff 'BASE_FULL_SHA' 'HANDOFF_FULL_SHA'`. If executing tests would generate files, use an
isolated review workspace and approved test resources; keep the reviewed commit fixed.

The designated integrator verifies both remote heads and ownership, checks dependencies, and
combines foundation before consumers. Before merging anything into main, obtain the new explicit
user instruction required by repository policy. PR creation/review alone is allowed only within
the task's existing authorization. Required reviews/checks and rulesets still apply.

After an authorized first merge, fetch without switching another checkout. In the next task's
clean workspace, coordinate an update from the new target, inspect conflicts and rerun relevant
checks against it. Recheck that the PR contains only the intended task layer and that its remote
head matches the reviewed commit. The integrator validates the combined result, including shared
interfaces and project interactions; two individually passing branches are not proof of compatibility.

For inseparable components, optionally create a short-lived `projects/catalog-combined` branch in
an integrator-owned isolated workspace from the agreed target SHA. After writers hand off stable
commits, the integrator merges their task branches in dependency order, resolves shared files with
their owners, validates the whole change and opens one combined PR. Link the constituent PRs and
mark their disposition so they are not merged again. Keep this temporary branch task-scoped and
remove it only after preservation is verified. Do not introduce a permanent develop branch.

## Coordinate shared resources on BurgessServer

Git isolation covers source files, not the running machine. Before tests or authorized deployment,
record the live resource, one owner, allowed operation, timing and validation/rollback responsibility.
Serialize conflicting deployment operations even when the source branches are unrelated.

| Shared resource | Coordination required |
|---|---|
| Installed script copies and deployment directories | One deployment owner; agree source commit, destination and update window. Editing a repo copy does not update an installed copy. |
| Windows services and scheduled tasks | One owner per service/task; no concurrent registration, restart, enable/disable or schedule edits. These require explicit runtime authorization. |
| Application configuration and databases | One owner per live config/database; prefer separate test configuration and disposable databases. Coordinate migrations/backups and never use live data implicitly. |
| Ports and test resources | Reserve different ports, test accounts, queues and temporary resources. Record who starts and stops each process. |
| Output directories and logs | Use distinct task-specific paths; prevent overwrites and log rotation conflicts. Keep private/raw runtime evidence out of commits. |
| Shared root docs, manifests and dependency/lock files | Assign a single editing owner or serialize changes; agree dependency versions and regenerate lock files in a controlled step. Worktrees still require integration of overlapping edits. |

Read-only research does not grant permission to change running Plex, Sonarr or other media apps,
server settings, installed applications or machine services. Source validation should use safe local
resources as allowed by the project; otherwise report the validation limit. Separate clones and
cloud checkouts can still collide when they connect to the same remote service or database.

## Adopt this workflow in chats already working

1. Ask active writers to pause edits at an agreed boundary. Inventory each actual directory, branch
   or detached SHA, base, status, staged/unstaged/untracked changes, worktrees, PRs and runtime activity.
   Do not switch branches or stash to make the inventory look clean.
2. Identify who owns every change, including mixed edits in shared files. Preserve private and ignored
   local state through an appropriate private mechanism; do not sweep it into a source commit.
3. Agree on task boundaries, shared interfaces, integration ownership and a usable checkpoint.
   Each owner reviews and commits only their own work on a suitable non-main task branch when possible.
   Do not silently copy or commit another chat's edits, even as a convenience snapshot.
4. Create isolated task workspaces from agreed committed checkpoints. If changes are not ready to
   commit, their owner may prepare a reviewed patch containing only their changes and apply it in
   their new workspace, with explicit coordination. Verify its content and any needed untracked source
   before removing anything from the old workspace. Leave ambiguous mixed work preserved and paused
   until its owners agree on separation. Do not reset/clean the original checkout.
5. Point each chat at its actual assigned workspace. Have both reread current repository policy and
   restate base SHA, scope, dependencies and resource ownership. Existing chats may have stale context.
6. Resume only after isolation and preservation are verified. An open PR has not changed main, and
   even a merged PR does not automatically update existing local task branches. Fetch and deliberately
   refresh them with their owners before relying on integrated work.

## Ready-to-paste chat assignments

Replace every bracketed field before use. These prompts carry assignment context, not permission
to override repository restrictions. Supply handoffs explicitly between chats.

### Chat A: independent task and designated integration owner

```text
Implement [A goal] in https://github.com/So1idoSnake/AI-Projects on [verified machine].
Actual repository/worktree directory: [absolute A directory].
Task branch: projects/[A topic]. Base branch: [base]; exact base commit: [full SHA].
Use this task-owned isolated workspace, or establish it from the stated base if absent.
First verify root, branch/detached HEAD, HEAD, status, worktree ownership and task scope.
Read root AGENTS.md, AI-START-HERE.md, PROJECT_INDEX.md, README.md, SYNC.md,
docs/ai/PROJECT-STANDARD.md, docs/ai/parallel-work/README.md and relevant project instructions.
Owned files/components: [A ownership]. Chat B owns [B ownership] in [B directory/branch].
Shared files and their owner: [agreement]. Interface/data-format contract: [contract or none].
Dependencies: [none or exact prerequisite SHA/PR]. Do not assume access to B's chat context.
Allowed runtime changes: [none by default; list explicitly authorized operations/resources/owner].
Validation: [relevant checks and expected behavior]; validate combined work when handed off.
Preserve unrelated work; stage only reviewed owned changes. Record verified source provenance.
Commit and publish this task branch with upstream tracking if authorized: [publication scope].
Handoff: full base/head SHAs, changed paths, dependencies/interfaces, validation results/limits,
runtime changes, PR URL, remote-head verification and outstanding risks.
You are the designated integrator for A and B. Receive B's committed handoff and integrate in
dependency order; this role alone does not authorize merging. For now [review/open PRs only,
unless a separate explicit merge instruction is supplied]. Never push/merge main/master without
new explicit authorization. No deployment, service/schedule/config changes beyond the list above.
Do the implementation; do not stop at recommendations.
```

### Chat B: independent or related task

```text
Implement [B goal] in https://github.com/So1idoSnake/AI-Projects on [verified machine].
Actual repository/worktree directory: [absolute B directory], isolated from A's [A directory].
Task branch: projects/[B topic]. Base branch: [base]; exact base commit: [full SHA].
Relationship to A: [independent / related but independently buildable].
Use this task-owned isolated workspace, or establish it from the stated base if absent.
First verify root, branch/detached HEAD, HEAD, status, worktree ownership and task scope.
Read root AGENTS.md, AI-START-HERE.md, PROJECT_INDEX.md, README.md, SYNC.md,
docs/ai/PROJECT-STANDARD.md, docs/ai/parallel-work/README.md and relevant project instructions.
Owned files/components: [B ownership]. A owns [A ownership]; shared files/owner: [agreement].
Shared interfaces/data formats: [contract or none]; agree changes before implementing them.
Dependencies: [none / small shared prerequisite with exact SHA and PR].
Allowed runtime changes: [none by default; explicit operations/resources and single owner].
Validation: [B checks and expected behavior, plus compatibility checks for related tasks].
Preserve unrelated work, stage only reviewed task changes and record verified source provenance.
Commit and publish projects/[B topic] with upstream tracking if authorized: [publication scope].
Open a separate PR against [target branch]. Handoff to [Chat A/designated integrator]: full base
and head SHAs, changed paths, dependencies/interfaces, validation results/limits, runtime changes,
PR URL, verified remote head and remaining risks. Do not assume A can see uncommitted edits.
[Integrator] combines the changes. Never push/merge main/master without new explicit authorization.
Do not modify A's workspace or deploy/change services, schedules or config beyond the allowed list.
Complete the implementation and handoff; do not stop at recommendations.
```

### Chat B: dependent on A's committed checkpoint

```text
Implement [dependent B goal] in https://github.com/So1idoSnake/AI-Projects on [verified machine].
Actual B worktree directory: [absolute isolated B directory]. Task branch: projects/[B topic].
Foundation branch: projects/[A topic]; exact usable foundation checkpoint: [full A commit SHA].
Foundation PR: [URL]; eventual target: [main or other agreed target].
Verify A's handoff and commit availability (fetch if in a separate clone); start B from that exact
commit in its own workspace. Do not copy A's uncommitted files or change A's workspace/branch.
First establish actual root, branch/detached HEAD, HEAD, status, ownership and task scope.
Read root AGENTS.md, AI-START-HERE.md, PROJECT_INDEX.md, README.md, SYNC.md,
docs/ai/PROJECT-STANDARD.md, docs/ai/parallel-work/README.md and relevant project instructions.
B owns [paths/components]. A owns [foundation paths]. Shared files/owner: [agreement].
Required interface/data-format contract: [contract]. Other dependencies: [exact SHAs/PRs or none].
Allowed runtime changes: [none by default; explicit operations/resources/owner].
Validation: [foundation compatibility and B checks, expected results and combined checks].
If A changes, request a committed checkpoint and refresh deliberately in your clean workspace.
Never rebase an actively written branch or use repeated cherry-picks as routine synchronization.
Preserve unrelated edits, stage only reviewed B changes and record verified source provenance.
Commit/publish B with upstream tracking if authorized: [publication scope]. Open B's PR targeting
projects/[A topic]; A's PR targets [main]. Foundation integrates first when separately authorized.
Handoff to [integrator]: full foundation and B SHAs, changed paths, contracts, dependency order,
validation results/limits, runtime changes, PR URL, remote-head verification and remaining risks.
[Integrator] owns integration and deliberate refresh/retarget after A merges. Never push/merge
main/master without new explicit authorization. No deployment or machine changes beyond the list.
Complete B and its handoff; do not stop at recommendations.
```

### Read-only reviewer

```text
Review [goal/questions] in https://github.com/So1idoSnake/AI-Projects.
Machine and actual repository directory: [machine/path]. Implementation owner: [chat/person].
Stable review target: [full head SHA], compared with [full base SHA]; PR: [URL or none].
Read root AGENTS.md, AI-START-HERE.md, docs/ai/parallel-work/README.md and applicable project
instructions. Verify repository and commit identities. Use committed content or the stated diff;
do not review moving working files as if they were the stated commit.
Scope: [paths/interfaces/questions]. Dependencies/contracts: [details or none].
Do not edit, stage, commit, switch branches or change runtime resources. No deployment or merge.
Validation allowed: [read-only inspection; any separately isolated checks and test resources].
Return findings with severity, path/location, reviewed SHA, evidence and suggested correction;
state validation limits and unresolved questions. Send results to [integrator/writer].
If implementation becomes necessary, hand back a proposal or first arrange an isolated writer
workspace or explicit serialized ownership handoff. A reviewer role is not implementation authority.
```

### Integrator receiving both handoffs

```text
Coordinate [combined goal] in https://github.com/So1idoSnake/AI-Projects on [verified machine].
Actual integrator workspace: [absolute isolated directory]; branch: projects/[integration topic
or owned A task]. Selected base branch/full SHA: [base / full SHA].
Read root AGENTS.md, AI-START-HERE.md, PROJECT_INDEX.md, README.md, SYNC.md,
docs/ai/PROJECT-STANDARD.md, docs/ai/parallel-work/README.md and applicable project instructions.
Verify actual root, branch/detached HEAD, status, base and ownership before writing.
A handoff: [branch, exact head SHA, PR, changed paths, dependencies, validation and limits].
B handoff: [branch, exact head SHA, PR, changed paths, dependencies, validation and limits].
Owned integration files/components: [scope]. Shared interfaces/files and owners: [agreement].
Dependency order: [independent order or foundation A then consumer B].
Allowed runtime changes: [none by default; explicit authorized resources/operations/owners].
Validate [combined checks/expected outcomes]; review remote heads and PR bases against handoffs.
Preserve unrelated work. Do not rewrite or move branches being actively written. Coordinate
conflicts with owners and stage only reviewed integration changes. Record source provenance.
For independent tasks keep separate PRs; for dependent tasks integrate foundation first, then
deliberately refresh/retarget B and revalidate. For inseparable components use a temporary combined
branch/PR only if agreed: [yes/no and ownership]. An open PR has not changed the target branch.
Current authority: [review/open PRs only, or quote the separate explicit merge instruction].
Never push/merge main/master without that new explicit authorization. Do not change deployments,
services, schedules, app/server config, permissions or protection beyond explicit allowed scope.
Return reviewed/combined SHAs, changed paths, dependency order, validation evidence/limits,
PR URLs and publication status. Clean up only task-owned workspaces after verifying preservation.
```

## Clean up only preserved, task-owned work

Wait until the owner has stopped writing and the task is integrated or intentionally retained in
a verified durable location. Inspect status, untracked and ignored files; a clean tracked status
alone does not protect ignored local configuration. Save necessary private state privately.
Do not remove someone else's workspace or rely on an unverified push.

Example, from the repository root rather than inside the worktree being removed:

```sh
git -C ../AI-Projects-catalog-validation status --short --untracked-files=all
git -C ../AI-Projects-catalog-validation ls-files --others --ignored --exclude-standard
gh pr view 123 --repo So1idoSnake/AI-Projects --json state,mergedAt,mergeCommit,headRefOid
git fetch origin 'refs/heads/*:refs/remotes/origin/*'
git diff origin/main projects/catalog-validation -- path/to/owned-file
git merge-base --is-ancestor projects/catalog-validation origin/main
```

Inspect the PR state, merged commit and resulting task changes; a diff can include subsequent
edits, so review those deliberately too. For a history-preserving merge, the last command must
exit 0 before using the branch-deletion example. PowerShell exposes the exit code in `$LASTEXITCODE`;
POSIX shells expose it in `$?`. Stop if integration/preservation is uncertain.

Only after the ownership, clean-worktree, private-state and preservation checks above:

```sh
git worktree remove ../AI-Projects-catalog-validation
git branch -d projects/catalog-validation
```

This shows deletion of an actually integrated branch whose ancestry has been verified. Never use
`--force` to remove a dirty worktree. After squash/rebase merges, the original branch may not pass
the ancestry check or `git branch -d`, despite a merged PR. Verify the PR state and resulting
changes instead of claiming the original commits are ancestors. Retain the branch when safe
deletion is uncertain; do not automatically escalate to `-D`. Remote branch deletion is optional
and should wait until no dependent PR/workspace needs it and the owner agrees. Platform-managed
workspaces should be cleaned up through their platform's supported lifecycle.

## Upstream references

- [Git worktree manual](https://git-scm.com/docs/git-worktree): separate working trees, shared refs/configuration and removal safeguards.
- [GitHub flow](https://docs.github.com/en/get-started/using-github/github-flow): focused branches and review through PRs.
- [About stacked pull requests](https://docs.github.com/en/pull-requests/get-started/about-stacked-prs): foundation and dependent PR bases.
- [VS Code: Work with agents in worktrees](https://code.visualstudio.com/docs/agents/run/worktrees): platform-managed agent workspace isolation.
- [Git HTTP configuration](https://git-scm.com/docs/git-config#Documentation/git-config.txt-httplowSpeedLimit): stalled-transfer limits for noninteractive network commands.
- [GitHub CLI PR commands](https://cli.github.com/manual/gh_pr): optional command-line PR creation and review.

The local policy and ownership rules above apply regardless of which editor, AI chat or Git client
performs the work. No extension, permanent integration branch or machine configuration change is
required to adopt this workflow.
