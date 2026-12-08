# Rainbow Islands (C# / MonoGame)

This repository contains some recovered source code I was playing around with *MANY* years ago attempting
to replicate Rainbow Islands arcade game in C#/MonoGame. It has been updated to compile with .NET 8.0+ SDK,
however don't expect miracles- it is incomplete and a bit of a glitchy mess. It was based on what information
I could recover at the time about the Amiga port and the original arcade ROM from looking at the MAME source
code.

Some videos I posted ages ago showing it running in an earlier form

https://www.youtube.com/watch?v=l195Bx5y97o

https://www.youtube.com/watch?v=TsPxcwZ0im0

![screenshot.png](screenshot.png)

## Controls

| Action | Keys |
|---|---|
| Jump | `Space` |
| Rainbow | `Left Control` |
| Start | `1` |
| Insert Coin | `5` |
| Exit | `Escape` |

## Project Structure

```text
rainbow/
├── Program.cs                      # Entry point
├── Core/                           # Fixed clock, input, camera, math, sprite sheets, bitmap font
├── Data/                           # Level 1 stage tiles, spawn streams, tile graphics, physics tables
├── Entities/                       # Player, RainbowArc/System, Collectibles, Level 1 Enemies
├── Rendering/                      # AtlasRegistry, TileMapRenderer, EntityRenderer, HudAndScreenRenderer
├── Simulation/                     # Headless deterministic 60 Hz GameSimulation
├── Systems/                        # GameStateMachine, StageController, RewardSystem
├── World/                          # TileMap, LevelBuilder, LevelData, RisingWaterState
├── Assets/Data/                    # Binary ROM lookup tables, tilemaps, and stage stream data
├── Assets/Textures/                # Trimmed atlas.json and Level 1 PNG sprite sheets
```
