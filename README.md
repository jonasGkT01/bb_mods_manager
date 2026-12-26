# bb_mods_manager

A command-line tool for Bloodborne mods used with Lantern Engine.

**Status:** in development. `merge` works, but its result is not tested in the game yet.

- `merge`: combine several mods that change the same files into one mod.
- `clean-save` (planned): remove items left in a save by an uninstalled mod.

## Requirements

- Windows
- .NET 10 SDK, to build the program
- The files of the original game

## Set up

Copy `config.example.json` to `config.json` in the project folder. In it, write the path
of the `dvdroot_ps4` folder of the original game, with double backslashes. Git ignores
`config.json`.

## Merge mods

Run this in the project folder:

```powershell
dotnet run --project src/BbModsManager.Cli -- merge --mod "C:\path\to\Top mod" --mod "C:\path\to\Lowest mod" --out "C:\path\to\My merged mod"
```

Give `--mod` once per mod, from the top to the lowest. Each folder must contain
`dvdroot_ps4`, or game folders such as `param`. Use `--dry-run` instead of `--out` to see
only the report, without writing anything.

The result is one mod that contains everything from the others. To use it, move its folder
into the `mods` folder of Lantern Engine, enable it and disable the mods it replaces. The
program does not change `mods.json`.

- Params are merged by row and field, and texts by ID, compared with the original game.
- When mods change the same thing in different ways, the lowest one wins and the report
  lists the conflict.
- Other files cannot be merged: the lowest mod that changes the file wins.
- Files that are not part of the game, such as readmes, are left out and listed.
- The report lists new items without a name in some language. The game shows them as
  `?GoodsName?`.
- Patches are not merged. Enable the ones your mods need in Lantern Engine.
- The output must be a new folder, outside the original game and the source mods. Every
  file is read back and checked after writing.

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
any game file, source mod or save.

## Tested versions

Not tested with the game yet.

This project was written with AI assistance (Claude Code).
