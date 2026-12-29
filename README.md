# Outrider 3D Replay

Watch your SPT raids again in 3D, in the browser, on maps scanned in the game. A server mod for SPT 5.0 by DeadW0Lf.

It works alone: its client part records raids. When Outrider is installed and its Blackbox records a raid, this mod does not record it
too and shows the recording of Outrider, which also says what each bot was doing.

## Use

Open `https://127.0.0.1:6969/outrider3dreplay` while the server runs, or the card on the server's control page, and choose a raid.

| Input | What it does |
|---|---|
| Drag | Turn |
| Right button or Shift and drag, WASD | Move |
| Wheel | Zoom |
| Click on somebody | Choose them |
| Space | Play or pause |
| Left and right arrow | 10 seconds back or on |
| F | Follow the chosen one |

"Show" selects the floor of the chosen one, one floor, all floors, or the outside. Figures behind walls shine through; those on a higher
floor than the one shown are pale. A cross is a death. Click a kill to see its last 5 seconds.

## Good to know

- Maps with a 3D model: all except Labyrinth, which shows only the tracks.
- All walls have the same height, windows do not show, and high towers are cut off.
- Bots far away are recorded every few seconds, so they may walk through walls.
- Recordings of Outrider do not say which person killed somebody. With one player it is "You", with several "A player".
- Raids can be selected and deleted in the list, only on the computer of the server (`deleteRaidsFromOtherComputers` in `config.json`). Raids that
  Outrider recorded then disappear from its page too.

## Layout

| Folder | Content |
|---|---|
| `src/RaidReplay.Core` | Reads recordings; the pages are in `web` (`scene.js` draws, `replay.js` is the player) |
| `src/RaidReplay.Server` | The server mod with the pages |
| `src/RaidReplay.Plugin` | The client part, which records raids into `BepInEx/Outrider3dReplay/recordings` |
| `src/RaidReplay.Tool` | `RaidReplay.Tool <recording> maps <page.html>`: one raid as a single file that works without the server |
| `src/RaidReplay.Tests` | Tests |
| `maps/<map>` | Scanned pictures and 3D model, made by `get-map.ps1 <map>` from the project PaperMaps |

`deploy.ps1` tests and builds; with `-Install` it also copies the mod into the game and the server.

`build-release.bat` builds both parts and makes `dist/Outrider3dReplay-<version>.zip`.

## Licence

[MIT](LICENSE)
