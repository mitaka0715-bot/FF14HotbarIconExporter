# FF14 Hotbar Icon Exporter

Dalamud plugin that exports FINAL FANTASY XIV hotbar and catalog icons as PNG files for use with FF14 PC Shortcut Pad.

## Features

- Export standard hotbar icons.
- Export cross hotbar icons.
- Export currently visible Action List icons.
- Export currently visible Macro Icon window icons.
- Export fallback icon catalogs from game data, including actions, emotes, items, mounts, minions, job icons, and common menu icons.
- Save catalog names in Japanese by default.
- Choose a custom output folder, or use the default FF14 PC Shortcut Pad icon folder.
- Keep exported icons organized in folders so FF14 PC Shortcut Pad can browse them by type.

## Output Folder

The default PNG output folder is:

```text
Documents\FF14PcShortcutPad\icons
```

Typical folders include:

```text
icons\action_menu
icons\actions
icons\common
icons\cross
icons\emotes
icons\general_actions
icons\hotbar
icons\items
icons\job_icons
icons\macro_icons
icons\minions
icons\mounts
icons\role_actions
```

## Commands

```text
/fficonexport
```

Opens the exporter window.

## Install

Add this custom Dalamud repository:

```text
https://raw.githubusercontent.com/mitaka0715-bot/FF14HotbarIconExporter/main/repo.json
```

Then install `FF14 Hotbar Icon Exporter` from the Dalamud plugin installer.

## Usage

1. Open FF14 and log into a character.
2. Run `/fficonexport`.
3. Choose what to export.
4. Use the exported folder as the icon folder in FF14 PC Shortcut Pad.
5. Change the output folder in the exporter window if you want to save icons somewhere else.

## Notes

- Large catalog exports can create many PNG files and may take a little time.
- The default button restores `Documents\FF14PcShortcutPad\icons`.
- Existing PNG files are skipped, so repeated exports are faster and avoid overwriting your current icon set.
- This plugin only exports image files. It does not change FF14 hotbars or FF14 PC Shortcut Pad settings.
