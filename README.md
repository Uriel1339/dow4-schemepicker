# DoW4 Scheme Picker

Pick any of your saved Army Painter schemes right in the skirmish or multiplayer lobby. You don't need to open the Painter
and click the checkmark.

A **Scheme** column sits between Colour and Team. Your row shows the scheme your army will wear. Click it for a list of
every scheme of your army's faction (yours first, then the game's), and click one to wear it. The pick is the same as
the Painter's checkmark: it becomes your faction's active scheme and stays that way. In a single-player skirmish, AI
rows have the button too (0.2.0): "The game's colours" or any saved scheme of the AI's faction.

Two random entries sit at the top of the list:
- **Random: one of your schemes** changes the scheme only. Your faction and hero stay.
- **Random army: faction, hero and scheme** (single-player skirmish only) picks all three, for your row or for an AI row.
  It picks once each time the lobby opens anew (game start, or back from a battle). To roll again, open the list and
  click "Random army: roll again". To turn it off, pick anything else in the list, or change the row's faction or hero
  yourself: your choice stays. The rolled scheme becomes that faction's active scheme, like any other pick.

It doesn't need DoW4 Painter. With DoW4 Painter installed, schemes with freehand paint are marked, and in a multiplayer
lobby they are left out of the list (other players see them without the paint). Change that with
`HideFreehandInMultiplayer`.

## Install
Needs the BepInEx pack for Dawn of War IV. Extract the release zip into the folder with `DawnOfWar4.exe`: it holds
`BepInEx\plugins\DoW4.SchemePicker\DoW4.SchemePicker.dll`. Updating: download the new version from Nexus Mods or
GitHub and extract it over the old one.

## No auto-update (0.3.1)
0.2.1 to 0.3.0 came with an auto-updater (a preloader patcher in `BepInEx\patchers\DoW4.SchemePicker`). Nexus Mods
allows no files that connect to the internet unless the mod needs them to work, and an auto-updater doesn't count, so
0.3.1 has none and the mod has no network code. At its first start 0.3.1 retires the old updater (`RetireUpdater.cs`):
`AutoUpdate = false` in `BepInEx\config\com.dow4painter.schemepicker.updater.cfg`, the patcher DLL and its folder
deleted (renamed to `.old` while BepInEx has it loaded, deleted at the next start), its check stamp in `BepInEx\cache`
and the `.old`/`.new` files of its last update removed. The old updater may fetch 0.3.1 from GitHub one last time;
after that nothing asks the internet. Don't add an update check or a "new version" notice that goes online.

## Release
1. Bump `Version` in `SchemePicker.csproj` and `Plugin.cs`.
2. `dotnet build -c Release -p:SkipCopyToGame=true -p:DebugType=none -p:DebugSymbols=false --no-incremental` (needs an
   installed game with BepInEx: the references are the interop assemblies BepInEx generates, which aren't
   redistributed, so CI can't build it). No debug info: it would carry this PC's build folder into the public DLL.
3. `py -3 -I nexus/tools/sp-package/package.py . nexus/tools/sp-package/README.txt nexus changes.md` (stops if the DLL
   holds a user folder or a GitHub address, or the zip anything outside `BepInEx/plugins/DoW4.SchemePicker/`).
4. `gh release create vX.Y.Z nexus/DoW4-SchemePicker-X.Y.Z.zip --notes-file nexus/release-notes.md`;
   `.github/workflows/distribute.yml` sends it to Nexus Mods. Keep the zip's SHA-256 line in the notes: players still on
   0.2.1 to 0.3.0 install the release through it once.

## Settings
`BepInEx\config\com.dow4painter.schemepicker.cfg` (DoW4 MCM shows it under Mods):

| Setting | Default | |
|---|---|---|
| General.Enabled | true | The Scheme column |
| General.AiArmies | true | Scheme cells on AI rows (single-player skirmish) |
| General.HideFreehandInMultiplayer | true | Leave freehand-painted schemes out of the list in multiplayer |
| General.YourSchemesFirst | true | Your schemes before the game's |
| General.RandomArmies | (empty) | Your armies on Random (set from the list's "Random: one of your schemes" entry) |
| General.RandomArmy | false | Your row is on Random army (set from the list; AI rows are remembered until you close the game) |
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
- Random army (`RandomArmy.cs`): runs from the same check as the column (4 times a second),
  never from a callback, so the refreshes a pick causes can't start another roll.
  - It rolls from the row's own faction and commander dropdowns and picks as the dropdown does (SelectedEntry, then
    OnEntryChanged). Rows the player may not change and locked dropdowns are left alone. If the map locks the faction,
    only the commander and the scheme are rolled.
  - The game reads both picks by position. A faction entry must have its faction's icon, and a commander entry must be at
    its own place in the map's commander list, or it isn't rolled. Entries other mods add get no commander roll: their
    mod sets it.
  - A new map (new setup slots) keeps the army if it still fits and rolls again if it doesn't.
  - Not in multiplayer: a faction change goes through the server there and lands later than the commander pick.

## Not done yet
- Multiplayer: whether a pick after joining reaches the other players' screens needs a test with two accounts (the
  lobby may have sent your scheme already).

## License and credit

Code is [MIT](LICENSE); text and images made for this project are [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
Use it, change it and ship it in your own mod, and credit **Andreas "Uriel1339" Lopez** (https://dow4painter.com).
[NOTICE.md](NOTICE.md) has the details and what the license doesn't cover.
