# bb_mods_manager

A command-line tool for Bloodborne mods used with Lantern Engine.

**Status:** in development. The program only shows its name and version for now.

Planned commands:
- `merge`: combine several mods that change the same files into one mod.
- `clean-save`: remove items left in a save by an uninstalled mod.

## Requirements

- Windows
- .NET 10 SDK, to build the program

## Build and test

Run these in the project folder:

```powershell
dotnet build
dotnet test
dotnet run --project src/BbModsManager.Cli
```

## Uninstall

Delete the project folder. The program does not change any game file, mod or save yet.

## Tested versions

Not tested with the game yet.

This project was written with AI assistance (Claude Code).
