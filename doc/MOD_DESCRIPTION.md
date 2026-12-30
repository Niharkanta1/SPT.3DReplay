# Forge page

## Form

| Field | Value |
|---|---|
| Name | Outrider 3D Replay |
| Mod GUID | `com.deadwolf.outrider3dreplay` |
| Teaser | Watch your raids again in 3D in the browser: every bot, every shot and every kill, on 3D maps scanned from the game. |
| Category | Tools, or the closest one on the Forge |
| Source code | https://github.com/Niharkanta1/SPT.3DReplay |
| License | MIT |
| Version | 0.5.5 |
| SPT version | `~5.0.0` |
| Fika | Records on the host or solo. Not tested in a full Fika raid yet |
| Dependencies | None |

## Description

Paste everything below this line.

---

# Outrider 3D Replay

Who shot you, and from where? Open your last raid in the browser and watch it again in 3D. Turn the camera, follow a bot, jump from kill to kill.

It works **on its own** and records raids itself. If you also use **Outrider**, it shows Outrider's recordings, with more about each bot.

**This is an early version (0.x).** Please report what looks wrong.

## Features

- 3D maps with buildings, rooms, trees and floors, made from scans of the game
- Players, PMCs, scavs, bosses and guards, with simple names or their names in the game
- Shots, deaths and a kill list. Click a kill to see its last seconds
- Show one floor, all floors, or the outside. Figures behind walls shine through
- Follow anybody, and change the playback speed
- Skills of each bot. With Outrider's recordings also level, gear and what the bot was doing
- A list of all raids, where you can delete the ones you no longer want

## Maps

Customs, Factory, Ground Zero, Icebreaker, Interchange, The Lab, Lighthouse, Reserve, Shoreline, Streets of Tarkov, Terminal and Woods. Labyrinth shows only the tracks.

## Requirements

- SPT 5.0
- A current browser with WebGL
- No other mods. Outrider and Fika are optional

## Installation

1. Close the game and the server.
2. Extract the archive into your SPT folder. Two folders are added:
   - `BepInEx\plugins\Outrider3dReplay`
   - `SPT_Runtime\user\mods\Outrider3dReplay`
3. Start the server, then the game, and play a raid.

**To remove it,** delete those two folders. Its recordings are in `BepInEx\Outrider3dReplay\recordings`.

## Watch a raid

While the SPT server runs, open its page, `https://127.0.0.1:6969`, and choose **Outrider 3D Replay**, or go straight to `https://127.0.0.1:6969/outrider3dreplay`. The browser warns about the certificate, because the SPT server makes its own.

| Input | Action |
|---|---|
| Drag | Turn |
| Right button and drag, or WASD | Move |
| Wheel | Zoom |
| Click on somebody | Choose them |
| Space | Play or pause |
| Left, Right | 10 seconds back or on |
| N | Next kill |
| F | Follow the chosen one |
| H | Hide the panels |

## Settings

- **F12, DeadW0Lf-Outrider3dReplay:** switch recording off, or choose how many recordings to keep (30)
- **`SPT_Runtime\user\mods\Outrider3dReplay\config.json`:** more folders with recordings, such as a headless client, and who may delete raids. By default only the computer of the server may

## Known limits

- All walls have the same height, windows are not shown, and high towers are cut off
- Bots far away are recorded only every few seconds, so they may seem to walk through walls
- The mod's own recorder has had little testing. Most raids so far were recorded by Outrider
- Deleting a raid that Outrider recorded removes it from Outrider's page too

## Reporting a problem

Send me `BepInEx\LogOutput.log` and the recording of the raid, with the map and what you saw.

## Privacy

Nothing is sent over the internet. All recordings stay on your computer.
