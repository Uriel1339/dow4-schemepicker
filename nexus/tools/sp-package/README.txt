DoW4 Scheme Picker {{VERSION}}
By Uriel1339 (dow4painter.com)

Adds a SCHEME column to the Dawn of War IV skirmish lobby, between Colour and Team. It is made for
multiplayer lobbies too (see MULTIPLAYER). Your row shows the Army Painter scheme your army will wear. Click it for a list of every saved
scheme of your army's faction (your own first, then the game's) and click one to wear it.

- The pick does the same as the checkmark in the Army Painter: the scheme becomes your faction's
  active scheme and stays active, also after a restart, until you change it here or in the Painter.
- The cell says "Pick an army" until your row has a faction.
- In the list, the active scheme starts with ">" and the game's own schemes end with "(game)".
- A click outside the list closes it.
- Random (0.3.0): the list's first entry, "Random: one of your schemes", makes your army wear one
  of your saved schemes at random, a new one for every battle. Any other pick turns it off.
- AI armies (single-player skirmish): click an AI row's cell for that AI's faction. "The game's
  colours" leaves the AI as the game paints it; "Random" rolls one of your schemes for every
  battle. The AI wears the picked scheme in the battle. The pick stays for the game
  session (same slot, same faction); a new faction for the AI drops it.
- Other players' rows show "-". In multiplayer lobbies AI rows show "-" too.


REQUIREMENTS

- Dawn of War IV on Steam (Windows).
- BepInEx Pack for Dawn of War IV:
  https://www.nexusmods.com/warhammer40000dawnofwariv/mods/2
  Start the game once after installing it.
- DoW4 Painter is not needed.


INSTALL

Extract the archive into the folder that contains DawnOfWar4.exe, usually:
  C:\Program Files (x86)\Steam\steamapps\common\DawnOfWar4\DawnOfWar4\
You should end up with:
  ...\DawnOfWar4\BepInEx\plugins\DoW4.SchemePicker\DoW4.SchemePicker.dll
  ...\DawnOfWar4\BepInEx\patchers\DoW4.SchemePicker\DoW4.SchemePicker.Updater.dll
Updating by hand: extract over the old version. Your settings stay.


AUTO-UPDATE (0.2.1 and later)

Before the game starts, the mod checks its GitHub releases at most every 6 hours:
  https://github.com/Uriel1339/dow4-schemepicker/releases
A newer release is downloaded, checked against the SHA-256 in its release notes and installed,
and the game starts on the new version. Only the mod's own folders are touched:
BepInEx\plugins\DoW4.SchemePicker and BepInEx\patchers\DoW4.SchemePicker. A failed check never
stops the game; the installed version runs and the reason is written to BepInEx\LogOutput.log.
To turn it off, set AutoUpdate = false in BepInEx\config\com.dow4painter.schemepicker.updater.cfg.


SETTINGS

BepInEx\config\com.dow4painter.schemepicker.cfg (created on first start; edit it with the game
closed). DoW4 MCM 0.9.0 lists them under Mods.

[General] Enabled                    The Scheme column. Default true.
[General] AiArmies                   Scheme cells on AI rows (single-player skirmish). Default true.
[General] HideFreehandInMultiplayer  Leave schemes with DoW4 Painter freehand paint out of the list
                                     in multiplayer lobbies. Default true.
[General] YourSchemesFirst           Your schemes before the game's. Default true.
[General] RandomArmies               Your armies on Random, set from the list. Default empty.
[Dev] Bridge                         For testing the mod only. Default false.

BepInEx\config\com.dow4painter.schemepicker.updater.cfg:
[Updates] AutoUpdate                 Check GitHub for a newer version before the game starts.
                                     Default true.
[Updates] CheckHours                 Hours between checks. Default 6.


WITH DOW4 PAINTER

Schemes with DoW4 Painter freehand paint are marked "freehand paint" in the list. DoW4 Painter shows
freehand paint only in single-player battles, so in multiplayer lobbies these schemes are left out of
the list (setting HideFreehandInMultiplayer).
DoW4 Painter 0.9.3 and later include the Scheme Picker, and the Painter's own auto-update keeps that
copy current; with both installed, BepInEx loads only the newer copy. DoW4 Painter 0.9.2 and older have their own AI schemes (the AI player's colour list):
don't give one AI army a scheme both ways.
https://www.nexusmods.com/warhammer40000dawnofwariv/mods/37


MULTIPLAYER

- Tested: a skirmish lobby against the AI. The battle used the picked scheme.
- Not tested yet: a multiplayer lobby with other players. Unknown: whether the column shows there,
  and whether a scheme picked after you join reaches the other players (the lobby may already have
  your scheme). To be safe, pick the scheme in a skirmish lobby or in the Army Painter before you
  join.
- The mod has no network code. A pick calls the same game function as the Army Painter's checkmark
  and only changes your own scheme.


KNOWN ISSUES

- Not tested yet: lobbies with more than two slots (2v2, 3 and 4 player maps), co-op and matchmaking.
  Rows are matched to players by their order in the lobby.
- The Scheme column takes its width from the Slot column, so long player names are cut shorter.
- The mod's own labels are in English ("SCHEME", "(game)", "freehand paint", "The game's colours").
- A game update can change the lobby and hide the column until the mod is updated. Errors are
  written to BepInEx\LogOutput.log (lines with "DoW4 Scheme Picker").
- "Part of this app has been blocked" (Windows Security): Windows 11's Smart App Control blocks
  unsigned files, and no BepInEx file is signed, so no BepInEx mod can load while it is on.


UNINSTALL

Delete BepInEx\plugins\DoW4.SchemePicker and BepInEx\patchers\DoW4.SchemePicker. To remove the
settings, delete BepInEx\config\com.dow4painter.schemepicker.cfg and
BepInEx\config\com.dow4painter.schemepicker.updater.cfg.
Your faction keeps the scheme you picked last; change it in the Army Painter as usual.


CREDITS

By Uriel1339 (dow4painter.com), built with help from Claude (AI). Uses BepInEx.
Modding is not allowed by the game's EULA. That applies to every BepInEx mod. Use at your own risk.
Questions and bugs: the Bugs tab on Nexus Mods, or admin@dow4painter.com
