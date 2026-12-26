using Assets.Code.ArmyPainter;
using Assets.Code.ArmyPainter.Serialization;
using Assets.Code.UI.com.kingart.dow.ui.Party;
using HarmonyLib;
using Il2CppInterop.Runtime;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Config.OperatorConfigs;
using KingArt.UI.ViewModels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DoW4.SchemePicker;

/// <summary>The lobby's view model, captured when it fills its player slots.</summary>
[HarmonyPatch]
internal static class LobbyHook
{
  // The game keeps more than one lobby view model (the party widget's and the match's): every one seen, and the one
  // whose slots are filled (a game setup slot assigned) is the lobby on screen.
  static readonly List<PartyLobbyViewModel> Seen = new();

  internal static PartyLobbyViewModel? Lobby
  {
    get
    {
      PartyLobbyViewModel? best = null;
      var bestCount = 0;
      for (var i = Seen.Count - 1; i >= 0; i--)
      {
        var vm = Seen[i];
        if (vm == null || vm.WasCollected)
        {
          Seen.RemoveAt(i);
          continue;
        }
        var n = 0;
        try
        {
          var slots = vm.PlayerSlots;
          for (var k = 0; slots != null && k < slots.Count; k++)
          {
            n += slots[k]?.AssignedSetupSlot != null ? 1 : 0;
          }
        }
        catch (Exception)
        {
        }
        if (n > bestCount)
        {
          bestCount = n;
          best = vm;
        }
      }
      return best;
    }
  }

  static void See(PartyLobbyViewModel vm)
  {
    if (!Seen.Any(x => x.Pointer == vm.Pointer))
    {
      Seen.Add(vm);
    }
  }

  [HarmonyPostfix, HarmonyPatch(typeof(PartyLobbyViewModel), nameof(PartyLobbyViewModel.RefreshPlayerSlots))]
  static void Refreshed(PartyLobbyViewModel __instance) => See(__instance);

  [HarmonyPostfix, HarmonyPatch(typeof(PartyLobbyViewModel), nameof(PartyLobbyViewModel.OrderPlayerSlotsByLobbySlotOrderId))]
  static void Ordered(PartyLobbyViewModel __instance) => See(__instance);
}

internal sealed class Driver : MonoBehaviour
{
  public Driver(IntPtr ptr) : base(ptr)
  {
  }

  static string _lastError = "";

  void Update()
  {
    try
    {
      Picker.Tick();
      Bridge.Tick();
    }
    catch (Exception e)
    {
      if (e.Message != _lastError)
      {
        _lastError = e.Message;
        Plugin.Logger.LogWarning("Scheme Picker: " + e);
      }
    }
  }
}

/// <summary>
/// The Scheme column. The lobby (MenuModule_PartyLobby) has a header row (ColumnLabelContainer) and one row per slot
/// (BattleSlotRowContainerNew), each a HorizontalLayoutGroup: location, colour, team, faction and hero, player. A cell
/// of 182 goes in after colour in the header and every row; the player column gives up the same width. The rows follow
/// the lobby view model's PlayerSlots in order; the local player's row gets the button.
/// </summary>
internal static class Picker
{
  const float CellWidth = 300f;
  const string HeaderName = "SchemePickerColumnLabel";
  const string CellName = "SchemePickerItem";

  static Transform? _lobby;
  static GameObject? _list;
  static RectTransform? _listRect;
  static Canvas? _canvas;
  static TMP_FontAsset? _font;
  static float _next;
  internal static Faction ListFaction;
  // The AI army whose list is open (null: your own row's list).
  static BattleSetup.Slot? _listAi;
  static bool _listMultiplayer;

  /// <summary>
  /// Schemes picked for AI armies (Kekkle on Nexus, Dec 13: "I can choose my own scheme, but I can't do the same for any
  /// of the AIs"), by battle slot: the slot's SetSchemeIdentifier carries the scheme into the battle (AiTitle sets it
  /// again on every lobby refresh). Single-player skirmish only. Kept for the session: the next skirmish's AI in the same
  /// slot and faction wears it again. (0.2.x also hooked LoadingManager.SetupBattleSlots; that one only runs for
  /// replays, so it is gone.)
  /// </summary>
  internal static readonly Dictionary<string, (Faction Faction, string Id)> AiChosen = new();
  const string GameColours = "The game's colours";

  // Random (a Nexus request, Dec 20: "a random option? so it randomly picks from your list of schemes"): your row and
  // every AI army in random mode roll one of your saved schemes each time the lobby opens (and your row when you
  // switch to an army in random mode).
  internal const string RandomId = "*random";
  const string RandomEntry = "Random: one of your schemes";
  static readonly HashSet<Faction> Rolled = new();
  // AI armies in random mode: battle slot -> the scheme rolled for this lobby visit (null: no schemes).
  static readonly Dictionary<string, string?> AiRolled = new();
  static bool _lobbyOpen;
  static readonly System.Random Dice = new();
  internal static string Status = "";
  internal static readonly List<(string Id, string Title, bool Yours, bool Freehand, bool Active)> Shown = new();

  static ArmyPainterSchemeService? Service
  {
    get
    {
      try
      {
        return IArmyPainterSchemeService.Instance?.TryCast<ArmyPainterSchemeService>();
      }
      catch (Exception)
      {
        return null;
      }
    }
  }

  internal static void Tick()
  {
    // A click outside the open list closes it.
    if (_list != null && _list.activeSelf && UnityEngine.InputSystem.Mouse.current is { } mouse && mouse.leftButton.wasPressedThisFrame
      && _listRect != null && !RectTransformUtility.RectangleContainsScreenPoint(_listRect, mouse.position.ReadValue(), _canvas?.worldCamera))
    {
      CloseList();
    }
    if (Time.unscaledTime < _next)
    {
      return;
    }
    _next = Time.unscaledTime + 0.25f;
    if (_lobby == null || _lobby.WasCollected)
    {
      // The menu is unloaded (a battle) or not there yet: the next lobby is a new visit.
      RandomArmy.NewVisit();
    }
    var lobby = FindLobby();
    if (lobby == null)
    {
      _lobbyOpen = false;
      CloseList();
      return;
    }
    if (!_lobbyOpen)
    {
      _lobbyOpen = true;
      Rolled.Clear();
      AiRolled.Clear();
    }
    if (!Plugin.Cfg.Enabled.Value)
    {
      CloseList();
      return;
    }
    if (Compact(out var state))
    {
      GiveBack(lobby, state);
      CloseList();
      return;
    }
    if (_givenBack != false)
    {
      Plugin.Logger.LogInfo($"Scheme column shown ({state})");
      _givenBack = false;
      if (lobby.Find("ColumnLabelContainer") is { } labels && labels.Find(HeaderName) is { } header)
      {
        header.gameObject.SetActive(true);
        KeepWidth(labels.Find("BattleSlotColumnLabel"));
      }
    }
    EnsureHeader(lobby);
    EnsureRows(lobby);
    // Last, so a fault in it can't take the column down.
    RandomArmy.Tick();
  }

  // The Scheme column is taken out now (null: not decided yet this session).
  static bool? _givenBack;

  /// <summary>
  /// The main menu's party panel ("No party", Invite friend) is the same object as the game setup's lobby (SgtSlaughter240,
  /// Dec 21: the Invite friend button cut off to "ITE FRIEND"). It is the small panel when no lobby has a filled setup
  /// slot, when the lobby is minimised, or when it is in neither a game setup nor a lobby: no Scheme column then.
  /// </summary>
  static bool Compact(out string state)
  {
    var vm = LobbyHook.Lobby;
    if (vm == null)
    {
      state = "no lobby with filled slots";
      return true;
    }
    bool small = vm.Minimized, setup = vm.InScenarioSetup, inLobby = vm.InLobby;
    state = $"minimised {small}, game setup {setup}, lobby {inLobby}";
    return small || (!setup && !inLobby);
  }

  /// <summary>Header and cells hidden, and every column this mod narrowed back at the width it had, unless the game has
  /// given it another one since.</summary>
  static void GiveBack(Transform lobby, string state)
  {
    if (_givenBack != true)
    {
      Plugin.Logger.LogInfo($"Scheme column hidden, small party panel ({state})");
      _givenBack = true;
    }
    if (lobby.Find("ColumnLabelContainer") is { } labels)
    {
      if (labels.Find(HeaderName) is { } header && header.gameObject.activeSelf)
      {
        header.gameObject.SetActive(false);
      }
      Restore(labels.Find("BattleSlotColumnLabel"));
    }
    var rows = lobby.Find("ScrollContainer/ScrollContentContainer/BattleSlotsContainer");
    for (var i = 0; rows != null && i < rows.childCount; i++)
    {
      var row = rows.GetChild(i);
      if (row.Find(CellName) is { } cell && cell.gameObject.activeSelf)
      {
        cell.gameObject.SetActive(false);
      }
      Restore(row.Find("BasePlayerInformation"));
      Restore(row.Find("EmptyPlayerInformation"));
    }
  }

  // Each narrowed column's own layout values, from before it was narrowed.
  static readonly Dictionary<IntPtr, (float Preferred, float Min, float Flexible, Vector2 Size)> Own = new();

  static void Restore(Transform? t)
  {
    if (t == null || !Own.TryGetValue(t.Pointer, out var own) || !PlayerWidth.TryGetValue(t.Pointer, out var to))
    {
      return;
    }
    var l = LayoutOf(t.gameObject);
    var r = t.GetComponent<RectTransform>();
    if (Mathf.Abs(l.preferredWidth - to) <= 0.5f)
    {
      l.preferredWidth = own.Preferred;
      l.minWidth = own.Min;
      l.flexibleWidth = own.Flexible;
    }
    if (Mathf.Abs(r.sizeDelta.x - to) <= 0.5f)
    {
      r.sizeDelta = new Vector2(own.Size.x, r.sizeDelta.y);
    }
  }

  static Transform? FindLobby()
  {
    if (_lobby == null || _lobby.WasCollected)
    {
      _lobby = GameObject.Find("PartyLobby/MenuModule_PartyLobby")?.transform;
    }
    return _lobby != null && !_lobby.WasCollected && _lobby.gameObject.activeInHierarchy ? _lobby : null;
  }

  static T Add<T>(GameObject go) where T : Component => go.AddComponent(Il2CppType.Of<T>()).Cast<T>();

  static RectTransform Node(string name, Transform parent)
  {
    var go = new GameObject(name);
    go.transform.SetParent(parent, false);
    return Add<RectTransform>(go);
  }

  static LayoutElement LayoutOf(GameObject go) => go.GetComponent<LayoutElement>() ?? Add<LayoutElement>(go);

  /// <summary>A cell's width, for a layout that sizes children by their layout elements or by their own rects.</summary>
  static void SetWidth(RectTransform r, float width, float height)
  {
    var l = LayoutOf(r.gameObject);
    l.preferredWidth = l.minWidth = width;
    l.flexibleWidth = 0;
    if (height > 0)
    {
      l.preferredHeight = height;
    }
    r.sizeDelta = new Vector2(width, height > 0 ? height : r.sizeDelta.y);
  }

  /// <summary>A text in the lobby's own font and style (copied from one of its labels).</summary>
  static TextMeshProUGUI Text(Transform parent, string text, TextMeshProUGUI? like, float size)
  {
    var r = Node("Text", parent);
    r.anchorMin = Vector2.zero;
    r.anchorMax = Vector2.one;
    r.offsetMin = new Vector2(10, 0);
    r.offsetMax = new Vector2(-10, 0);
    var t = Add<TextMeshProUGUI>(r.gameObject);
    _font ??= like?.font;
    if (_font != null)
    {
      t.font = _font;
    }
    if (like != null)
    {
      t.fontStyle = like.fontStyle;
      t.color = like.color;
      t.characterSpacing = like.characterSpacing;
    }
    t.fontSize = size;
    t.alignment = TextAlignmentOptions.Center;
    t.enableWordWrapping = false;
    t.overflowMode = TextOverflowModes.Ellipsis;
    t.raycastTarget = false;
    t.text = text;
    return t;
  }

  // ---- Header ----

  static void EnsureHeader(Transform lobby)
  {
    var labels = lobby.Find("ColumnLabelContainer");
    var colour = labels?.Find("ColorDropdownColumnLabel");
    if (labels == null || colour == null || labels.Find(HeaderName) != null)
    {
      return;
    }
    var like = colour.GetComponentInChildren<TextMeshProUGUI>(true);
    var cell = Node(HeaderName, labels);
    cell.SetSiblingIndex(colour.GetSiblingIndex() + 1);
    SetWidth(cell, CellWidth, colour.GetComponent<RectTransform>().rect.height);
    Text(cell, "SCHEME", like, like != null ? like.fontSize : 28f);
    KeepWidth(labels.Find("BattleSlotColumnLabel"));
  }

  /// <summary>The last column gives up the new cell's width.</summary>
  static void Shrink(Transform? t)
  {
    if (t == null)
    {
      return;
    }
    var r = t.GetComponent<RectTransform>();
    var l = LayoutOf(t.gameObject);
    var w = l.preferredWidth > 0 ? l.preferredWidth : r.rect.width;
    var to = Mathf.Max(200f, w - CellWidth);
    l.preferredWidth = to;
    if (l.minWidth > to)
    {
      l.minWidth = to;
    }
    r.sizeDelta = new Vector2(to, r.sizeDelta.y);
  }

  // ---- Rows ----

  static void EnsureRows(Transform lobby)
  {
    var container = lobby.Find("ScrollContainer/ScrollContentContainer/BattleSlotsContainer");
    var slots = LobbyHook.Lobby?.PlayerSlots;
    if (container == null)
    {
      return;
    }
    var index = 0;
    for (var i = 0; i < container.childCount; i++)
    {
      var row = container.GetChild(i);
      if (!row.gameObject.activeSelf || !row.name.StartsWith("BattleSlotRow"))
      {
        continue;
      }
      PlayerSlotViewModel? slot = null;
      try
      {
        slot = slots != null && index < slots.Count ? slots[index] : null;
      }
      catch (Exception)
      {
      }
      index++;
      var cell = row.Find(CellName) ?? MakeCell(row);
      if (cell == null)
      {
        continue;
      }
      if (!cell.gameObject.activeSelf)
      {
        cell.gameObject.SetActive(true);
      }
      KeepPlayerWidth(row);
      Fill(cell, slot);
    }
  }

  static Transform? MakeCell(Transform row)
  {
    var colour = row.Find("ColorDropdownItem");
    if (colour == null)
    {
      return null;
    }
    var cell = Node(CellName, row);
    cell.SetSiblingIndex(colour.GetSiblingIndex() + 1);
    var colourRect = colour.GetComponent<RectTransform>();
    SetWidth(cell, CellWidth, colourRect.rect.height > 0 ? colourRect.rect.height : 100f);
    // The cell looks like the colour cell: its background and frame sprites.
    var bg = Add<Image>(cell.gameObject);
    if (colour.Find("ObjectBG")?.GetComponent<Image>() is { } colourBg)
    {
      bg.sprite = colourBg.sprite;
      bg.type = colourBg.type;
      bg.color = colourBg.color;
      bg.pixelsPerUnitMultiplier = colourBg.pixelsPerUnitMultiplier;
    }
    else
    {
      bg.color = new Color(0.08f, 0.08f, 0.09f, 0.9f);
    }
    var button = Node("Button", cell);
    button.anchorMin = Vector2.zero;
    button.anchorMax = Vector2.one;
    button.offsetMin = new Vector2(4, 8);
    button.offsetMax = new Vector2(-4, -8);
    var frame = Add<Image>(button.gameObject);
    if (colour.GetComponentsInChildren<Image>(true).FirstOrDefault(x => x.name == "Frame") is { } colourFrame)
    {
      frame.sprite = colourFrame.sprite;
      frame.type = colourFrame.type;
      frame.color = colourFrame.color;
      frame.pixelsPerUnitMultiplier = colourFrame.pixelsPerUnitMultiplier;
    }
    else
    {
      frame.color = new Color(0.55f, 0.45f, 0.25f, 0.6f);
    }
    var b = Add<Button>(button.gameObject);
    b.targetGraphic = frame;
    var rowRef = row;
    b.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Clicked(rowRef)));
    var like = row.Find("TeamDropdownItem")?.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault();
    Text(button, "", like, 24f).name = "Label";
    KeepPlayerWidth(row);
    return cell;
  }

  // The player column's width per row (by the column's object), once it has given up the Scheme cell's width.
  static readonly Dictionary<IntPtr, float> PlayerWidth = new();

  /// <summary>
  /// The player column of a row with a Scheme cell stays narrowed by the cell's width (Andreas, Dec 16: "When you remove
  /// an AI player from the lobby, all Player selection UI moves one spot to the right ... AI selection and Player name
  /// ... partially out of bounds ... Adding all AI back fixes the issue"). The lobby lays its rows out again when a
  /// slot changes and gives the player column its full width back, while the Scheme cell stays: so the width is put
  /// back on every check (4 times a second), and a column the lobby made anew is narrowed once, not twice.
  /// </summary>
  static void KeepPlayerWidth(Transform row)
  {
    // An empty slot shows EmptyPlayerInformation (the "Add AI" button) in place of BasePlayerInformation. The rows are
    // right-aligned in a list as wide as the widest row: one empty slot at full width pushed every other row one cell
    // to the right and out of the panel. Both columns give up the cell's width.
    KeepWidth(row.Find("BasePlayerInformation"));
    KeepWidth(row.Find("EmptyPlayerInformation"));
  }

  static void KeepWidth(Transform? player)
  {
    if (player == null)
    {
      return;
    }
    var l = LayoutOf(player.gameObject);
    var r = player.GetComponent<RectTransform>();
    if (!PlayerWidth.TryGetValue(player.Pointer, out var to))
    {
      Own[player.Pointer] = (l.preferredWidth, l.minWidth, l.flexibleWidth, r.sizeDelta);
      Shrink(player);
      PlayerWidth[player.Pointer] = l.preferredWidth;
      return;
    }
    if (Mathf.Abs(l.preferredWidth - to) > 0.5f || Mathf.Abs(r.sizeDelta.x - to) > 0.5f || l.flexibleWidth > 0)
    {
      l.preferredWidth = to;
      l.flexibleWidth = 0;
      if (l.minWidth > to)
      {
        l.minWidth = to;
      }
      r.sizeDelta = new Vector2(to, r.sizeDelta.y);
    }
  }

  static PlayerSlotViewModel? SlotOf(Transform row)
  {
    var container = row.parent;
    var slots = LobbyHook.Lobby?.PlayerSlots;
    if (container == null || slots == null)
    {
      return null;
    }
    var index = 0;
    for (var i = 0; i < container.childCount; i++)
    {
      var r = container.GetChild(i);
      if (!r.gameObject.activeSelf || !r.name.StartsWith("BattleSlotRow"))
      {
        continue;
      }
      if (r.Pointer == row.Pointer)
      {
        return index < slots.Count ? slots[index] : null;
      }
      index++;
    }
    return null;
  }

  static Faction? FactionOf(PlayerSlotViewModel? slot)
  {
    try
    {
      var f = slot?.AssignedSetupSlot?.BattleSetup?.ChosenFaction;
      return f is { } x && x > Faction.Neutral ? x : null;
    }
    catch (Exception)
    {
      return null;
    }
  }

  internal static bool Multiplayer(PlayerSlotViewModel? slot)
  {
    try
    {
      return slot?.AssignedSetupSlot is { } s && s.SetupType != Assets.Code.GameSetupType.Skirmish;
    }
    catch (Exception)
    {
      return false;
    }
  }

  internal static bool IsLocal(PlayerSlotViewModel? slot)
  {
    try
    {
      // The host's AI rows count as local slots too: the row the player sits in.
      return slot?.AssignedSetupSlot is { } s && s.IsOccupiedByLocalPlayer;
    }
    catch (Exception)
    {
      return false;
    }
  }

  static void Fill(Transform cell, PlayerSlotViewModel? slot)
  {
    var label = cell.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault(t => t.transform.parent?.name == "Button" || t.name == "Label");
    var button = cell.Find("Button")?.GetComponent<Button>();
    var ai = AiSlot(slot);
    var local = ai == null && IsLocal(slot);
    var faction = FactionOf(slot);
    if (button != null)
    {
      button.interactable = (local || ai != null) && faction != null;
    }
    if (label == null)
    {
      return;
    }
    var text = ai != null ? (faction is { } af ? AiTitle(ai, af) : "-") : !local ? "-" : faction is not { } f ? "Pick an army" : LocalTitle(f, Multiplayer(slot));
    if (label.text != text)
    {
      label.text = text;
    }
  }

  /// <summary>The setup slot of a skirmish AI army in a single-player skirmish (null for every other row).</summary>
  internal static BattleSetup.Slot? AiSlot(PlayerSlotViewModel? slot)
  {
    try
    {
      var s = slot?.AssignedSetupSlot;
      if (!Plugin.Cfg.AiArmies.Value || s == null || !s.IsOccupiedByAI || s.SetupType != Assets.Code.GameSetupType.Skirmish)
      {
        return null;
      }
      var b = s.BattleSetup;
      return b != null && b.AIType == AIType.Skirmish ? b : null;
    }
    catch (Exception)
    {
      return null;
    }
  }

  /// <summary>The scheme picked for an AI army; a pick of another faction is dropped (the AI changed its army).</summary>
  static string AiTitle(BattleSetup.Slot slot, Faction faction)
  {
    if (RandomArmy.On(slot))
    {
      return RandomArmy.Title(slot, faction);
    }
    var key = slot.BattleSlotId.ToString();
    if (!AiChosen.TryGetValue(key, out var c))
    {
      return GameColours;
    }
    if (c.Faction != faction)
    {
      AiChosen.Remove(key);
      if (slot.SetSchemeIdentifier == c.Id)
      {
        slot.SetSchemeIdentifier = null;
      }
      Plugin.Logger.LogInfo($"Scheme Picker: AI army in slot {key} is {faction} now; its {c.Faction} scheme is dropped");
      return GameColours;
    }
    if (c.Id == RandomId)
    {
      // Rolled once per lobby visit, like your own row (the lobby closes during a battle, so each battle rolls anew).
      if (!AiRolled.TryGetValue(key, out var rolled))
      {
        rolled = RandomFor(faction, false, null);
        AiRolled[key] = rolled;
        if (rolled != null)
        {
          Plugin.Logger.LogInfo($"Scheme Picker: AI army in slot {key} ({faction}) rolled '{Schemes(faction, false).FirstOrDefault(s => s.Id == rolled).Title ?? rolled}' ({rolled})");
        }
      }
      if (rolled == null)
      {
        return "Random";
      }
      if (slot.SetSchemeIdentifier != rolled)
      {
        slot.SetSchemeIdentifier = rolled;
      }
      return "Random: " + (Schemes(faction, false).FirstOrDefault(s => s.Id == rolled).Title ?? rolled);
    }
    if (slot.SetSchemeIdentifier != c.Id)
    {
      slot.SetSchemeIdentifier = c.Id;
    }
    return Schemes(faction, false).FirstOrDefault(s => s.Id == c.Id).Title ?? c.Id;
  }

  internal static string PickAi(BattleSetup.Slot slot, Faction faction, string id)
  {
    var key = slot.BattleSlotId.ToString();
    _next = 0;
    if (id == "")
    {
      if (AiChosen.Remove(key, out var was) && slot.SetSchemeIdentifier == was.Id)
      {
        slot.SetSchemeIdentifier = null;
      }
      Plugin.Logger.LogInfo($"Scheme Picker: AI army in slot {key} ({faction}) back to the game's colours");
      return Status = $"AI {key}: {GameColours}";
    }
    AiChosen[key] = (faction, id);
    if (id == RandomId)
    {
      // Rolled by AiTitle when the row shows next.
      AiRolled.Remove(key);
      slot.SetSchemeIdentifier = null;
      Plugin.Logger.LogInfo($"Scheme Picker: AI army in slot {key} ({faction}) wears a random scheme each battle");
      return Status = $"AI {key} {faction}: Random";
    }
    slot.SetSchemeIdentifier = id;
    var title = Schemes(faction, false).FirstOrDefault(s => s.Id == id).Title ?? id;
    Plugin.Logger.LogInfo($"Scheme Picker: AI army in slot {key} ({faction}) wears '{title}' ({id})");
    return Status = $"AI {key} {faction}: {title}";
  }

  /// <summary>An entry of the open list picked (the bridge's "pick N" too).</summary>
  internal static string PickShown(int i)
  {
    if (i < 0 || i >= Shown.Count)
    {
      return "no entry " + i;
    }
    var id = Shown[i].Id;
    string result;
    if (id == RandomArmy.Id)
    {
      if (_listAi != null)
      {
        // The scheme picked for this AI army makes way for the rolled one.
        PickAi(_listAi, ListFaction, "");
      }
      result = RandomArmy.Turn(_listAi);
      _next = 0;
      CloseList();
      return result;
    }
    if (!_listMultiplayer && RandomArmy.On(_listAi))
    {
      RandomArmy.Off(_listAi);
    }
    if (_listAi != null)
    {
      result = PickAi(_listAi, ListFaction, id);
    }
    else if (id == RandomId)
    {
      SetRandom(ListFaction, true);
      Rolled.Add(ListFaction);
      result = RollLocal(ListFaction, _listMultiplayer);
    }
    else
    {
      SetRandom(ListFaction, false);
      result = Pick(ListFaction, id);
    }
    CloseList();
    return result;
  }

  // ---- Random ----

  static bool RandomOn(Faction f) => Plugin.Cfg.RandomArmies.Value.Split(',').Any(s => s.Trim() == f.ToString());

  static void SetRandom(Faction f, bool on)
  {
    var set = Plugin.Cfg.RandomArmies.Value.Split(',').Select(s => s.Trim()).Where(s => s != "").ToHashSet();
    if (on ? set.Add(f.ToString()) : set.Remove(f.ToString()))
    {
      Plugin.Cfg.RandomArmies.Value = string.Join(",", set);
    }
  }

  /// <summary>Your row's text; an army in random mode rolls once per lobby visit.</summary>
  static string LocalTitle(Faction f, bool multiplayer)
  {
    if (!multiplayer && RandomArmy.On(null))
    {
      return RandomArmy.Title(null, f);
    }
    if (!RandomOn(f))
    {
      return ActiveTitle(f);
    }
    if (Rolled.Add(f))
    {
      RollLocal(f, multiplayer);
    }
    return "Random: " + ActiveTitle(f);
  }

  /// <summary>A random scheme id for an army: one of your saved schemes (all schemes if you have none), not the one
  /// given in avoid when there is a choice; null when the army has no schemes.</summary>
  internal static string? RandomFor(Faction f, bool multiplayer, string? avoid)
  {
    var all = Schemes(f, multiplayer);
    var pool = all.Where(s => s.Yours).Select(s => s.Id).ToList();
    if (pool.Count == 0)
    {
      pool = all.Select(s => s.Id).ToList();
    }
    if (pool.Count > 1 && avoid != null)
    {
      pool.Remove(avoid);
    }
    return pool.Count == 0 ? null : pool[Dice.Next(pool.Count)];
  }

  /// <summary>For a random army: your row's scheme, rolled now, so the faction's own Random doesn't roll on top.</summary>
  internal static void RollLocalOnce(Faction f)
  {
    Rolled.Add(f);
    RollLocal(f, false);
  }

  static string RollLocal(Faction f, bool multiplayer)
  {
    var active = Schemes(f, multiplayer).FirstOrDefault(s => s.Active).Id;
    var id = RandomFor(f, multiplayer, active);
    return id == null ? Status = $"{f}: no schemes to pick from" : Pick(f, id);
  }

  // ---- Schemes ----

  static Il2CppSystem.Collections.Generic.Dictionary<string, KingArt.Localization.Internal.Text.LocalizedTextData>? _texts;

  /// <summary>A scheme's name: the game's own schemes by their text (subfaction_bloodravens: "Blood Ravens").</summary>
  static string TitleOf(ArmyPainterSchemeData d)
  {
    var title = string.IsNullOrWhiteSpace(d.Title) ? d.Identifier : d.Title;
    try
    {
      _texts ??= KingArt.GameCore.ServiceLocator.GetService<KingArt.Localization.Public.ILocalizationService>()
        ?.TryCast<KingArt.Localization.Internal.LocalizationService>()?._textManager?._baseTable;
      if (_texts != null && _texts.TryGetValue("subfaction_" + title.ToLowerInvariant(), out var t) && !string.IsNullOrEmpty(t?.LocalizedText))
      {
        return t.LocalizedText;
      }
    }
    catch (Exception)
    {
    }
    return title;
  }

  static bool HasFreehand(string id)
  {
    try
    {
      var dir = Path.Combine(BepInEx.Paths.ConfigPath, "DoW4Painter.Freehand", "paint", id);
      return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any();
    }
    catch (Exception)
    {
      return false;
    }
  }

  internal static List<(string Id, string Title, bool Yours, bool Freehand, bool Active)> Schemes(Faction faction, bool multiplayer)
  {
    var list = new List<(string, string, bool, bool, bool)>();
    var svc = Service;
    if (svc == null)
    {
      return list;
    }
    void From(Il2CppSystem.Collections.Generic.List<ArmyPainterSchemeData>? source, bool yours)
    {
      for (var i = 0; source != null && i < source.Count; i++)
      {
        var d = source[i];
        if (d == null || d.Faction != faction || string.IsNullOrEmpty(d.Identifier))
        {
          continue;
        }
        var freehand = yours && HasFreehand(d.Identifier);
        if (freehand && multiplayer && Plugin.Cfg.HideFreehandInMultiplayer.Value)
        {
          continue;
        }
        bool active;
        try
        {
          active = svc.IsActiveScheme(faction, d.Identifier);
        }
        catch (Exception)
        {
          active = false;
        }
        list.Add((d.Identifier, TitleOf(d), yours, freehand, active));
      }
    }
    if (Plugin.Cfg.CustomFirst.Value)
    {
      From(svc._customSchemes, true);
      From(svc._builtInSchemes, false);
    }
    else
    {
      From(svc._builtInSchemes, false);
      From(svc._customSchemes, true);
    }
    return list.GroupBy(x => x.Item1).Select(g => g.First()).ToList();
  }

  internal static string SchemeTitle(Faction faction, string id) => Schemes(faction, false).FirstOrDefault(s => s.Id == id).Title ?? id;

  internal static string ActiveTitle(Faction faction)
  {
    foreach (var s in Schemes(faction, false))
    {
      if (s.Active)
      {
        return s.Title;
      }
    }
    return "The game's";
  }

  internal static string Pick(Faction faction, string id)
  {
    var svc = Service;
    if (svc == null)
    {
      return "no scheme service";
    }
    svc.SetActiveScheme(faction, id);
    var title = Schemes(faction, false).FirstOrDefault(s => s.Id == id).Title ?? id;
    Plugin.Logger.LogInfo($"Scheme Picker: {faction} wears '{title}' ({id})");
    _next = 0;
    return Status = $"{faction}: {title}";
  }

  // ---- The list ----

  static void Clicked(Transform row)
  {
    if (_list != null && _list.activeSelf)
    {
      CloseList();
      return;
    }
    var slot = SlotOf(row);
    var ai = AiSlot(slot);
    if ((ai == null && !IsLocal(slot)) || FactionOf(slot) is not { } faction)
    {
      return;
    }
    OpenList((row.Find(CellName) ?? row).GetComponent<RectTransform>(), faction, Multiplayer(slot), ai);
  }

  /// <summary>Bridge: the list of the nth AI row (0 = the first AI army).</summary>
  internal static string OpenAi(int n)
  {
    var container = FindLobby()?.Find("ScrollContainer/ScrollContentContainer/BattleSlotsContainer");
    for (var i = 0; container != null && i < container.childCount; i++)
    {
      var row = container.GetChild(i);
      var slot = row.gameObject.activeSelf ? SlotOf(row) : null;
      if (AiSlot(slot) is { } ai && FactionOf(slot) is { } f && n-- == 0)
      {
        OpenList((row.Find(CellName) ?? row).GetComponent<RectTransform>(), f, false, ai);
        return $"list open: {Shown.Count} entries for the AI army in slot {ai.BattleSlotId} ({f})";
      }
    }
    return "no such AI row";
  }

  internal static string OpenLocal()
  {
    var lobby = FindLobby();
    var container = lobby?.Find("ScrollContainer/ScrollContentContainer/BattleSlotsContainer");
    for (var i = 0; container != null && i < container.childCount; i++)
    {
      var row = container.GetChild(i);
      if (row.gameObject.activeSelf && IsLocal(SlotOf(row)) && FactionOf(SlotOf(row)) is { } f)
      {
        OpenList((row.Find(CellName) ?? row).GetComponent<RectTransform>(), f, Multiplayer(SlotOf(row)));
        return $"list open: {Shown.Count} schemes of {f}";
      }
    }
    return "no local row with an army";
  }

  static void OpenList(RectTransform anchor, Faction faction, bool multiplayer, BattleSetup.Slot? ai = null)
  {
    CloseList();
    _canvas = anchor.GetComponentInParent<Canvas>()?.rootCanvas;
    if (_canvas == null)
    {
      return;
    }
    ListFaction = faction;
    _listAi = ai;
    _listMultiplayer = multiplayer;
    Shown.Clear();
    var army = !multiplayer && RandomArmy.On(ai);
    if (ai != null)
    {
      // An AI army: its own pick is marked, not your active scheme; the first entry goes back to the game's colours.
      var chosen = army ? RandomArmy.Id : AiChosen.TryGetValue(ai.BattleSlotId.ToString(), out var c) && c.Faction == faction ? c.Id : "";
      Shown.Add(("", GameColours, false, false, chosen == ""));
      Shown.Add((RandomId, RandomEntry, false, false, chosen == RandomId));
      Shown.Add((RandomArmy.Id, RandomArmy.Entry(army), false, false, army));
      Shown.AddRange(Schemes(faction, multiplayer).Select(s => (s.Id, s.Title, s.Yours, s.Freehand, s.Id == chosen)));
    }
    else
    {
      var random = RandomOn(faction);
      Shown.Add((RandomId, RandomEntry, false, false, random && !army));
      if (!multiplayer)
      {
        Shown.Add((RandomArmy.Id, RandomArmy.Entry(army), false, false, army));
      }
      Shown.AddRange(Schemes(faction, multiplayer).Select(s => (s.Id, s.Title, s.Yours, s.Freehand, s.Active && !random && !army)));
    }
    var like = anchor.GetComponentInChildren<TextMeshProUGUI>(true);
    var panel = Node("SchemePickerList", _canvas.transform);
    _list = panel.gameObject;
    _listRect = panel;
    panel.SetAsLastSibling();
    var rows = Math.Min(Shown.Count, 12);
    const float rowHeight = 56f;
    panel.pivot = new Vector2(0, 1);
    panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
    panel.sizeDelta = new Vector2(560, rows * rowHeight + 16 + (Shown.Count > rows ? 0 : 0));
    // Under the cell, in the canvas's space.
    var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
    anchor.GetWorldCorners(corners);
    panel.position = corners[0];
    Add<Image>(panel.gameObject).color = new Color(0.04f, 0.045f, 0.05f, 0.97f);
    var outline = Add<Outline>(panel.gameObject);
    outline.effectColor = new Color(0.55f, 0.45f, 0.25f, 0.8f);
    var viewport = Node("Viewport", panel);
    viewport.anchorMin = Vector2.zero;
    viewport.anchorMax = Vector2.one;
    viewport.offsetMin = new Vector2(8, 8);
    viewport.offsetMax = new Vector2(-8, -8);
    Add<RectMask2D>(viewport.gameObject);
    Add<Image>(viewport.gameObject).color = new Color(0, 0, 0, 0.01f);
    var content = Node("Content", viewport);
    content.anchorMin = new Vector2(0, 1);
    content.anchorMax = new Vector2(1, 1);
    content.pivot = new Vector2(0.5f, 1);
    content.sizeDelta = new Vector2(0, Shown.Count * rowHeight);
    var v = Add<VerticalLayoutGroup>(content.gameObject);
    v.childControlHeight = true;
    v.childControlWidth = true;
    v.childForceExpandHeight = false;
    v.spacing = 0;
    var scroll = Add<ScrollRect>(panel.gameObject);
    scroll.viewport = viewport;
    scroll.content = content;
    scroll.horizontal = false;
    scroll.scrollSensitivity = 40;
    scroll.movementType = ScrollRect.MovementType.Clamped;
    if (Shown.Count == 0)
    {
      Text(Node("Empty", content), "No saved schemes for this army", like, 22f);
    }
    for (var i = 0; i < Shown.Count; i++)
    {
      var s = Shown[i];
      var entry = Node("Entry", content);
      var le = LayoutOf(entry.gameObject);
      le.preferredHeight = le.minHeight = rowHeight;
      var img = Add<Image>(entry.gameObject);
      img.color = s.Active ? new Color(0.55f, 0.45f, 0.25f, 0.35f) : new Color(1, 1, 1, 0.03f);
      var b = Add<Button>(entry.gameObject);
      b.targetGraphic = img;
      var colors = b.colors;
      colors.highlightedColor = new Color(1.6f, 1.4f, 1f, 1f);
      b.colors = colors;
      var index = i;
      b.onClick.AddListener((UnityEngine.Events.UnityAction)(() => PickShown(index)));
      var t = Text(entry, (s.Active ? "> " : "") + s.Title + (s.Yours || s.Id == "" || s.Id == RandomId || s.Id == RandomArmy.Id ? "" : "  (game)") + (s.Freehand ? " - freehand paint" : ""), like, 24f);
      t.alignment = TextAlignmentOptions.MidlineLeft;
    }
  }

  internal static void CloseList()
  {
    if (_list != null && !_list.WasCollected)
    {
      Object.Destroy(_list);
    }
    _list = null;
    _listRect = null;
    _listAi = null;
  }

  /// <summary>Bridge: each row's rect and its children's rects and layout sizes.</summary>
  internal static string Layout()
  {
    var lobby = FindLobby();
    var container = lobby?.Find("ScrollContainer/ScrollContentContainer/BattleSlotsContainer");
    if (container == null)
    {
      return "no lobby on screen";
    }
    static string Rect(Transform t)
    {
      var r = t.GetComponent<RectTransform>();
      var l = t.GetComponent<LayoutElement>();
      var g = t.GetComponent<HorizontalOrVerticalLayoutGroup>();
      var f = t.GetComponent<ContentSizeFitter>();
      return $"{t.name} on {t.gameObject.activeSelf} pos {r.anchoredPosition.x:0},{r.anchoredPosition.y:0} size {r.sizeDelta.x:0} rect {r.rect.width:0} anchors {r.anchorMin.x:0.##}-{r.anchorMax.x:0.##} pivot {r.pivot.x:0.##}"
        + (l != null ? $" le pref {l.preferredWidth:0} min {l.minWidth:0} flex {l.flexibleWidth:0} ignore {l.ignoreLayout}" : "")
        + (g != null ? $" group align {g.childAlignment} ctrlW {g.childControlWidth} expW {g.childForceExpandWidth} pad {g.padding.left},{g.padding.right} spacing {g.spacing:0}" : "")
        + (f != null ? $" fitter {f.horizontalFit}" : "")
        + $" lu pref {LayoutUtility.GetPreferredWidth(r):0}";
    }
    var lines = new List<string> { "container " + Rect(container) };
    for (var i = 0; i < container.childCount; i++)
    {
      var row = container.GetChild(i);
      if (!row.gameObject.activeSelf)
      {
        continue;
      }
      lines.Add($"row {i} " + Rect(row));
      for (var j = 0; j < row.childCount; j++)
      {
        var c = row.GetChild(j);
        lines.Add("   " + Rect(c));
      }
    }
    return string.Join("\n", lines);
  }

  internal static string Describe()
  {
    var lobby = FindLobby();
    if (lobby == null)
    {
      return "no lobby on screen";
    }
    var lines = new List<string> { $"lobby view model {(LobbyHook.Lobby != null ? "captured" : "missing")}, slots {LobbyHook.Lobby?.PlayerSlots?.Count}" };
    var container = lobby.Find("ScrollContainer/ScrollContentContainer/BattleSlotsContainer");
    for (var i = 0; container != null && i < container.childCount; i++)
    {
      var row = container.GetChild(i);
      if (!row.gameObject.activeSelf)
      {
        continue;
      }
      var slot = SlotOf(row);
      var label = row.Find(CellName)?.GetComponentInChildren<TextMeshProUGUI>(true)?.text;
      lines.Add($"row {i}: local {IsLocal(slot)} ai {(AiSlot(slot) is { } a ? a.BattleSlotId + " scheme " + (a.SetSchemeIdentifier ?? "-") : "no")} faction {FactionOf(slot)} multiplayer {Multiplayer(slot)} cell '{label}'");
    }
    var slots = LobbyHook.Lobby?.PlayerSlots;
    for (var i = 0; slots != null && i < slots.Count; i++)
    {
      var sl = slots[i];
      string info;
      try
      {
        var setup = sl?.AssignedSetupSlot;
        info = $"slot {i}: local {sl?.IsLocalPlayerSlot} state {sl?.SlotState} setup {(setup != null)} localOcc {setup?.IsOccupiedByLocalPlayer} ai {setup?.IsOccupiedByAI} faction {setup?.BattleSetup?.ChosenFaction} type {setup?.SetupType} id {sl?.AssignedBattleSlotId}";
      }
      catch (Exception e)
      {
        info = $"slot {i}: {e.Message}";
      }
      lines.Add(info);
    }
    lines.Add("header cell " + (lobby.Find("ColumnLabelContainer/" + HeaderName) != null));
    lines.Add(RandomArmy.Describe());
    lines.Add("status " + Status);
    return string.Join("\n", lines);
  }
}

/// <summary>Dev bridge (Dev.Bridge = true): commands from BepInEx/config/SchemePicker/dev-cmd.txt, results to dev-out.txt.</summary>
internal static class Bridge
{
  static float _next;
  static string Dir => Path.Combine(BepInEx.Paths.ConfigPath, "SchemePicker");

  internal static void Tick()
  {
    if (!Plugin.Cfg.Bridge.Value || Time.unscaledTime < _next)
    {
      return;
    }
    _next = Time.unscaledTime + 0.5f;
    var cmd = Path.Combine(Dir, "dev-cmd.txt");
    if (!File.Exists(cmd))
    {
      return;
    }
    var lines = File.ReadAllLines(cmd);
    File.Delete(cmd);
    var output = new List<string>();
    foreach (var line in lines.Where(l => l.Trim() != ""))
    {
      string result;
      try
      {
        var parts = line.Trim().Split(' ', 2);
        result = parts[0] switch
        {
          "state" => Picker.Describe(),
          "rows" => Picker.Layout(),
          "open" => Picker.OpenLocal(),
          "openai" => Picker.OpenAi(parts.Length > 1 ? int.Parse(parts[1]) : 0),
          "close" => Close(),
          "list" => string.Join("\n", Picker.Shown.Select((s, i) => $"{i}: {s.Title} ({s.Id}) yours {s.Yours} freehand {s.Freehand} active {s.Active}")),
          "pick" => Picker.PickShown(int.Parse(parts[1])),
          _ => "unknown command",
        };
      }
      catch (Exception e)
      {
        result = "error: " + e.Message;
      }
      output.Add($"[{DateTime.Now:HH:mm:ss}] {line.Trim()}");
      output.Add(result);
    }
    Directory.CreateDirectory(Dir);
    File.WriteAllLines(Path.Combine(Dir, "dev-out.txt"), output);
  }

  static string Close()
  {
    Picker.CloseList();
    return "closed";
  }

}
