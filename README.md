# Goblins on Your Windows

A tiny goblin colony that lives on your real Windows desktop. Goblins climb your open windows to mine gold
while heroes parachute in to destroy your dungeon's heart. Your windows are the level: move, shake or
minimize them to fight back.

![Goblins and heroes, with a window edge shown as a white line](docs/screenshot.png)

## Play

1. Download the zip from the releases page and extract it to its own folder.
2. Run `GoblinsOnYourWindows.exe`. Nothing needs installing. It needs 64-bit Windows and is developed on Windows 11.
3. Un-maximize a window or two so your goblins have somewhere to climb.

The program isn't code-signed, so Windows may warn you the first time you run it.

## How it works

- **Protect the heart.** Heroes arrive every 40 seconds, with a boss every fifth wave. The panel shows who is coming next,
  and calling them early earns extra gold.
- **Choose rewards.** Each boss you beat lets you pick one of three upgrades for the rest of the game.
- **Goblins** mine, carry gold and fight on their own. They level up by defeating heroes.
- **Use your windows.** Minimize one to drop the heroes on it, or shake it sideways to throw them off.
- **Drag things.** Throw goblins and bombs, and place crossbows on windows.
- **Working?** Set heroes to come only when called, pause, or shrink the panel.

| Buy | What it does |
|---|---|
| Goblin | Mines gold and fights |
| Crossbow | Shoots heroes in range |
| Burrow | Room for 3 more goblins |
| Barracks | Goblins hit harder |
| Bomb | Throw it at heroes |
| Spikes | Hurt heroes who walk over them |

Monitors placed side by side form one long dungeon. Monitors above or below are not used.

## Privacy

The game reads the position, size and type of open windows, and whether each has a title but not what
it says. It never reads window contents and never connects to the internet. Progress is saved in `save.json`
next to the program, or in `%LOCALAPPDATA%\GoblinsOnYourWindows` if that folder is read-only.

## Build

Needs the .NET 11 SDK on Windows.

```powershell
dotnet build -c Release -o build
.\build\GoblinsOnYourWindows.exe
```

To run every test and make the release zip:

```powershell
powershell -ExecutionPolicy Bypass -File .\release.ps1
```

| File | Contents |
|---|---|
| `World.cs` | Rules, prices and difficulty |
| `Sprites.cs`, `Sounds.cs` | Pixel art and sound effects |
| `Views.cs` | Creature windows and control panel |
| `Native.cs` | Reading windows and monitors |
| `SelfTest.cs`, `LiveTest.cs` | Tests |

## Licence

[MIT](LICENSE.txt). The packaged game also contains the .NET runtime, copyright (c) .NET Foundation and
Contributors, under the same MIT terms.
