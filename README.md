# Localization Framework

BepInEx mod for the game Peripeteia. Shows the game's texts in another language. A language is a folder with text files, so anyone can translate without programming.

**Download:** [Localization Framework on ModDB](https://www.moddb.com/games/peripeteia/addons/peripeteia-localization-framework)

See [README.txt](README.txt) for the full guide, settings and changelog.

Comes with German, French, Italian, Spanish, Polish, Ukrainian, Brazilian Portuguese, Russian, Japanese, Simplified Chinese and Korean (menus, prompts, items, implants, diary, notes, and the conversations, remarks, people, things, signs and screens of all levels). The game stays English until you click the flag on the main menu and choose another language. How to make your own translation is in [README.txt](README.txt).

## Credits

The language files contain the game's own texts. These belong to the developers of Peripeteia and are **not** covered by the CC BY 4.0 license.

The letters added to the menus come from the font M PLUS 1p by The M+ Project Authors (SIL Open Font License, see the `Fonts` folder).

## Install

Requires BepInEx 6 bleeding edge build 793 (`BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip` from https://builds.bepinex.dev/projects/bepinex_be). BepInEx 5 and the Mono versions don't work: the game is IL2CPP.

Put `LocalizationFramework.dll` and the folders `Languages` and `Fonts` into `Peripeteia\BepInEx\plugins\LocalizationFramework\`.

## Building

```
dotnet build -c Release -p:GameDir="C:\path\to\Peripeteia"
```

The game folder must have BepInEx installed and started once (for the `BepInEx\interop` assemblies). The build copies the mod into `BepInEx\plugins\LocalizationFramework`.

## License

Copyright (c) 2026 SkyKi. [Creative Commons Attribution 4.0 International](https://creativecommons.org/licenses/by/4.0/) (CC BY 4.0): you may use, change and share it, as long as you credit SkyKi, link the license and say if you changed it. This covers the code; for the rest see Credits.
