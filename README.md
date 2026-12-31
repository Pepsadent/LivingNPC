# LivingNPC (alpha)

A small, deterministic, engine-independent C# simulation for NPC pedestrian districts. Extracted from a real game prototype's tested district behavior; the game's rendering, world geometry, character assets, plot and saves are not included. No model/API or graphics dependencies.

## What it does
- Resident-specific daily schedules (work, break, evening, home, sleep/wake).
- Hunger/fatigue-driven breaks, work time and visit counters.
- Weighted routing on a host-supplied graph; junction reservations and bounded local obstacle avoidance.
- Fixed 20 Hz simulation, independent of observer/camera; optional physical player and external blockers.
- Host-provided collision callbacks for points and segments. The demo supplies open terrain; a real host must provide both correct callbacks. Movement is in the X/Z plane.

This is a small district library, not a city-scale engine. The extracted implementation explicitly accepts 1–6 residents per district, distinct sites and names, no runtime topology edits, and mutable state intended for a single simulation thread. Do not modify the public state/arrays during a tick. The host supplies a clock hour in [0,24), increments the simulation once every 0.05 simulated seconds, and handles persistence, rendering and actual economy. No LLM dialogue, combat, save/restore, networking, trade ledger, or large-population performance guarantee is included. Physical blockage can require waiting.

## Run locally (Windows, no downloads)
Open PowerShell in this directory:
    powershell -NoProfile -File .\build.ps1
    .\build\LivingNPC.Tests.exe
    .\build\LivingNPC.Tests.exe --demo
    .\build\LivingNPC.Tests.exe --benchmark 250

The build script uses the installed .NET Framework 4.x C# compiler, builds a DLL and a separate console test executable. No NuGet dependencies. The fixtures test routing, collision rejection, daily activity and deterministic replay through two simulation days, including crossing and physical obstacle cases. The console example uses fictitious data. The optional benchmark measures per-tick CPU time over 1,920 ticks across independent four-person districts (no interactions between districts), not a 1,000-NPC shared-world simulation.

## Use in a host

A minimal open-plane example (replace both collision delegates with your actual map queries before use):

```csharp
using LivingNPC;

var graph = new DistrictGraph(
    new[] { new V(0,0,0), new V(4,0,0), new V(8,0,0), new V(12,0,0) },
    new int[,] { {0,1}, {1,2}, {2,3} },
    (point, radius) => true,
    (start, end, radius) => true);
var plan = new DistrictResidentPlan("resident-1", Job.Cook, Activity.Serve,
    0, 1, 2, 3, 1.4, 6, 21, 12, 17);
var simulation = new DistrictResidents(graph, new[] { plan });
simulation.Step(9, V.O, false, null);
```

Construct a DistrictGraph using V[] vertices, int[,] undirected edges, point-clear and segment-clear delegates. Build a DistrictResidentPlan for each resident with distinct home, workplace, break and public nodes, pace and schedule. Then create DistrictResidents and call Step(hour, playerPosition, hasPlayer, externalPeople) once per simulation tick. Read People and Entries after each tick for state and counters. Caller must keep collision callbacks stable across a replay. See tests/Checks.cs for a complete minimal example.

## Status
Early alpha, MIT licensed. No assets or private project documents are included. Test claims are limited to the exact checks in this repository; production game integration has not been changed by this extraction. Contributions, bug reports and feedback are welcome.
