<p align="center"><img src="src/GardenPilot/Assets/logo.png" alt="GardenPilot sprout under the guiding star" width="140" /></p>
<h1 align="center">GardenPilot</h1>
<p align="center"><strong>Plant the plan. Harvest the rare.</strong><br />By Mokoena</p>
<p align="center"><a href="#installation">Installation</a> · <a href="SECURITY.md">Privacy &amp; security</a> · <a href="https://github.com/danil-mokoena/GardenPilot/releases">Releases</a></p>

GardenPilot is an independent Dalamud plugin for FFXIV gardening. Pick the seed you want and it works out the chain of intercrosses from the seeds you can get, plants it, tends and harvests your garden and flowerpots, all drawn on screen. Sister plugin of FatePilot: same look, themes and build/validation pipeline.

**Version:** 0.7.1 · **Dalamud API:** 15 · **Build:** .NET 10 / C# · `/gardenpilot`

## Installation

1. In game, open Dalamud's settings: `/xlsettings` → **Experimental** → **Custom Plugin Repositories**.
2. Add `https://raw.githubusercontent.com/danil-mokoena/GardenPilot/main/pluginmaster.json`, tick it and save.
3. Open `/xlplugins`, search for **GardenPilot** and install it. Open it with `/gardenpilot`.

Optional: [vnavmesh](https://github.com/awgil/ffxiv_navmesh) lets GardenPilot walk to your garden when another plugin (FatePilot) asks for care.

## Fixed in 0.7.1

- **Harvesting is now opt-in and off by default.** In game, Care now harvested a ripe crossbreed parent that had not been marked yet. Care now only tends unless **Harvest ripe crops** is turned on (Garden page → Automatic care); beds marked as parents are never harvested either way. Replanting only applies when harvesting is on. FatePilot's care requests follow the same setting.

## New in 0.7.0

- **Numbers over the garden.** Select any crop and every bed of that patch shows its number and a coloured pin: green healthy or ready, yellow needs care, blue kept as a parent (never harvested), red probably dead, grey empty. Optionally always on (Garden page → Numbers in the garden). The bed GardenPilot is working on pulses.
- **Same colours on the Garden page.** Colours come from GardenPilot's journal; care done by hand while GardenPilot is not open is not seen yet, so a crop tended that way can show yellow (or red after two days).

## Fixed in 0.6.3

- **Houses with two or more garden patches.** The Garden page crashed ("An item with the same key has already been added") because both patches reported the same number to the game. Each patch is now identified by its placed furniture, so every patch has its own card and record. Records saved by 0.6.0–0.6.2 for that house were mixing beds from both patches; they are dropped and rebuilt from what the game shows.
- **Right patch, right bed.** When the game does not give each patch its own number, GardenPilot learns it from the first garden menu it opens there ("Nth Bed, Nth Patch"); from then on every menu must name both the bed and the patch it expects, or nothing is done. A bed opened by mistake is closed untouched.

## Fixed in 0.6.2

- **Layout on narrower windows.** Plan steps show their details on their own line (they no longer wrap letter by letter), the bed layout moves below the steps when the window is too narrow for both, the planting order is a small table, and the Seeds page's "Used for" column fits its icons.
- **About page** now matches FatePilot's: the cat portrait and the Ko-fi button (the only link GardenPilot opens, reviewed by the privacy audit).

## New in 0.6.1 — Diagnostics

- **Diagnostics page** for the first in-game tests: the raw readings (bed objects and their ids, each bed's data, nearby housing objects that could be pots, the last bed menu read), a **Test without acting** button that opens a bed's menu, reads it and closes it with Quit, and **Copy report** to share what GardenPilot sees. The report holds no character or account data.

## New in 0.6

- **Six languages**, like FatePilot: English, 日本語, Deutsch, Français, Português (Brasil), Español. Auto follows the client language.
- First public release on GitHub. Experimental: not yet tested in game.

## New in 0.5 — everything else from ffxivgardening.com

- **How many seeds to gather.** Say how many target seeds you want; each step shows rounds, seeds of each parent and days, from the best Thanalan topsoil in your bags (89/71/50%) and whether the pair has two results. The summary lists the starting seeds for the whole plan; the timeline uses the sized days.
- **Used for.** Every crop shows what the client's own recipes make with it (minions, furniture, food, chocobo feed), in the planner and on the Seeds page.
- **Dead crosses.** 120 pairs that never crossed in community tests: listed in the guide and avoided by the planner.
- **Topsoil gathering.** Every topsoil with effect, mining spot, how many you carry and a live Eorzea clock counting down to the grade 3 unspoiled nodes (5:00, 6:00, 19:00 ET).

## New in 0.4 — flowerpots

- **Flowerpots tab.** Riviera, Glade and Oasis flowerpots drawn with their flower, petals in the colour it will have, the pomace still needed (ticked when applied) and a colour guide. Pick a colour per pot and care applies the missing pomace, one dose per visit; Fish Meal only after the colour is set.
- **Replant soil.** Thanalan first (crossing) or Shroud first (bigger harvests, except Blood Pepper, Broombush, Glazenut, Jute, Thavnairian Onion); pots always Shroud.
- **Better numbers** from ffxivgardening.com: Thanalan grade 3/2/1 ≈ 89/71/50% intercross chance; the ~63-minute readiness check; ready crops never wither.

## New in 0.3

- Replant after harvest (on by default) and Fish Meal on growing crops (off by default). Never "Remove Crop".

## New in 0.2 — the garden, cared for and drawn

- **Garden page.** Every patch drawn as the game lays it out (8 beds clockwise from the top left), each bed with its crop, a growth ring and a colour: green fine, orange tend soon, red about to wilt, gold ready. Hover a bed for planting time, expected harvest, last care and expected cross; right click keeps a crossbreed parent from being harvested.
- **Care now.** Tends every bed in reach and harvests what is ready, one bed at a time through the game's own menus. The menu texts come from the client in its own language; the bed named in each menu's title is checked before acting. Stops instead of guessing (wrong bed, out of reach, combat, moving away), and the status always says why.
- **Plant a plan step.** From the planner, "Plant in the garden" sows a cross on a Deluxe patch: parent A on the corners, parent B on the edges, with the best Thanalan topsoil in your bags. Each bed is checked afterwards.
- **Planner as an infographic.** Generations as columns, seeds as round game icons, curved arrows into each cross, efficiency badges, a red dot when a pair can give another seed, and a day-by-day timeline.
- **Journal and deadlines.** Wilt deadlines follow the last care (24/36/48 h by seed); crops planted out of sight show "unknown deadline" until tended once.
- **For FatePilot (IPC, version 1).** `GardenPilot.ApiVersion`, `NextDeadline` (UTC; now when a harvest is ready), `ReadyCount`, `Summary`, `StartCare` (walks to the patch with vnavmesh when on the same map), `IsBusy`, `Status`, `Stop`.
- Commands: `/gardenpilot`, `/gardenpilot care`, `/gardenpilot stop`, `/gardenpilot status`.

Untested in game so far: the client structures and menu texts were checked against the installed game data, but the care routine has only run against a simulated garden.

## Features (0.1)

- **Planner.** Choose a target (e.g. Thavnairian Onion). GardenPilot finds the fewest generations of crosses; among equal plans it prefers pairs with a single possible result, shorter growing time and higher efficiency. Each step shows both parents, the result, the alternate result when a pair has two, the days to wait and the site's efficiency score.
- **Bed layout and planting order.** A drawing of the 8-bed patch for each cross: parent A on the corners, parent B on the edges, numbered planting order. Planted around the ring like this, 7 of 8 beds cross. The simulation follows the game's partner priority: right, down, up, left.
- **Seeds.** Every seed with type, grow/wilt time, where to get it, how many you carry, and the best crossing pairs. Seeds kept elsewhere (retainers) can be marked as available.
- **Planning only, for now.** 0.1 reads item names, icons and inventory counts from the client and does not act in the game yet; garden care (tending, harvesting) is planned, under the same policy as FatePilot. Never any network access or telemetry.
- **Languages.** English, 日本語, Deutsch, Français, Português (Brasil) and Español, like FatePilot; Auto follows the client language; seed names always follow the client language.

## Data

Seed facts and the full intercross table (107 seeds, 2,793 pairs) come from [ffxivgardening.com](https://www.ffxivgardening.com/) — the seed list and every seed's "Confirmed crosses" table — and are bundled in `src/GardenPilot.Core/Data/`. A pair can have two possible results (the site's primary and alternate cross); the plan always says so.

## Build

```powershell
.\build.ps1 -Dotnet <path-to-dotnet> -ValidateOnly
```

Builds the plugin, runs the local tests, the privacy audit (no network, files, links, native code or account identifiers) and the translation coverage check. Without `-ValidateOnly` it also packages `artifacts/GardenPilot-<version>-plugin.zip`. The logo is drawn by `make-logo.ps1`.
