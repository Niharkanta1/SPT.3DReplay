# Forge page

## Form

| Field | Value |
|---|---|
| Name | Outrider 3D Replay |
| Mod GUID | `com.deadwolf.outrider3dreplay` |
| Teaser | Watch your raids again in the browser, on a map or in 3D: every bot, every shot and every kill, on maps scanned from the game. |
| Category | Tools, or the closest one on the Forge |
| Source code | https://github.com/Niharkanta1/SPT.3DReplay |
| License | MIT |
| Version | 1.0.0 |
| SPT version | `~5.0.0` |
| Fika | Records on the host or solo. Not tested in a full Fika raid yet |
| Dependencies | None |

## Description

Paste everything below this line.

---

# Outrider 3D Replay

Who shot you, and from where? Open your last raid in the browser and watch it again, on a map from above or in 3D. Turn the camera, follow a bot, jump from kill to kill.

It works **on its own** and records raids itself. If you also use **Outrider**, you also see what it made each bot do, and the character and skill of each bot.

**This is the first full release.** Please report what looks wrong.

## Features

- **2D:** a map from above with all floors, with a timeline of what each bot did, a heatmap, exits, minefields and sniper zones
- **3D:** maps with buildings, rooms, trees and floors, made from scans of the game
- Names of buildings, streets, shops and landmarks, more of them as you zoom in
- Switch between 2D and 3D at any moment
- Players, PMCs, scavs, bosses and guards, with simple names or their names in the game
- Shots, deaths and a kill list. Click a kill to see its last seconds
- Show one floor, all floors, or the outside. Figures behind walls shine through
- Follow anybody, and change the playback speed
- Level, gear and skills of each bot, and what it was doing
- A list of all raids, to filter by player (profile) and map, where you can delete the ones you no longer want
- **Bug report:** one click saves a raid with its reports, logs, settings and mod versions as one zip file, for reporting errors of Outrider or of this mod. IP addresses, your Windows user name and names of players are taken out

## Maps

All 13 maps, each in 2D and in 3D:

| Map | Levels | Named places | Area in metres | Good to know |
|---|---:|---:|---|---|
| Customs | 12 | 23 | 1,121 x 841 |  |
| Factory | 4 | 9 | 244 x 244 | Day and night |
| Ground Zero | 12 | 8 | 410 x 546 | With the underground garage |
| Icebreaker | 5 | 9 | 198 x 264 |  |
| Interchange | 5 | 31 | 914 x 914 |  |
| The Lab | 3 | 35 | 380 x 380 |  |
| Labyrinth | 1 | 11 | 126 x 126 | Some thin walls are missing |
| Lighthouse | 12 | 17 | 1,248 x 1,665 |  |
| Reserve | 12 | 16 | 677 x 677 | With the bunkers |
| Shoreline | 12 | 18 | 1,602 x 1,201 | The upper floors of the resort are incomplete |
| Streets of Tarkov | 12 | 44 | 685 x 685 |  |
| Terminal | 1 | 10 | 942 x 942 | Closed in SPT by default. `openTerminal` in the server settings of Outrider unlocks it |
| Woods | 5 | 18 | 1,397 x 1,397 |  |

## How the maps were made

Every map was measured inside the game: photos from above, heights, walls, doors and water, level by level. The mod's own tools turned these scans into the pictures for 2D and the rooms, walls and trees for 3D. No map picture or model comes from another mod or website. The buildings on the pictures are Escape from Tarkov's own, as the game draws them.

## Requirements

- SPT 5.0
- A current browser, with WebGL for 3D
- No other mods. Outrider and Fika are optional

## Installation

1. Close the game and the server.
2. Extract the archive into your SPT folder. Two folders are added:
   - `BepInEx\plugins\Outrider3dReplay`
   - `SPT_Runtime\user\mods\Outrider3dReplay`
3. Fika headless: also copy `BepInEx\plugins\Outrider3dReplay` into the headless folder.
4. Start the server, then the game, and play a raid.

**To remove it,** delete those two folders. Its recordings are in `BepInEx\Outrider3dReplay\recordings`.

## Watch a raid

While the SPT server runs, open its page, `https://127.0.0.1:6969`, and choose **Outrider 3D Replay**, or go straight to `https://127.0.0.1:6969/outrider3dreplay`. The browser warns about the certificate, because the SPT server makes its own.

Choose **2D** or **3D** next to a raid. In 3D:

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
- The mod's own recorder is new and has had little testing

## How to report a bug

Do this **before you start the game again**, because the next start replaces the log.

1. Open `https://127.0.0.1:6969/outrider3dreplay` on the computer that runs the server.
2. Open the raid and go to the moment where the problem shows.
3. Press **Bug report**. You get one zip file with the recording, the reports, the log, the settings and your mod versions.
4. Post the zip and say what you expected and what happened instead.

The zip takes IP addresses, your Windows user name and the names of players out. Look through it anyway, because other mods can write anything into the log.

**If the page does not open or the raid is missing from the list,** send these instead:

- `BepInEx\LogOutput.log`
- the newest recording from `BepInEx\Outrider3dReplay\recordings`, if there is one
- what the browser shows, as a screenshot

**Please also write:** the map, the time in the raid, 2D or 3D, your browser, and whether you play solo, as Fika host or with a headless client.

**Before you post a log:** with Fika it can contain your public IP address, and it may show your Windows user name. Search for both and remove them.

Post it on [GitHub](https://github.com/Niharkanta1/SPT.3DReplay/issues), one report per problem, or in the comments on this page.

A bot that behaves oddly belongs to [Outrider](https://github.com/Niharkanta1/SPT.Outrider/issues), a wrong map picture belongs here.

## Privacy

Nothing is sent over the internet. All recordings stay on your computer.
