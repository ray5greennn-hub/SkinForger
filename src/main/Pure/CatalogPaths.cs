using System.Text.RegularExpressions;

namespace SkinForger.Main.Pure;

/// <summary>
/// The one pass over the game's Addressables catalog.
///
/// Two features are built on that file now — the enemies and the backgrounds — and a third would be as
/// well. It is about 13 MB, and asking it two questions by reading it twice is 13 MB of waste for no
/// reason, so the reading and the pattern live here and each roster filters the result for what it wants.
///
/// Only four kinds of path are kept, which is what makes a 13 MB file cheap to work with: the prefabs
/// SkinForger can spawn, and the Spine atlas and skeleton files that say a prefab is worth spawning.
/// Everything else in the catalog — tens of thousands of songs, covers, voice clips — never enters a list.
/// Pure (no Unity): the caller hands over the text.
/// </summary>
public static class CatalogPaths
{
    /// <summary>The maps songs are played on, their enemies and their bosses.</summary>
    public const string GameScenesRoot = "Data/GameScenes/";

    /// <summary>The main menu's backgrounds.</summary>
    public const string HomeBackgroundsRoot = "UI/PnlHome/Backgrounds/";

    /// <summary>
    /// Every interesting path, in the order the catalog lists them. The character class excludes the
    /// quote, so a match can never run past the end of the JSON string it started inside.
    /// </summary>
    public static List<string> AllIn(string? catalogText)
    {
        var paths = new List<string>();
        if (string.IsNullOrEmpty(catalogText)) return paths;
        foreach (Match match in Interesting.Matches(catalogText!))
            paths.Add(match.Value);
        return paths;
    }

    private static readonly Regex Interesting = new(
        "(?:" + Regex.Escape(GameScenesRoot) + "|" + Regex.Escape(HomeBackgroundsRoot) + ")" +
        @"[^""]+?\.(?:prefab|atlas\.txt|skel\.bytes|skel\.txt)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
}
