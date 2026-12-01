# ARCHITECTURE.md - CS2 Tactical FPS

## Overview
Modular, data-driven, event-oriented architecture layered over Unity 6. New feature systems live in `Assets/Scripts/<Domain>` and expose pure C# logic where possible for testability.

## Modules
- Core: economy, factions, game modes, input latency, warmup, ping, game feel, HUD layout.
- Combat: hitboxes, localized damage, armor, ballistics, grenades, breakable glass.
- Player: movement, tagging, surfaces, silent walk.
- Weapons: data-driven definitions, draw time, fire modes.
- Audio: spatial occlusion, C4 bip, fake defuse, radio callouts.
- UI: modular HUD, radial buy menu, 3D main menu.
- Multiplayer: telemetry, reconnect snapshots, matchmaking warmup.

## Event Flow
GameManager orchestrates rounds; systems are decoupled and communicate via method calls and WeaponDefinition data. Economy uses LossBonusTracker and MoneyCap. Movement uses SurfaceFriction and TaggingSystem.

## Testing
CompetitiveTestSuite validates MR12, ranking, telemetry, gunplay, scene integrity and new feature systems.