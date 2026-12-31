# Outrider 3D Replay

Records your SPT raids and shows them again in the browser: on a flat map seen from above (2D) or on 3D maps scanned in the game.
A mod for SPT 5.0 by DeadW0Lf, with a client part that records and a server part with the pages.

It works alone. With Outrider installed, recordings also say what Outrider made each bot do, and its character and skill. While
Outrider's own diagnostic recorder is on ("Record decisions"), this mod does not record the raid a second time and shows that recording.

## The goal

After a raid you should be able to answer three questions: who shot me, from where, and what were the others doing? That helps players to learn from a
raid, and it shows people who work on bots what the bots really did. So the mod

- records by itself, without another mod and without a button to remember
- shows the same moment on a flat map and in 3D
- keeps everything on your computer
- packs a raid for a bug report with one click

## Use

Open `https://127.0.0.1:6969/outrider3dreplay` while the server runs, or the card on the server's control page, and choose **2D** or
**3D**. Each page has a link to the other one, which goes on at the same moment with the same person.

The 2D page has a realistic map with all floors, a kill list, a timeline of what each bot did, a heatmap, and exits,
minefields and sniper zones. Drag to move, use the wheel to zoom.

Both pages name buildings, streets and landmarks ("Names of places", "Places"); smaller names appear when you zoom in. They lie in
`maps/<map>/labels.json`, copied from `labels` in the project PaperMaps.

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

- Maps: all 13, see [Maps](#maps). On Labyrinth some thin walls are missing.
- All walls have the same height, windows do not show, and high towers are cut off.
- Bots far away are recorded every few seconds, so they may walk through walls.
- Raids can be selected and deleted in the list, only on the computer of the server (`deleteRaidsFromOtherComputers` in `config.json`).
  It deletes old recordings of Outrider too.

## Raids with a headless client

Your game and the headless client both record, so the raid is in the list twice. The recording of the headless client knows more: what each
bot does, its squad and its character. For that, name its folder in `moreGameFolders`.

## Reporting an error

**Bug report** in the list and on both pages saves one zip file: the recording, Outrider's report, the game log and settings (also of a
headless client named in `moreGameFolders`), problems from the server log, and the versions of all mods. On the 2D and 3D pages it also
notes the moment you are looking at, so go to the place where the error shows first. Make it before you start the game again, because
the game then replaces its log.

IP addresses, the names of your computer and Windows user, and names of real players are taken out. Look through the file before
you post it, because other mods can write anything into the log. It works only in a browser on the computer of the server.

## Maps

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

A map keeps at most 12 levels, at the heights that fit most of its buildings.

## How it works

1. **Record.** The client part writes down where everybody is, who shoots and who dies, as one line of JSON per event. Near bots are written
   often, distant ones every few seconds. After the raid the file is compressed.
2. **Serve.** The server part lists the recordings, reads them and hands them to the browser together with the files of the map.
3. **Show.** The pages are plain HTML and JavaScript without any library. The 2D page draws with SVG over a picture. The 3D page builds
   the world from the measured data with WebGL.

## How the maps are made

Everything comes from measurements inside the game, not from other maps, mods or websites:

1. **Scan.** Outrider, in a build with its developer options, scans a map (Ctrl+F11). It takes photos from straight above, outside and level by
   level, and measures heights, walls, doors and water with the game's own collision.
2. **Pictures.** The drawing tool of [Paper Maps](https://github.com/Niharkanta1/SPT.PaperMaps) evens out the photos, draws the walls in and turns
   autumn colours green.
3. **3D model.** The same tool works out ground, buildings, rooms, walls, furniture, stairs and trees. It stores grids of numbers, not
   meshes: the page builds the shapes when you open it.
4. **Pack.** Heights are stored as differences to the place beside them, and floors only where they differ from the outside. That takes about
   a tenth of the space and loses nothing; every file is unpacked and compared before the large one goes.
5. **Names.** Places were looked up on community maps and set by hand. Nothing was copied from those maps.

Icons and figures were drawn for this mod. The buildings and textures in the photos belong to Escape from Tarkov and its makers; the licence
of this mod covers its own code and drawings.

## Layout

| Folder | Content |
|---|---|
| `src/RaidReplay.Core` | Reads recordings; the pages are in `web` (`flat.html` is 2D; `replay.html`, `scene.js` and `replay.js` are 3D) |
| `src/RaidReplay.Server` | The server mod with the pages |
| `src/RaidReplay.Plugin` | The client part, which records raids into `BepInEx/Outrider3dReplay/recordings` |
| `src/RaidReplay.Tool` | `RaidReplay.Tool <recording> maps <page.html>`: one raid as a single file that works without the server |
| `src/RaidReplay.Tests` | Tests |
| `maps/<map>` | Realistic pictures for 2D and 3D, and the 3D model, made by `get-map.ps1 <map>` from the project PaperMaps |

`deploy.ps1` tests and builds; with `-Install` it also copies the mod into the game, its server and the headless client.

`build-release.bat` builds both parts and makes `dist/Outrider3dReplay-<version>.zip`.

## Licence

[MIT](LICENSE)
