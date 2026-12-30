# Outrider 3D Replay

Records your SPT raids and shows them again in the browser: on a flat map seen from above (2D) or on 3D maps scanned in the game.
A mod for SPT 5.0 by DeadW0Lf, with a client part that records and a server part with the pages.

It works alone. With Outrider installed, recordings also say what Outrider made each bot do, and its character and skill. While
Outrider's own diagnostic recorder is on ("Record decisions"), this mod does not record the raid a second time and shows that recording.

## Use

Open `https://127.0.0.1:6969/outrider3dreplay` while the server runs, or the card on the server's control page, and choose **2D** or
**3D**. Each page has a link to the other one, which goes on at the same moment with the same person.

The 2D page has a realistic and a paper map with all floors, a kill list, a timeline of what each bot did, a heatmap, and exits,
minefields and sniper zones. Drag to move, use the wheel to zoom.

In 3D:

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

- Maps: all except Labyrinth, which shows only the tracks.
- All walls have the same height, windows do not show, and high towers are cut off.
- Bots far away are recorded every few seconds, so they may walk through walls.
- Raids can be selected and deleted in the list, only on the computer of the server (`deleteRaidsFromOtherComputers` in `config.json`).
  It deletes old recordings of Outrider too.

## Layout

| Folder | Content |
|---|---|
| `src/RaidReplay.Core` | Reads recordings; the pages are in `web` (`flat.html` is 2D; `replay.html`, `scene.js` and `replay.js` are 3D) |
| `src/RaidReplay.Server` | The server mod with the pages |
| `src/RaidReplay.Plugin` | The client part, which records raids into `BepInEx/Outrider3dReplay/recordings` |
| `src/RaidReplay.Tool` | `RaidReplay.Tool <recording> maps <page.html>`: one raid as a single file that works without the server |
| `src/RaidReplay.Tests` | Tests |
| `maps/<map>` | Realistic pictures for 2D and 3D, and the 3D model, made by `get-map.ps1 <map>` from the project PaperMaps |
| `maps-paper/<map>` | The same map drawn on paper, for 2D |

`deploy.ps1` tests and builds; with `-Install` it also copies the mod into the game, its server and the headless client.

`build-release.bat` builds both parts and makes `dist/Outrider3dReplay-<version>.zip`.

## Licence

[MIT](LICENSE)
