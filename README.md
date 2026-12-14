# VPX 10.8 to 10.9 Migration Assistant
### Spacegoogie • Windows x64 • 0.2 beta

Bring shared PinMAME files into individual VPX 10.9 table folders. Preview every proposed path before copying. The app reads local files and has no network client, updater, telemetry or game downloads.

## First run

1. Extract the ZIP and open VPX-Migration-Assistant.exe. Use a normal Windows account with write access to your table folders. The executable is unsigned. The C# source is included for review. Run Build.cmd to compile locally with the 64-bit .NET Framework compiler.
2. Choose the parent Tables folder, the shared emulator folder containing roms, and optionally your shared Music folder. The paths shown at startup are examples. Close VPX before copying.
3. Click **Scan folders**. Newest folders appear first. Click a row to inspect paths. Save a text report to keep the whole preview, including skipped loose files. Reports include local paths. Redact them before sharing.
4. Tick one **Ready** row, click **Copy selected**, then confirm. Save the results before scanning again. Play the table, exit and reopen it. Confirm which files loaded before changing any shared folders.
5. For a batch, filter by table, game ID, ROM or status. **Select ready** selects only visible Ready rows. Filtering clears hidden selections. Re-scan after adding tables. There is no background service or permanent inventory.

## Reading the results

- **Ready** means at least one file can be added. It does not certify that the table will play.
- **Folders** means only empty standard directories are missing. Tick these manually if wanted.
- **Current** means the scan has no new actions. Existing file contents are not audited.
- **Review** blocks automatic copying for this table. The preview can still show tentative matches.
- **Steps** counts folders and files. **MB** estimates extra storage. Each table gets its own copies.

## Optional backup

Tick the checkbox at the bottom before copying to save a separate copy of the entire selected shared VPinMAME directory. Choose a separate local drive or folder outside all three inputs. Close VPX first and leave the source unchanged. A large library may take significant time and disk space. Each copied file is SHA-256 verified. If the backup fails, table copying stops and a partial backup may remain marked .incomplete. Save the results report for the path.

The original stays in place in either mode. This backup covers the files and directories under the selected shared emulator folder only. It excludes external music, table folders, registry settings and other locations. It is not a full system snapshot. The program never uninstalls VPinMAME or upgrades the VPX player.

## Scope

Place one .vpx file in each direct child of Tables. Loose tables, nested collections, .vpz packages, multi-table folders, linked folders, external script overrides and tables without an unambiguous supported game ID need individual attention. The tool reads GameStg/GameData through Windows structured storage and never runs table scripts.

The preview uses static game names, PinMAME indicators, shared VPMAlias.txt and alias.txt mappings, and local pinmame/alias.txt. It checks for a nonempty ZIP by name. It does not validate the ROM version, contents or rights. Use your own files.

Matching files can include game ZIPs, game-specific CFG and NVRAM, selected AltSound formats, Serum and PAL/VNI files, and simple literal PlayMusic paths. Aliased state and packs are matched by requested ID to keep variants separate. Dynamic references, PAC colorizations, VPMU, PuP packs, custom scripts and other special setups may require manual work. This utility does not install VPX or plugins, move tables, download ROMs, repair existing aliases or modify table scripts.

## Safety and testing

Keep a separate backup. Existing destinations are skipped. New files are staged beside the destination and verified before being renamed. Copies use SHA-256 and generated aliases are compared as text. A failed batch can leave verified files and partial temporary files in place. Save the report and review the affected table before retrying.

Built for Windows x64 with .NET Framework 4.8. Beta tests covered read-only collection scanning, isolated copy and repeat runs, literal backslash errors in aliases and a Spike 2 table. Different installations may use different layouts. Please report issues with the VPX build, anonymized paths, expected action and actual result. Do not attach ROMs or game files.

Independent community project by Spacegoogie. Thanks to all VPX contributors.
