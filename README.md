# CS2 Mirage Prototype (Unity 6 CLI)

A functional 3D tactical FPS prototype inspired by **Counter-Strike 2**, built 100% procedurally via **Unity 6 CLI** with zero paid external assets.

## Features
- **Procedural `de_mirage` Map** (`Assets/Scripts/Editor/AutoSceneBuilder.cs`): CT Spawn, Ticket, A Site (Triple, Firebox, Default, Tetris, Stairs, Jungle, Palace), Mid (Window/Sniper's Nest, Connector, Short/Catwalk), B Site (B Apps, Van, Pillar, Bench, Market), procedural PNG textures, pergolas, and Moroccan skyline.
- **Tactical Movement & Bhopping** (`PlayerMovement.cs`): Source-style `GroundAccelerate`, crisp counter-strafing, true `AirAccelerate` air-strafing, jump buffering, optional Scroll-Wheel-Down bhop, crouch, silent walk, and live `u/s` speedometer.
- **Weapons, Spray & Karambit** (`WeaponController.cs`, `WeaponData.cs`, `WeaponSkinManager.cs`): Glock-18, Desert Eagle, M4A4, AK-47 (spray pattern), AWP (2-stage scope + hipfire inaccuracy), procedural curved **Karambit** with finger-ring spin (`3` / `F`), 6 procedural CS2 skins, bullet tracers, procedural audio (`AudioClip.Create`), weapon dropping (`G`), and floor pickups (`E`).
- **Bomb Defusal Gamemode** (`GameManager.cs`, `PlantedBomb.cs`, `BotAI.cs`): Terrorist C4 carrier plants at Site A or B, 40s beeping fuse with blast damage, Hold `[E]` / `[X]` 5s defuse with progress bar, Freeze Time, economy (`$800` start, kill/round rewards), Buy Menu (`B` + hotkeys `1–5`), Top Scoreboard, Hold `[TAB]` Full Scoreboard, and Top-Down Mirage Radar.
- **Settings, Editable Keybinds & Cross-Platform Support**: Graphics settings, live Crosshair Editor, `cl_showfps`, Left-Handed Viewmodel, persistent editable Keybinds, **Xbox One Controller** (gameplay + `XboxMenuNavigator`), and **Mobile Touch Controls**.

## Build via Unity CLI
### 1. Generate Scene & Prefabs
```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath . -executeMethod AutoSceneBuilder.BuildAndSaveScene -logFile build.log
```

### 2. Build PC (Windows 64-bit)
```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath . -buildTarget Win64 -buildWindows64Player "Builds\CS2Prototype.exe" -logFile player_build.log
```

### 3. Build Xbox One UWP `.msix` / `.appx` (Developer Mode)
Double-click `build_xbox_appx.bat` or run:
```powershell
.\build_xbox_appx.ps1
```
