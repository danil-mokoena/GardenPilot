# GardenPilot — privacy and security

**No network, no telemetry.** GardenPilot never opens a connection, never sends anything anywhere and has no update or analytics endpoint. The seed and intercross data from ffxivgardening.com are bundled in the plugin.

**What it reads from the client.**
- Item names and icons (seeds, crops, topsoil) and how many you carry.
- The garden patches around you: the bed objects, and each bed's seed and growth stage from the client's housing memory.
- The texts of the gardening menus, in the client's own language, to recognise the options.
- Your position, only to know whether a patch is in reach and to stop care if you move away.

It never reads character names, chat, account or content identifiers.

**What it stores.** Only in its own Dalamud configuration file: your settings, the seeds you marked as owned, and the garden journal (per patch and bed: crop, planting time, last care, ready flag, "keep as parent", expected cross). The patch key is made of territory, ward, plot and house id; nothing about the character.

**What it does in the game.** Only when you press *Care now* / *Plant in the garden*, use `/gardenpilot care`, or another plugin calls `GardenPilot.StartCare`:
- targets one bed of a patch in reach and opens its menu, like a click;
- picks exactly one gardening option (Tend, Harvest or Plant Seeds), confirms the game's own Yes/No for that action, advances the bed's talk window;
- in the planting window, selects the seed and topsoil from your bags and plants;
- with vnavmesh installed, walks to a known patch on the current map when another plugin asks for care.

- optionally (on by default) sows the same seed again right after a harvest, with topsoil from your bags;
- optionally (off by default) chooses "Fertilize Crop" and uses Fish Meal from your bags on crops still growing.

It checks the bed number in each menu's title before acting, waits for one step at a time with timeouts, and stops (saying why) on combat, loading, mounting, cutscenes, moving away, unknown menus or windows that are not its own. It never uses "Remove Crop" and never buys anything.

**Checks.** `build.ps1` runs the tests and a privacy audit of the source and the compiled binaries (no network, file, process, registry, native or dynamic-loading APIs, no account identifiers, every text translated).
