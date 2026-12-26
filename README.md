# bb_mods_manager

A command-line tool for Bloodborne mods used with Lantern Engine.

**Status:** in development. For now, `merge` only shows a report and writes nothing.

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
dotnet run --project src/BbModsManager.Cli -- merge --mod "C:\path\to\Top mod" --mod "C:\path\to\Lowest mod" --dry-run
```

Give `--mod` once per mod, from the top to the lowest. Each folder must contain
`dvdroot_ps4`, or game folders such as `param`.

- Params are merged by row and field, and texts by ID, compared with the original game.
- When mods change the same thing in different ways, the lowest one wins and the report
  lists the conflict.
- Other files cannot be merged: the lowest mod that changes the file wins.
- Files that are not part of the game, such as readmes, are left out and listed.
- The report lists new items without a name in some language. The game shows them as
  `?GoodsName?`.
- Patches are not merged. Enable the ones your mods need in Lantern Engine.

## Build and test

Run these in the project folder:

```powershell
dotnet build
dotnet test
```

Some tests need copies of real game files in `testdata`, which are not included. Without
them, those tests are skipped.

## Uninstall

Delete the project folder. The program does not change any game file, mod or save yet.

## Tested versions

Not tested with the game yet.

This project was written with AI assistance (Claude Code).
