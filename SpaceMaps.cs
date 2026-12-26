namespace DoW4.SchemePicker;

/// <summary>Maps where only some armies can play (a mod with maps of its own). None in this build.</summary>
internal static class SpaceMaps
{
  internal static readonly string[] Entries = Array.Empty<string>();

  internal static bool IsSpace(string? id) => false;

  internal static string[] Keys() => Array.Empty<string>();
}
