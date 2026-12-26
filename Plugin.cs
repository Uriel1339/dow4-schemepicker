using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;

[assembly: System.Reflection.AssemblyMetadata("Author", "Uriel1339 (dow4painter.com)")]

namespace DoW4.SchemePicker;

/// <summary>
/// DoW4 Scheme Picker: in the skirmish and multiplayer lobby, a Scheme column between Colour and Team. Your row's cell
/// shows the army painter scheme your army will wear; a click lists every saved scheme of your faction (yours and the
/// game's), and a pick makes it the faction's active scheme, as the Painter's checkmark does. Andreas, Dec 12: "a mini
/// separate mod ... that allows to pick in skirmish/multiplayer ANY saved scheme for the selected faction ... I don't
/// want ppl to have to need the whole painter mod". Schemes with freehand paint (DoW4 Painter) are left out of the list
/// in multiplayer by default: other players don't see the paint. 0.2.0: AI armies in a single-player skirmish get a
/// scheme of their own the same way. 0.2.1: auto-update (Updater/, a preloader patcher; a copy of DoW4 Painter's).
/// 0.2.2 (Dec 16): an empty slot's "Add AI" column gives up the Scheme cell's width too. At full width it made the
/// right-aligned rows one cell wider than the panel, so removing an AI pushed every other row's AI choice and player
/// name out of bounds. The player columns keep their width when the lobby lays the rows out again.
/// 0.3.0 (Dec 20): Random, a Nexus request ("randomly picks from your list of schemes"): your row wears one of your saved
/// schemes at random, rolled each time the lobby opens; an AI army on Random rolls at every battle start.
/// 0.3.1 (Dec 22): no auto-update. Nexus Mods allows no files that connect to the internet unless the mod needs them, and
/// an auto-updater doesn't count. The mod has no network code now; RetireUpdater switches off and
/// deletes the old updater of 0.2.1 to 0.3.0 installs.
/// Next version: Random army (RandomArmy.cs): faction, commander and one of your schemes, single-player skirmish only.
/// </summary>
[BepInPlugin(Guid, "DoW4 Scheme Picker", Version)]
public class Plugin : BasePlugin
{
  public const string Guid = "com.dow4painter.schemepicker";
  public const string Version = "0.4.0";

  internal static ManualLogSource Logger = null!;
  internal static Settings Cfg = null!;

  public override void Load()
  {
    Logger = Log;
    var retired = RetireUpdater.Run(Paths.BepInExRootPath);
    if (retired.Count > 0)
    {
      Logger.LogInfo("Old auto-updater retired (updates come from Nexus Mods now): " + string.Join("; ", retired));
    }
    Cfg = new Settings(Config);
    ClassInjector.RegisterTypeInIl2Cpp<Driver>();
    var harmony = new Harmony(Guid);
    harmony.PatchAll(typeof(LobbyHook));
    AddComponent<Driver>();
    Logger.LogInfo($"DoW4 Scheme Picker {Version} loaded ({(Cfg.Enabled.Value ? "on" : "off")})");
  }
}

/// <summary>BepInEx/config/com.dow4painter.schemepicker.cfg (DoW4 MCM shows it under Mods).</summary>
internal sealed class Settings
{
  internal readonly ConfigEntry<bool> Enabled;
  internal readonly ConfigEntry<bool> HideFreehandInMultiplayer;
  internal readonly ConfigEntry<bool> CustomFirst;
  internal readonly ConfigEntry<bool> AiArmies;
  internal readonly ConfigEntry<string> RandomArmies;
  internal readonly ConfigEntry<bool> RandomArmy;
  internal readonly ConfigEntry<bool> Bridge;

  internal Settings(ConfigFile c)
  {
    Enabled = c.Bind("General", "Enabled", true, "The Scheme column in the skirmish and multiplayer lobby.");
    HideFreehandInMultiplayer = c.Bind("General", "HideFreehandInMultiplayer", true,
      "In a multiplayer lobby, leave out schemes with freehand paint (DoW4 Painter): other players see them without the paint.");
    CustomFirst = c.Bind("General", "YourSchemesFirst", true, "List your own schemes before the game's.");
    AiArmies = c.Bind("General", "AiArmies", true, "Single-player skirmish: the Scheme cells of AI armies pick a scheme for each AI army.");
    RandomArmies = c.Bind("General", "RandomArmies", "",
      "Armies that wear one of your saved schemes at random, a new one each time the lobby opens (comma list, set by the list's Random entry).");
    RandomArmy = c.Bind("General", "RandomArmy", false,
      "Single-player skirmish: your row gets a random faction, hero and one of your saved schemes, a new army each time the lobby opens (set by the list's Random army entry; off when you pick a scheme, faction or hero yourself).");
    Bridge = c.Bind("Dev", "Bridge", false, new ConfigDescription("For testing: run commands from BepInEx/config/SchemePicker/dev-cmd.txt.", null, "Advanced"));
  }
}
