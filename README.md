# bb_mods_manager

A command-line tool for Bloodborne mods used with
[Lantern Engine](https://github.com/Awakenchan/LanternEngine). It lets you use several mods
that change the same files, and cleans your saves after you remove a mod.

**Status:** both commands are tested in the game, with one pair of mods.

- `merge`: combine several mods that change the same files into one mod.
- `clean_save`: remove items left in a save by an uninstalled mod.

## Requirements

- Windows
- .NET 10 SDK, only to build the program
- The files of the original game
- Lantern Engine, for `clean_save`

## Set up

Copy `config.example.json` to `config.json` in the project folder and write your paths in
it, with double backslashes. Git ignores `config.json`.
- `game`: the `dvdroot_ps4` folder of the original game.
- `engine`: the Lantern Engine folder, which contains `mods.json`. Only `clean_save` needs
  it.

Then build the program in the project folder:

```powershell
dotnet publish src/BbModsManager.Cli
```

This creates `publish\bb_mods_manager.exe`, which runs without .NET installed, and copies
`config.json` next to it. The program reads that copy, so to change a path later, edit it
there or build again. You can move the two files together to another folder.

The examples below run in the `publish` folder.

## Merge mods

In PowerShell:

```powershell
.\bb_mods_manager.exe merge --mod "C:\path\to\Top mod" --mod "C:\path\to\Lowest mod" --out "C:\path\to\folder"
```

In Ubuntu on Windows (WSL):

```bash
./bb_mods_manager.exe merge --mod 'C:\path\to\Top mod' --mod 'C:\path\to\Lowest mod' --out 'C:\path\to\folder'
```

In Ubuntu, keep the Windows form of the paths and the single quotes. The program does not
run on Linux without Windows.

Give `--mod` once per mod, from the top to the lowest. Each folder must contain
`dvdroot_ps4`, or game folders such as `param`. Use `--dry_run` instead of `--out` to see
only the report, without writing anything.

The result is one mod that contains everything from the others, in a new folder called
`all_merged_mods` inside the `--out` folder. To use it, move `all_merged_mods` into the
`mods` folder of Lantern Engine, enable it and disable the mods it replaces. The program
does not change `mods.json`.

- Params are merged by row and field, and texts by ID, compared with the original game.
- When mods change the same thing in different ways, the lowest one wins and the report
  lists the conflict.
- Other files cannot be merged: the lowest mod that changes the file wins.
- Files that are not part of the game, such as readmes, are left out and listed.
- The report lists new items without a name in some language. The game shows them as
  `?GoodsName?`.
- Patches are not merged. Enable the ones your mods need in Lantern Engine.
- The `--out` folder must exist, outside the original game and the source mods. An existing
  `all_merged_mods` is never overwritten: move or delete it before merging again.
- Every file is read back and checked after writing.

## Remove leftover items from a save

Close the game and Lantern Engine, then run the command.

In PowerShell:

```powershell
.\bb_mods_manager.exe clean_save --save userdata0000
```

In Ubuntu on Windows (WSL):

```bash
./bb_mods_manager.exe clean_save --save userdata0000
```

The saves are `userdata0000` to `userdata0009`, one per character. The command lists the
items in the inventory and storage that do not exist in the game with the mods enabled
now, and asks which ones to remove. Press Enter to remove none, or add `--dry_run` to see
only the list.

Before a change, the whole `savedata` folder is copied to `user\save_backup_<date and time>`
in the Lantern Engine folder, and the copy is checked. To undo the change, close the game
and Lantern Engine and copy `savedata` from there back into `user`.

- Items of a mod that is still enabled are not listed. Disable the mod or the mods loader
  first, or look for certain items with `--id 198610`, once per item.
- The mods loader switch is read from `%APPDATA%\Lantern Engine\settings.json`, and the
  switch of each mod from `mods.json`. Neither file is changed.
- Only goods are checked, such as consumables and key items, not weapons, armor or gems.
- An item that is also used in another part of the save is not removed.
- The game keeps its own copy of each save, such as `backup0000`. The program does not
  change it, but warns if it still has the removed items.

## Build and test

Run these in the project folder:

```powershell
dotnet build
dotnet test
```

Some tests need copies of real game files in `testdata`, which are not included. Without
them, those tests are skipped.

## Uninstall

To stop using a merged mod, disable it in Lantern Engine, delete its folder and enable the
original mods again. To remove the program, delete the project folder. It does not change
any game file or source mod.

## Tested versions

Bloodborne 1.09 (CUSA03173) with Lantern Engine 0.9.43:
- `merge`: tested in a short session with Normal Amount of Grinding 1.1 and Hunter's
  Tempest 2.0.1. The changes of both mods work.
- `clean_save`: tested by removing the three items of Hunter's Tempest from a save, with
  mods turned off. The items are gone and the save works.

Hunter's Tempest makes rain only while you carry its item Rain-awaiting Arcane Remnant,
sold in the messengers' shop.

## License

Copyright (C) 2026 Jonas Salvalaggio

This program is free software under the [GNU General Public License](LICENSE), version 3
or later. It comes without any warranty. If you publish a program based on this code, you
must share its source code under the same license.

The license covers only the code of this project, not game files, mods or merged mods.

This project was written with AI assistance (Claude Code).
