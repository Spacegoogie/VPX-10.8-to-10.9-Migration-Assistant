# VPXVRC Tool / VPX Migration Assistant

**Version 0.28 beta**

0.28: covers all the standard folders. Now also copies pinmame samples, altsound into pinmame/altsound, Serum .cRZ files, PuP packs (pupvideos), PinUP Popper media (medias), user/VPReg.stg, referenced scripts, POV files, UltraDMD/FlexDMD folders, and loose backglass/ini/pov files sitting in the Tables folder. New option: add screenres.txt to each table folder to stop the VPX 10.9 warning. Paths too long for Windows (260 limit) are flagged at scan time. Copy only, preview first, existing files never replaced.

Download: green **Code** button above, then **Download ZIP**. Extract it and run `Start.cmd`.

A Windows helper for moving a Visual Pinball X collection from the 10.8 shared-folder layout to the 10.9 per-table folder layout.

In 10.8, ROMs, nvram, cfg, color files and more lived once in a shared VPinMAME folder. In 10.9, each table folder carries its own files: `pinmame/roms`, `pinmame/nvram`, `pinmame/cfg`, `vni/<rom>`, `serum/<rom>`, `pinmame/altsound`, `pinmame/samples`, `pupvideos`, `medias`, `music`, `user`, `scripts`.

This tool scans your table folders, shows you exactly what it found, and copies only what is missing into each table folder. Originals stay in place. Existing files are never replaced.

## How it works

1. Extract the downloaded zip to a new folder and run `Start.cmd`. It compiles locally with the Windows .NET Framework compiler and launches.
2. Point it at your Tables folder and your shared VPinMAME folder.
3. Click **Scan folders**. Scanning changes nothing.
4. Tables split into two groups: **NEEDS DOING** and **WHAT'S ALREADY THERE**. No labels on the tables, just the two groups.
5. Click any table to preview what would be added. Green means new. Right-click or double-click any item to open its location in Explorer.
6. Check the tables you want, click **Review copy**, read the confirmation, then copy.

## Safety rules

- Scanning changes nothing.
- Existing files are never replaced, moved or deleted. Originals stay in place.
- Only checked tables can change, and only after review. Highlighting a table does not select it.
- A backup of shared PinMAME can be made before copying. It is on by default.
- Close VPX before copying.
- If the script does not clearly identify a game, no files are guessed for that table.
- FlexDMD and other display identifiers are not ROM names and never trigger a missing-ROM warning. Only the PinMAME Controller's game name counts.
- **Flag missing ROMs** is off by default. Turn it on before scanning if you want a note when a ROM is not found in the folders searched. The ROM check itself stays, because the tool needs the game name to find the right cfg, nvram, color and altsound files.

## Notes

- Color files: `.pal`/`.vni` go to `vni/<rom>`, Serum `.cROMc`/`.cRZ` files go to `serum/<rom>`. The old shared `altcolor` folder is read as a source. Color files already in `pinmame/altcolor` count as done.
- This is a beta. Scan first, look at the preview, and try one table before copying everything.

By Spacegoogie / VPXVRC. VPX in VR: https://youtube.com/@VPXVRC and https://reddit.com/r/VPXVRC
