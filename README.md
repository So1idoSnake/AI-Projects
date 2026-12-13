# AI Projects

Source code, tools, automations, and rebuild notes for projects created with AI assistance across PCs.

**AI assistants: read [AI-START-HERE.md](AI-START-HERE.md) first.**
The root [AGENTS.md](AGENTS.md) points to the same shared standards.
For two chats working together, use the [parallel-work README](docs/ai/parallel-work/README.md)
for local setup commands, ownership, dependent tasks, review and copy-paste prompts.

Future additions should be code projects and their supporting material, not general chat summaries.
The existing research/history folders below are retained from the initial import.

Start with [REBUILD.md](REBUILD.md), [PROJECT_INDEX.md](PROJECT_INDEX.md), [SHARING.md](SHARING.md), and [SYNC.md](SYNC.md).
Each project has a README and AGENTS.md. A folder may contain research or a runbook rather than a completed application; its README identifies that distinction.

## To do

Planned projects and unfinished work. Keep this list current as work progresses.
When a project is completed, remove its pending row, retain its link in the project
inventory below, and record completion and verification in its README and PROJECT_INDEX.md.

| Project | Status | Next step |
|---|---|---|
| [PC Recomps](PC-Recomps/README.md) | To do | Set up The Bourne Conspiracy (Xbox 360 recomp); use [RecompLauncher](https://recomplauncher.com/) as the main discovery source |
| Pokémon ROM hacks <!-- Originated at BurgessServer --> | To do | Start with [FireRed: Rocket Edition](https://github.com/colonelsalt/Rocket-Edition) (GBA) for Kanto from Team Rocket’s side. Try [Emerald Legacy](https://github.com/cRz-Shadows/Pokemon_Emerald_Legacy) (GBA) for Ruby’s Hoenn with its Gen III feel, [Storm Silver](https://gbatemp.net/threads/pokemon-sacred-gold-storm-silver.327567/) (DS) for tougher SoulSilver gyms and all 493 Pokémon, or [Blaze Black / Volt White](https://gbatemp.net/threads/pokemon-blaze-black-pokemon-volt-white.286850/) (DS) to explore Unova with all 649 Pokémon available. |

## Project inventory

| Project | Purpose |
|---|---|
| [PC Recomps](PC-Recomps/README.md) | To do: PC recomp setup, starting with The Bourne Conspiracy; [main source](https://recomplauncher.com/) |
| [Windows media server](windows-media-server/README.md) | Originated at BurgessServer: Windows setup, download routing, watchdog, private app access and configuration backups |
| [Display-Switcher](Display-Switcher/README.md) | C# display controller, RTSS caps, Sunshine integration |
| [Windows-App-Startup](Windows-App-Startup/README.md) | Reusable sign-in shortcuts for ChatGPT, Xbox, Gemini |
| [AutoHDRForceTouch](AutoHDRForceTouch/README.md) | Original touch-friendly C# Auto HDR utility, source, tests and icon tooling |
| [RetroBat-Configuration](RetroBat-Configuration/README.md) | Handheld setup notes, custom shader selectors and PE inspection tool |
| [SplinterCell-Mods](SplinterCell-Mods/README.md) | Steam mod references and original Xbox Double Agent recomp setup, with verification limits |
| [Sunshine-Streaming](Sunshine-Streaming/README.md) | Host setup, prep/undo recovery and streaming findings |
| [Townfall-Mods](Townfall-Mods/README.md) | Installation recipe, configuration and mod provenance |
| [Hogwarts-Save-Migration](Hogwarts-Save-Migration/README.md) | Steam/Xbox migration attempts and unresolved manual slots |
| [Game-History-Inventory](Game-History-Inventory/README.md) | Collection methodology and private evidence handoff |
| [Gemini-Memory-Import](Gemini-Memory-Import/README.md) | Export review and memory-import context |
| [Windows-Diagnostics](Windows-Diagnostics/README.md) | Controller radio, headset and crash investigations |
| [Display-HDR-Research](Display-HDR-Research/README.md) | TV/soundbar EDID and Dolby Vision research |
| [AI-App-Configuration](AI-App-Configuration/README.md) | Historical Codex configuration troubleshooting |
| [Windows-Personalization](Windows-Personalization/README.md) | Xbox-green accent reference and original edited wallpapers |

Imported 2026-11-20. Runtime deployments remain in their original installed locations.
The pre-monitor baseline is commit 149d2a2. Nothing here implicitly installs, launches, restores, or updates the PC.

Handheld work added November 21, 2026: preserve original code/assets and useful
setup references; document third-party installations without storing downloaded
packages, generated executables or every machine file. See the
[import record](docs/ai/HANDHELD-IMPORT.md).
