# DoW4 Scheme Picker

Pick any of your saved Army Painter schemes right in the skirmish or multiplayer lobby. You don't need to open the Painter
and click the checkmark.

A **Scheme** column sits between Colour and Team. Your row shows the scheme your army will wear. Click it for a list of
every scheme of your army's faction (yours first, then the game's), and click one to wear it. The pick is the same as
the Painter's checkmark: it becomes your faction's active scheme and stays that way. In a single-player skirmish, AI
rows have the button too (0.2.0): "The game's colours" or any saved scheme of the AI's faction.

It doesn't need DoW4 Painter. With DoW4 Painter installed, schemes with freehand paint are marked, and in a multiplayer
lobby they are left out of the list (other players see them without the paint). Change that with
`HideFreehandInMultiplayer`.

## Install
Needs the BepInEx pack for Dawn of War IV. Extract the release zip into the folder with `DawnOfWar4.exe`: it holds
`BepInEx\plugins\DoW4.SchemePicker\DoW4.SchemePicker.dll` and the auto-updater
`BepInEx\patchers\DoW4.SchemePicker\DoW4.SchemePicker.Updater.dll`.

## Auto-update (0.2.1)
`Updater/` is a BepInEx preloader patcher, a copy of DoW4 Painter's. Before the game loads its plugins it checks this
repo's latest GitHub release (at most every `CheckHours`, default 6). A newer `DoW4-SchemePicker-<version>.zip` is
downloaded, checked against the SHA-256 in the release notes (or GitHub's digest of the asset), and its files under
`BepInEx/plugins/DoW4.SchemePicker/` and `BepInEx/patchers/DoW4.SchemePicker/` replace the installed ones; nothing else
in the zip is written. A loaded file is renamed to `.old` and removed on the next start. Any failure is logged and the
installed version runs. It only acts on the standalone install: the copy inside DoW4 Painter (0.9.3 and later) is updated
by the Painter's updater. Off with `AutoUpdate = false` in `BepInEx\config\com.dow4painter.schemepicker.updater.cfg`.

## Release
1. Bump `Version` in `SchemePicker.csproj`, `Plugin.cs`, `Updater/SchemePicker.Updater.csproj` and the
   `PatcherPluginInfo` in `Updater/Updater.cs`.
2. `dotnet build -c Release -p:SkipCopyToGame=true` here and in `Updater/` (needs an installed game with BepInEx: the
   references are the interop assemblies BepInEx generates, which aren't redistributed, so CI can't build it).
3. `py -3 -I nexus/tools/sp-package/package.py . nexus/tools/sp-package/README.txt nexus changes.md`
4. `gh release create vX.Y.Z nexus/DoW4-SchemePicker-X.Y.Z.zip --notes-file nexus/release-notes.md`. Players' updaters
   pick it up; `.github/workflows/distribute.yml` sends it to Nexus Mods once the repo has the `NEXUSMODS_*` settings.

## Settings
`BepInEx\config\com.dow4painter.schemepicker.cfg` (DoW4 MCM shows it under Mods):

| Setting | Default | |
|---|---|---|
| General.Enabled | true | The Scheme column |
| General.AiArmies | true | Scheme cells on AI rows (single-player skirmish) |
| General.HideFreehandInMultiplayer | true | Leave freehand-painted schemes out of the list in multiplayer |
| General.YourSchemesFirst | true | Your schemes before the game's |
| General.RandomArmies | (empty) | Your armies on Random (set from the list's "Random: one of your schemes" entry) |
| Dev.Bridge | false | Test commands from `BepInEx\config\SchemePicker\dev-cmd.txt` (state, open, openai [n], list, pick N, close) |

## How it works
- The lobby's view model is caught when it fills its player slots (PartyLobbyViewModel.RefreshPlayerSlots /
  OrderPlayerSlotsByLobbySlotOrderId). The game keeps more than one, so the one with filled slots is used.
- Each row (BattleSlotRowContainerNew) gets a cell after ColorDropdownItem. The player column (BasePlayerInformation)
  gives up the width; the header gets a "SCHEME" label the same way. The rows follow the view model's PlayerSlots in
  order. Your row is the one whose game setup slot says IsOccupiedByLocalPlayer (the host's AI rows also report local).
- The list holds ArmyPainterSchemeService's custom and built-in schemes of the row's faction
  (AssignedSetupSlot.BattleSetup.ChosenFaction). The game's schemes are named by their texts (subfaction_<id>). A pick
  calls ArmyPainterSchemeService.SetActiveScheme(faction, id).
- AI rows (setup slot IsOccupiedByAI, SetupType Skirmish, BattleSetup.AIType Skirmish): a pick sets the slot's
  SetSchemeIdentifier and is kept per BattleSlotId with its faction; every lobby refresh sets it again. (Until 0.2.2 a
  LoadingManager.SetupBattleSlots prefix set it once more; that method only runs for replays, so 0.3.0 dropped it.)
- Random (0.3.0): your row and AI rows in random mode roll one of your saved schemes when the lobby is first shown
  after the game starts or after a battle (the menu is unloaded during a battle); your row's roll is a SetActiveScheme
  pick, an AI row's roll its SetSchemeIdentifier.

## Not done yet
- Multiplayer: whether a pick after joining reaches the other players' screens needs a test with two accounts (the
  lobby may have sent your scheme already).
