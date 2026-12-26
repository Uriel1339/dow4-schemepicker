using Assets.Code;
using Assets.Code.UI.com.kingart.dow.ui.Party;
using BepInEx.Unity.IL2CPP;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Config.OperatorConfigs;
using KingArt.Ui.Public.MVVM;
using UnityEngine;

namespace DoW4.SchemePicker;

/// <summary>What a random army may be. Plain lists in, positions out: no game objects, so it can be tested at a desk.</summary>
internal static class ArmyRules
{
  // The game's own playable armies.
  static readonly Faction[] Stock = { Faction.SpaceMarine, Faction.Ork, Faction.Necron, Faction.AdeptusMechanicus };

  /// <summary>
  /// The faction entries that may be rolled. The game turns a pick into a faction by its position (the slot's list of
  /// factions), so entry i is factions[i]; the entries after that list belong to other mods, which handle them
  /// themselves. Stock factions are checked by their icon, not their text: another mod may rename them.
  /// </summary>
  internal static List<(int Index, Faction Faction, string? Extra)> Factions(IReadOnlyList<(string Text, string Icon)> entries,
    IReadOnlyList<Faction> factions, bool inSpace, List<string>? left = null)
  {
    var result = new List<(int, Faction, string?)>();
    var aligned = entries.Count >= factions.Count;
    for (var i = 0; i < entries.Count && i < factions.Count; i++)
    {
      var f = factions[i];
      var stock = Stock.Contains(f);
      if (f <= Faction.Neutral)
      {
        left?.Add($"{entries[i].Text}: no army");
      }
      else if (stock && !entries[i].Icon.EndsWith(f.ToString(), StringComparison.OrdinalIgnoreCase))
      {
        aligned = false;
        left?.Add($"{entries[i].Text}: not {f} by its icon, the list is out of order");
      }
      else if (inSpace && !stock)
      {
        left?.Add($"{entries[i].Text}: no ships");
      }
      else
      {
        result.Add((i, f, null));
      }
    }
    for (var i = factions.Count; i < entries.Count; i++)
    {
      var text = entries[i].Text;
      var space = SpaceMaps.Entries.Contains(text);
      if (!aligned || text == "")
      {
        left?.Add($"{text}: the list is out of order");
      }
      else if (inSpace && !space)
      {
        left?.Add($"{text}: no ships");
      }
      else if (!inSpace && (space || text.EndsWith("(Space)", StringComparison.Ordinal)))
      {
        left?.Add($"{text}: only in space");
      }
      else
      {
        result.Add((i, Faction.Neutral, text));
      }
    }
    return result;
  }

  /// <summary>
  /// The commander entries that may be rolled. The game takes this pick by position too, from the map's own list of
  /// commanders (ids). Another mod may shorten the dropdown, which shifts the positions: only an entry that is at its own
  /// place in the game's list is safe. Not: commanders that mark a slot as another army (keys).
  /// </summary>
  internal static List<int> Commanders(IReadOnlyList<string> entries, IReadOnlyList<string> ids, IReadOnlyCollection<string> keys)
  {
    var result = new List<int>();
    for (var i = 0; i < entries.Count && i < ids.Count; i++)
    {
      if (entries[i] != "" && entries[i] == ids[i] && !keys.Contains(ids[i]))
      {
        result.Add(i);
      }
    }
    return result;
  }
}

/// <summary>
/// Random army (Andreas, Dec 26: "it should allow random factions and heroes too"): faction, commander and one of your
/// schemes, for your row and for AI rows in a single-player skirmish. Everything runs from Picker.Tick, never from a
/// callback of the game, so the refreshes a pick causes can't start another roll. A row rolls once per lobby visit (the
/// menu is unloaded during a battle), and again when its list entry is clicked or a new map has no place for its army.
///
/// Not in multiplayer: there a faction change goes to the server and lands later, and the commander is picked by its
/// position in the list of the faction the slot has at that moment.
/// </summary>
internal static class RandomArmy
{
  internal const string Id = "*army";
  const string You = "you";
  // Other mods add their entries a moment later: a new lobby or map gets time to settle first.
  const float Settle = 1.25f;
  // Changes this soon after a roll are the lobby's (or another mod's) own refreshes, not the player.
  const float Grace = 1f;

  sealed class Army
  {
    // Kept so the object stays alive: a new map makes new slot objects, and that is how a map change is seen.
    internal BattleSetup.Slot? Slot;
    internal bool Due = true;
    internal bool Again;
    internal bool Check;
    internal bool Space;
    internal float At;
    internal float Quiet;
    internal bool Touched;
    internal Faction First;
    // The army as rolled. Extra: the text of an entry another mod added (T'au (Space)), null for a game faction.
    internal bool Rolled;
    internal Faction Faction;
    internal string Hero = "";
    internal string? Extra;
    internal string? Scheme;
    internal string Note = "";
  }

  // Rows in random army mode: "you", or an AI army's battle slot. AI rows are kept for the session, like AiChosen.
  static readonly Dictionary<string, Army> Armies = new();
  static readonly System.Random Dice = new();

  static string KeyOf(BattleSetup.Slot? ai) => ai == null ? You : ai.BattleSlotId.ToString();

  internal static bool On(BattleSetup.Slot? ai) => ai == null ? Plugin.Cfg.RandomArmy.Value : Armies.ContainsKey(KeyOf(ai));

  internal static string Entry(bool on) => on ? "Random army: roll again" : "Random army: faction, hero and scheme";

  /// <summary>The list entry clicked: random army on, or rolled again.</summary>
  internal static string Turn(BattleSetup.Slot? ai)
  {
    if (ai == null)
    {
      Plugin.Cfg.RandomArmy.Value = true;
    }
    var key = KeyOf(ai);
    if (!Armies.TryGetValue(key, out var a))
    {
      Armies[key] = a = new Army();
    }
    a.Slot = ai ?? a.Slot;
    a.Due = a.Again = true;
    a.Check = false;
    a.At = 0;
    return Picker.Status = $"{key}: random army";
  }

  /// <summary>Random army off for a row; its faction and commander stay.</summary>
  internal static void Off(BattleSetup.Slot? ai)
  {
    if (ai == null)
    {
      Plugin.Cfg.RandomArmy.Value = false;
      Armies.Remove(You);
    }
    else if (Armies.Remove(KeyOf(ai), out var a) && a.Scheme != null && ai.SetSchemeIdentifier == a.Scheme)
    {
      ai.SetSchemeIdentifier = null;
    }
  }

  /// <summary>The lobby was made anew (game start, or back from a battle): every row in the mode rolls once.</summary>
  internal static void NewVisit()
  {
    foreach (var a in Armies.Values)
    {
      a.Slot = null;
      a.Due = true;
      a.Again = a.Check = false;
    }
  }

  /// <summary>A row's cell text. Also puts an AI army's scheme back on its slot, as Picker.AiTitle does for a pick.</summary>
  internal static string Title(BattleSetup.Slot? ai, Faction faction)
  {
    if (!Armies.TryGetValue(KeyOf(ai), out var a) || !a.Rolled || a.Due || a.Faction != faction)
    {
      return "Random army";
    }
    if (ai == null)
    {
      return "Random army: " + Picker.ActiveTitle(faction);
    }
    if (a.Scheme == null)
    {
      return "Random army";
    }
    if (ai.SetSchemeIdentifier != a.Scheme)
    {
      ai.SetSchemeIdentifier = a.Scheme;
    }
    return "Random army: " + Picker.SchemeTitle(faction, a.Scheme);
  }

  // ---- Every check ----

  internal static void Tick()
  {
    if (!Plugin.Cfg.RandomArmy.Value)
    {
      Armies.Remove(You);
    }
    else if (!Armies.ContainsKey(You))
    {
      Armies[You] = new Army();
    }
    if (Armies.Count == 0 || Scenario() is not { } scenario || LobbyHook.Lobby?.PlayerSlots is not { } slots)
    {
      return;
    }
    var inSpace = SpaceMaps.IsSpace(scenario.Identifier);
    var rows = new List<(PlayerSlotViewModel Row, BattleSetup.Slot Slot, BattleSetup.Slot? Ai)>();
    for (var i = 0; i < slots.Count; i++)
    {
      var row = slots[i];
      var ai = Picker.AiSlot(row);
      if ((ai != null || Picker.IsLocal(row)) && !Picker.Multiplayer(row) && row.AssignedSetupSlot?.BattleSetup is { } slot)
      {
        rows.Add((row, slot, ai));
      }
    }
    Follow(rows.Where(r => r.Ai != null).Select(r => r.Slot));
    foreach (var (row, slot, ai) in rows)
    {
      if (Armies.TryGetValue(KeyOf(ai), out var a))
      {
        Row(row, slot, ai, a, scenario, inSpace);
      }
    }
  }

  /// <summary>The map of a single-player skirmish being set up; null at every other time.</summary>
  static ScenarioConfig? Scenario()
  {
    var service = KingArt.GameCore.ServiceLocator.GetService<GameSetupService>();
    if (service == null || !service.HasSetup || service.CurrentState != GameSetupState.Created || service.IsBusy
      || service.CurrentSetup is not { } setup || setup.SetupType != GameSetupType.Skirmish
      || KingArt.GameCore.ServiceLocator.GetService<KingArt.Application.ILoadingManager>()?.IsLoading == true)
    {
      return null;
    }
    return setup.Scenario;
  }

  /// <summary>AI armies that swapped start positions carry other battle slot ids: the mode goes with the army.</summary>
  static void Follow(IEnumerable<BattleSetup.Slot> ai)
  {
    var keys = ai.ToDictionary(s => s.Pointer, s => KeyOf(s));
    bool Live(KeyValuePair<string, Army> e) => e.Value.Slot != null && keys.ContainsKey(e.Value.Slot.Pointer);
    if (!Armies.Any(e => e.Key != You && Live(e) && keys[e.Value.Slot!.Pointer] != e.Key))
    {
      return;
    }
    var old = Armies.ToList();
    Armies.Clear();
    foreach (var e in old.Where(e => e.Key != You && Live(e)))
    {
      Armies[keys[e.Value.Slot!.Pointer]] = e.Value;
    }
    foreach (var e in old)
    {
      if (!Armies.ContainsValue(e.Value))
      {
        Armies.TryAdd(e.Key, e.Value);
      }
    }
  }

  static void Row(PlayerSlotViewModel row, BattleSetup.Slot slot, BattleSetup.Slot? ai, Army a, ScenarioConfig scenario, bool inSpace)
  {
    var setup = row.AssignedSetupSlot;
    if (row.UseLastSetup || row._isInitializing || !setup.MayChangeProperties || row.FactionSetting is not { } factions
      || row.FactionHeroSetting is not { } heroes)
    {
      return;
    }
    var now = Time.unscaledTime;
    if (a.Slot == null && a.At == 0 && a.Again)
    {
      // A click before the row was seen: no wait.
      a.Slot = slot;
    }
    var same = a.Slot != null && a.Slot.Pointer == slot.Pointer;
    if (same && a.Rolled && !a.Due && a.Space && !inSpace)
    {
      // The map is swapped for its base map in the same setup while the battle starts: not a new map.
      return;
    }
    if (!same || (a.Rolled && !a.Due && !a.Check && inSpace && !a.Space))
    {
      // A new visit, or another map: wait for the lobby to fill, then roll, or see if the army still fits.
      a.Slot = slot;
      a.Check = !a.Due;
      a.At = now + Settle;
      a.First = slot.ChosenFaction;
      a.Touched = false;
    }
    if (a.At > 0 && (factions.OpenState || heroes.OpenState))
    {
      // The player is choosing right now.
      a.Touched = true;
      return;
    }
    if (a.Due || a.Check)
    {
      if (now < a.At || factions.AvailableEntries is not { Count: > 0 })
      {
        return;
      }
      if (a.At > 0 && a.Touched && slot.ChosenFaction != a.First)
      {
        ByHand(ai, a, slot);
        return;
      }
      Roll(row, slot, ai, a, scenario, inSpace);
      return;
    }
    if (slot.ChosenFaction == a.Faction && HeroOf(slot) == a.Hero)
    {
      return;
    }
    if (now < a.Quiet && (slot.ChosenFaction == a.Faction || a.Extra != null))
    {
      Plugin.Logger.LogInfo($"Scheme Picker: random army {KeyOf(ai)} settled as {slot.ChosenFaction} with {HeroOf(slot)}");
      if (slot.ChosenFaction != a.Faction)
      {
        a.Faction = slot.ChosenFaction;
        Paint(ai, a);
      }
      a.Hero = HeroOf(slot);
      return;
    }
    ByHand(ai, a, slot);
  }

  /// <summary>The player chose a faction or commander: that stays, and the row leaves the mode.</summary>
  static void ByHand(BattleSetup.Slot? ai, Army a, BattleSetup.Slot slot)
  {
    var scheme = a.Rolled && slot.ChosenFaction == a.Faction ? a.Scheme : null;
    Off(ai);
    if (ai != null && scheme != null)
    {
      Picker.PickAi(ai, slot.ChosenFaction, scheme);
    }
    Picker.Status = $"{KeyOf(ai)}: random army off, changed by hand";
    Plugin.Logger.LogInfo($"Scheme Picker: random army {KeyOf(ai)} off, changed by hand to {slot.ChosenFaction} with {HeroOf(slot)}");
  }

  static string HeroOf(BattleSetup.Slot slot) => slot.ChosenHeroIdentifiers is { Count: > 0 } l ? l[0] ?? "" : "";

  // ---- The roll ----

  static void Roll(PlayerSlotViewModel row, BattleSetup.Slot slot, BattleSetup.Slot? ai, Army a, ScenarioConfig scenario, bool inSpace)
  {
    var check = a.Check;
    var again = a.Again;
    // Done before anything is picked: a roll that fails is not tried again on the next check.
    a.Due = a.Check = a.Again = false;
    a.Space = inSpace;
    try
    {
      a.Note = Choose(row, slot, a, scenario, inSpace, check, again);
    }
    catch (Exception e)
    {
      a.Note = "failed: " + e.Message;
      Plugin.Logger.LogWarning($"Scheme Picker: random army {KeyOf(ai)}: {e}");
    }
    var kept = check && a.Note == "kept";
    a.Rolled = true;
    a.Faction = slot.ChosenFaction;
    a.Hero = HeroOf(slot);
    a.Quiet = Time.unscaledTime + Grace;
    if (!kept)
    {
      Paint(ai, a, again);
    }
    Picker.Status = $"{KeyOf(ai)}: random army {a.Extra ?? a.Faction.ToString()} with {a.Hero} ({a.Note})";
    Plugin.Logger.LogInfo($"Scheme Picker: random army {KeyOf(ai)} on {scenario.Identifier}{(inSpace ? " (space)" : "")}: {a.Extra ?? a.Faction.ToString()}, commander {a.Hero}, scheme {a.Scheme ?? (ai == null ? "active" : "none")} ({a.Note})");
  }

  /// <summary>One of your schemes for the rolled faction: your row's becomes the active one, an AI's goes on its slot.</summary>
  static void Paint(BattleSetup.Slot? ai, Army a, bool again = false)
  {
    if (a.Faction <= Faction.Neutral)
    {
      return;
    }
    if (ai == null)
    {
      Picker.RollLocalOnce(a.Faction);
      return;
    }
    a.Scheme = Picker.RandomFor(a.Faction, false, again ? a.Scheme : null);
    ai.SetSchemeIdentifier = a.Scheme;
  }

  static string Choose(PlayerSlotViewModel row, BattleSetup.Slot slot, Army a, ScenarioConfig scenario, bool inSpace, bool check, bool again)
  {
    var setting = row.FactionSetting;
    var entries = Entries(setting.AvailableEntries);
    var pool = ArmyRules.Factions(entries, FactionsOf(row), inSpace);
    bool Now((int Index, Faction Faction, string? Extra) c) => setting.SelectedEntry?.Text == entries[c.Index].Text
      && (c.Extra != null || slot.ChosenFaction == c.Faction);
    if (setting.Locked)
    {
      // The map or the game decides the faction: the commander and the scheme can still be rolled.
      pool = pool.Where(Now).ToList();
    }
    if (pool.Count == 0)
    {
      a.Extra = null;
      return "no faction to pick from, nothing changed";
    }
    var keys = inSpace ? SpaceMaps.Keys() : Array.Empty<string>();
    if (check)
    {
      var fits = pool.Where(c => a.Extra != null ? c.Extra == a.Extra : c.Extra == null && c.Faction == a.Faction).ToList();
      if (fits.Count > 0 && (a.Extra != null || HeroFits(scenario, a.Faction, a.Hero, keys)))
      {
        Set(setting, fits[0], Now(fits[0]));
        if (a.Extra == null && slot.ChosenFaction == a.Faction)
        {
          Command(row, slot, scenario, keys, a.Hero, false);
        }
        return "kept";
      }
    }
    if (again && pool.Count > 1)
    {
      pool.RemoveAll(c => Now(c));
    }
    var pick = pool[Dice.Next(pool.Count)];
    var stays = Now(pick);
    Set(setting, pick, stays);
    a.Extra = pick.Extra;
    if (pick.Extra != null)
    {
      // Another mod's entry: that mod sets the commander too, and on T'au and Chaos (Space) the commander is the mark.
      return "rolled, its mod sets the commander";
    }
    if (slot.ChosenFaction != pick.Faction)
    {
      return $"the game didn't take {pick.Faction}";
    }
    Command(row, slot, scenario, keys, null, again && stays);
    return keys.Contains(HeroOf(slot)) ? "rolled, but its commander marks another army" : "rolled";
  }

  /// <summary>A pick as the dropdown makes it (DropdownImageBinding.DropdownOnValueChanged).</summary>
  static void Set(PlayerSlotDropDownViewModel<DropDownImageEntry> setting, (int Index, Faction Faction, string? Extra) pick, bool already)
  {
    if (!already)
    {
      setting.SelectedEntry = setting.AvailableEntries[pick.Index];
      setting.OnEntryChanged();
    }
  }

  /// <summary>The commander: the wanted one, or a random one; left alone when the row has no choice.</summary>
  static void Command(PlayerSlotViewModel row, BattleSetup.Slot slot, ScenarioConfig scenario, string[] keys, string? want, bool another)
  {
    var setting = row.FactionHeroSetting;
    if (setting.Locked || want == HeroOf(slot))
    {
      return;
    }
    var entries = Entries(setting.AvailableEntries).Select(e => e.Text).ToList();
    var pool = ArmyRules.Commanders(entries, HeroesOf(scenario, slot.ChosenFaction), keys);
    if (want != null)
    {
      pool.RemoveAll(i => entries[i] != want);
    }
    else if (another && pool.Count > 1)
    {
      pool.RemoveAll(i => entries[i] == HeroOf(slot));
    }
    if (pool.Count == 0)
    {
      return;
    }
    var index = pool[Dice.Next(pool.Count)];
    if (entries[index] != HeroOf(slot))
    {
      setting.SelectedEntry = setting.AvailableEntries[index];
      setting.OnEntryChanged();
    }
  }

  static bool HeroFits(ScenarioConfig scenario, Faction faction, string hero, string[] keys)
  {
    var ids = HeroesOf(scenario, faction);
    return !keys.Contains(hero) && (ids.Count == 0 || ids.Contains(hero));
  }

  // ---- The game's lists ----

  static List<(string Text, string Icon)> Entries(Il2CppSystem.Collections.ObjectModel.ObservableCollection<DropDownImageEntry>? source)
  {
    var list = new List<(string, string)>();
    for (var i = 0; source != null && i < source.Count; i++)
    {
      list.Add((source[i]?.Text ?? "", source[i]?.Icon ?? ""));
    }
    return list;
  }

  static List<Faction> FactionsOf(PlayerSlotViewModel row)
  {
    var list = new List<Faction>();
    var source = row.AssignedSetupSlot?.DefaultConfig?.GetAvailableFactionsAsList();
    for (var i = 0; source != null && i < source.Count; i++)
    {
      list.Add(source[i]);
    }
    return list;
  }

  static List<string> HeroesOf(ScenarioConfig scenario, Faction faction)
  {
    var list = new List<string>();
    if (scenario.FactionsAvailableHeroes is { } all && all.TryGetValue(faction, out var source))
    {
      for (var i = 0; source != null && i < source.Count; i++)
      {
        list.Add(source[i] ?? "");
      }
    }
    return list;
  }

  /// <summary>Bridge: the map, and what each row may and may not roll.</summary>
  internal static string Describe()
  {
    if (Scenario() is not { } scenario)
    {
      return "random army: no single-player skirmish being set up";
    }
    var inSpace = SpaceMaps.IsSpace(scenario.Identifier);
    var keys = inSpace ? SpaceMaps.Keys() : Array.Empty<string>();
    var lines = new List<string> { $"random army: map {scenario.Identifier} space {inSpace} key commanders [{string.Join(", ", keys)}]" };
    var slots = LobbyHook.Lobby?.PlayerSlots;
    for (var i = 0; slots != null && i < slots.Count; i++)
    {
      var row = slots[i];
      var ai = Picker.AiSlot(row);
      if ((ai == null && !Picker.IsLocal(row)) || row.AssignedSetupSlot?.BattleSetup is not { } slot)
      {
        continue;
      }
      var left = new List<string>();
      var entries = Entries(row.FactionSetting?.AvailableEntries);
      var pool = ArmyRules.Factions(entries, FactionsOf(row), inSpace, left);
      var heroes = Entries(row.FactionHeroSetting?.AvailableEntries).Select(e => e.Text).ToList();
      var allowed = ArmyRules.Commanders(heroes, HeroesOf(scenario, slot.ChosenFaction), keys);
      lines.Add($"  {KeyOf(ai)}: {slot.ChosenFaction} with {HeroOf(slot)}, may change {row.AssignedSetupSlot.MayChangeProperties}, locked {row.FactionSetting?.Locked}/{row.FactionHeroSetting?.Locked}, open {row.FactionSetting?.OpenState}/{row.FactionHeroSetting?.OpenState}, last setup {row.UseLastSetup}");
      lines.Add($"    factions [{string.Join(", ", pool.Select(c => entries[c.Index].Text))}] left out [{string.Join("; ", left)}]");
      lines.Add($"    commanders [{string.Join(", ", heroes)}] may roll [{string.Join(", ", allowed.Select(j => heroes[j]))}]");
      lines.Add(Armies.TryGetValue(KeyOf(ai), out var a)
        ? $"    on: due {a.Due} check {a.Check} rolled {a.Rolled} {a.Extra ?? a.Faction.ToString()} with {a.Hero} scheme {a.Scheme ?? "-"} ({a.Note})"
        : "    off");
    }
    return string.Join("\n", lines);
  }
}
