# Hangar Presets

A Nuclear Option mod that adds a panel to the aircraft selection screen for saving loadouts as named presets.

![Hovering over a preset shows what is in it](images/presets.jpg)

Adds the panel on the right. Here the mouse is over the preset *12x AGM-48*, which shows what is in it.

- Each aircraft has its own presets.
- Load, rename, overwrite or delete them. The mod asks before it overwrites or deletes anything.
- Sort them into categories and subcategories by dragging. Double-click a preset to load it.
- Hover over a preset to see what is in it, and anything that can't be used right now: missing mods, mission restrictions or things that aren't available.
- If part of a preset can't be loaded, everything else is equipped and you are told what was left out.
- Weapon lists are widened so that long names aren't cut off.

Presets are saved in `BepInEx\config\HangarPresets\presets.json`.

## Multiplayer

Only you need it. It fills in the same menu you would use by hand, so the server's own rules still apply.

## Other mods

Works with Split Pylons: presets remember what is on the left and on the right.

## Installing

Install it with [NOMM](https://github.com/Combat787/NuclearOptionModManager), or by hand:

1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (the `win_x64` download, 5.4 or newer) into the Nuclear Option folder.
2. Put `HangarPresets.dll` from the [latest release](../../releases/latest) in `BepInEx\plugins\HangarPresets`.

Made for Nuclear Option 0.35 (tested on 0.35.4).

## Building

Needs the .NET SDK, 6 or newer.

```
dotnet build -c Release -p:GameDir="C:\path\to\Nuclear Option"
```

Add `-t:Install` to copy the result into the game. Without `GameDir`, Steam's usual folder is used.

## AI assistance

This mod is AI-assisted. The code and this page were written by an AI (Claude) at the direction of the author, who came up with the features and tried them in the game.

## License

[MIT](LICENSE)
