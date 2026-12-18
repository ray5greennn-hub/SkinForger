namespace SkinForger.Main.Pure;

/// <summary>One background the player can repaint.</summary>
/// <param name="Row">Its position in the list. For the window only — the choice is stored by
/// <paramref name="Name"/>, so adding a background later cannot move anyone else's.</param>
/// <param name="Name">The folder under SkinCreator\Images: <c>BgMap01</c>, <c>BgHomeMutown</c>.</param>
/// <param name="Prefab">What the game calls it, and what the Dump spawns: <c>scene_01</c>.</param>
/// <param name="Home">The main menu's background, rather than a map a song is played on.</param>
public sealed record BackgroundEntry(int Row, string Name, string Prefab, bool Home)
{
    public override string ToString() => $"{Name} ({Prefab})";
}

/// <summary>
/// The backgrounds: the maps songs are played on, and the main menu's own.
///
/// Where the list comes from. Same place as the enemies — the game's Addressables catalog — and for the
/// same reason: a background is a prefab the game loads by name, so it has to be addressable, and the
/// catalog is where every addressable name is written down. Nothing here needs a song to be playing.
///
/// What counts as a background, exactly:
///
///   * a prefab under Data\GameScenes whose name begins with <c>scene_</c>. That is the game's own
///     convention and the boss config uses the same spelling (scene_01 ... scene_12), so it is a rule
///     the game already agrees with rather than one invented here. It takes in the seasonal and
///     collaboration variants of a map for free — scene_05_christmas, scene_10_miku, scene_10_rin_len,
///     scene_touhou_black — which is exactly what "do not miss the special charts" asked for.
///   * <c>dave_game_main</c>, the one map that does not follow that convention (a collaboration built
///     its own way, under a folder spelled "Enviroment"). Named here rather than guessed at.
///   * a prefab under UI\PnlHome\Backgrounds whose name ends in <c>_lobby</c>. The sibling prefabs in
///     those folders (bg_Ocean_Coral, bg_Ocean_fx ...) are pieces the lobby itself puts together.
///
/// Left out: the result panel, and the hit-point ring (HitPoints_NN) — the ring is the thing you aim at,
/// not scenery, and a creator looking for "the map" would not expect to find it here.
///
/// A background is NOT one kind of thing, and that is the whole difficulty of this feature:
///   * a lobby is Spine (main_bg_mutown.atlas.txt beside the prefab), so it is replaced the way a
///     costume is — one composed atlas page, parts looked up through a manifest;
///   * a map is loose sprites, one .psd per cloud and lamp-post, with no atlas anywhere. Those are
///     replaced the way Images\Other already is: matched by the texture's own name.
/// The Dump writes whichever it finds, into the one folder, and says which is which.
/// Pure (no Unity): the caller hands over the catalog's asset paths.
/// </summary>
public static class BackgroundRoster
{
    /// <summary>Every background folder begins with this, so one glance says what it is.</summary>
    public const string FolderPrefix = "Bg";

    /// <summary>Where the maps live in the catalog.</summary>
    public const string MapsRoot = CatalogPaths.GameScenesRoot;

    /// <summary>Where the main menu's backgrounds live.</summary>
    public const string HomeRoot = CatalogPaths.HomeBackgroundsRoot;

    /// <summary>The one map whose prefab does not start with "scene_".</summary>
    public const string DaveMap = "dave_game_main";

    /// <summary>Folders under a scene that hold no background.</summary>
    public static readonly string[] NotBackground = { "ResultPanel" };

    /// <summary>The plain-language index written at the top of a background's folder.</summary>
    public const string IndexFileName = EnemyRoster.IndexFileName;

    /// <summary>Every path in the catalog, from the one shared pass.</summary>
    public static List<string> AssetPathsIn(string? catalogText) => CatalogPaths.AllIn(catalogText);

    /// <summary>The backgrounds, maps first in the game's own order, then the main menu's.</summary>
    public static List<BackgroundEntry> Parse(IEnumerable<string>? assetPaths)
    {
        var maps = new List<string>();
        var home = new List<string>();
        if (assetPaths != null)
            foreach (string path in assetPaths)
            {
                if (TryMap(path, out string map)) { if (!maps.Contains(map, StringComparer.OrdinalIgnoreCase)) maps.Add(map); }
                else if (TryHome(path, out string lobby)) { if (!home.Contains(lobby, StringComparer.OrdinalIgnoreCase)) home.Add(lobby); }
            }

        maps.Sort(StringComparer.OrdinalIgnoreCase);
        home.Sort(StringComparer.OrdinalIgnoreCase);

        var entries = new List<BackgroundEntry>();
        foreach (string prefab in maps) entries.Add(new BackgroundEntry(entries.Count, FolderNameOf(prefab, false), prefab, false));
        foreach (string prefab in home) entries.Add(new BackgroundEntry(entries.Count, FolderNameOf(prefab, true), prefab, true));
        return entries;
    }

    /// <summary>A map's prefab name, or false when the path is not one.</summary>
    public static bool TryMap(string? path, out string prefab)
    {
        prefab = string.Empty;
        if (!Inside(path, MapsRoot, out string rest)) return false;
        foreach (string excluded in NotBackground)
            if (rest.Contains("/" + excluded + "/", StringComparison.OrdinalIgnoreCase)) return false;
        if (!rest.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) return false;

        string name = rest[(rest.LastIndexOf('/') + 1)..^".prefab".Length];
        if (DumpNaming.IsCensoredName(name)) return false;
        if (!name.StartsWith("scene_", StringComparison.OrdinalIgnoreCase) &&
            !name.Equals(DaveMap, StringComparison.OrdinalIgnoreCase)) return false;
        prefab = name;
        return true;
    }

    /// <summary>A main-menu background's prefab name, or false.</summary>
    public static bool TryHome(string? path, out string prefab)
    {
        prefab = string.Empty;
        if (!Inside(path, HomeRoot, out string rest)) return false;
        if (!rest.EndsWith("_lobby.prefab", StringComparison.OrdinalIgnoreCase)) return false;
        string name = rest[(rest.LastIndexOf('/') + 1)..^".prefab".Length];
        if (DumpNaming.IsCensoredName(name)) return false;
        prefab = name;
        return true;
    }

    private static bool Inside(string? path, string root, out string rest)
    {
        rest = string.Empty;
        if (string.IsNullOrEmpty(path)) return false;
        int at = path!.IndexOf(root, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return false;
        rest = path[(at + root.Length)..].Replace('\\', '/');
        return rest.Length > 0;
    }

    /// <summary>
    /// The folder under SkinCreator\Images.
    ///
    /// Readable, because the creator has to open it: scene_05_christmas becomes BgMap05Christmas and
    /// bg_mutown_lobby becomes BgHomeMutown. Derived by rule rather than from a table, so a map the game
    /// adds later gets a sensible folder without anyone editing a list — and derived from the PREFAB,
    /// which never changes, so a folder keeps its name across game versions.
    /// </summary>
    public static string FolderNameOf(string? prefab, bool home)
    {
        string name = (prefab ?? string.Empty).Trim();
        if (name.Length == 0) return FolderPrefix;
        if (home)
        {
            // bg_mutown_lobby -> Mutown ; bg_Ocean_lobby -> Ocean
            string middle = name;
            if (middle.StartsWith("bg_", StringComparison.OrdinalIgnoreCase)) middle = middle[3..];
            if (middle.EndsWith("_lobby", StringComparison.OrdinalIgnoreCase)) middle = middle[..^"_lobby".Length];
            return FolderPrefix + "Home" + Camel(middle);
        }
        // scene_05_christmas -> Map05Christmas ; dave_game_main -> MapDaveGameMain
        string tail = name.StartsWith("scene_", StringComparison.OrdinalIgnoreCase) ? name[6..] : name;
        return FolderPrefix + "Map" + Camel(tail);
    }

    /// <summary>Underscore-separated words joined up, each starting with a capital. Digits stay as they are.</summary>
    public static string Camel(string value)
    {
        var built = new System.Text.StringBuilder();
        foreach (string word in value.Split('_', StringSplitOptions.RemoveEmptyEntries))
            built.Append(char.ToUpperInvariant(word[0])).Append(word[1..]);
        return built.ToString();
    }

    /// <summary>What a background is, in a few words, for the window and the index file.</summary>
    public static string DescriptionOf(BackgroundEntry? entry) =>
        entry == null ? string.Empty
        : entry.Home ? "the main menu's own background"
        : "a map songs are played on (" + entry.Prefab + ")";

    /// <summary>The window's rows.</summary>
    public static List<RosterEntry> Entries(IEnumerable<BackgroundEntry> backgrounds) =>
        backgrounds.Select(background => new RosterEntry(background.Row, background.Name)).ToList();
}
