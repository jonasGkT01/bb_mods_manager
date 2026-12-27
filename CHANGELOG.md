# Changelog

## 2026-12-27

- The license is now the GNU GPL, version 3 or later, instead of MIT.

## 2026-12-26

- `clean_save` now also checks the mods loader switch of Lantern Engine. Before, with the
  loader off, it could still count a mod as enabled and list none of its items. When it
  finds no items while a mod is enabled, it now says so.
- The merged mod is now always called `all_merged_mods`, and `--out` is the folder where it
  is created.
- Names now use `_` instead of `-`: `clean_save`, `--dry_run` and `save_backup_<date and time>`.
- `dotnet publish` now builds one `bb_mods_manager.exe` that runs without .NET installed.
  The program reads `config.json` from its own folder.
- `clean-save` can now remove the listed items, after a checked backup of all the saves. It
  refuses to run while the game or Lantern Engine is open. `--dry-run` only lists.
- Added `clean-save`, which lists the items in a save that no longer exist in the game. It
  does not change the save. `config.json` now also has the Lantern Engine path.
- `merge --out` writes the merged mod to a new folder and checks every file.
- Added `merge --dry-run`, which reports what merging mods would give, without writing
  anything. The path of the original game is read from `config.json`.
- Added the rules that merge params by row and field, and texts by ID, with tests. When
  mods change the same thing differently, the lowest one wins and the conflict is
  recorded. The program does not use them yet.
- Added reading and writing of FMG game texts, with tests. The program does not use them
  yet.
- Added reading and writing of params, with tests. The program does not use them yet.
- Added reading and writing of DCX files and BND4 archives, with tests. The program does
  not use them yet.
- Added the empty solution: core library, command-line program and tests. The program
  shows its name and version.
