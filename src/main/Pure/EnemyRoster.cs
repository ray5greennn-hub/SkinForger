namespace SkinForger.Main.Pure;

/// <summary>
/// What one page of a scene's art turns out to be, in the terms the game's players use.
///
/// The creator put it plainly on 2026-11-24: Muse Dash's enemies are ordinary enemies and BOSSES, and a
/// boss is the one with a human shape. Everything else a map's folder holds — the heart that heals you,
/// the score pick-up, the wall, an effect — is not an enemy at all, and listing it as one is what made the
/// first dump unreadable.
/// </summary>
public enum EnemyPageKind
{
    /// <summary>The map's boss. The boss config names exactly one per map, group 01.</summary>
    Boss,
    /// <summary>An ordinary enemy: the monsters that come at you on the ground and in the air.</summary>
    Enemy,
    /// <summary>Not an enemy: a pick-up, the wall, an effect.</summary>
    Other,
}

/// <summary>What one path in the game's catalog turned out to be.</summary>
public enum EnemyAsset
{
    /// <summary>Something that can be spawned.</summary>
    Prefab,
    /// <summary>A Spine atlas page: a picture SkinForger can replace, and a name the dump can expect.</summary>
    Atlas,
    /// <summary>Spine skeleton data: proof that the prefabs above it are worth spawning.</summary>
    Skeleton,
}

/// <summary>
/// One folder of enemy prefabs and the Spine atlases reached from it.
/// </summary>
/// <param name="Folder">The asset folder the prefabs sit in, e.g. <c>01/Nodes/0101</c>. Only an identity.</param>
/// <param name="Prefabs">The prefab names to spawn, in the order the game spells them.</param>
/// <param name="Atlases">The atlas pages whose own data lives at or below <paramref name="Folder"/>. It can
/// be empty: a group whose skeletons draw from a page shared with the rest of the map has none of its own,
/// and the dump finds that page by looking at what a spawned prefab actually draws.</param>
public sealed record EnemyGroup(string Folder, IReadOnlyList<string> Prefabs, IReadOnlyList<string> Atlases)
{
    public override string ToString() => $"{Folder}: {Prefabs.Count} prefab(s), {Atlases.Count} atlas(es)";
}

/// <summary>One row of the Enemies list: a game scene and everything that attacks you in it.</summary>
/// <param name="Index">The key SavedEnemy.json uses. Derived from the scene code, never from a position.</param>
/// <param name="Name">The folder under SkinCreator\Images, e.g. <c>Scene01</c>.</param>
/// <param name="Code">The scene as the game's asset paths spell it: <c>01</c> … <c>12</c>, <c>Common</c>.</param>
public sealed record EnemyScene(int Index, string Name, string Code, IReadOnlyList<EnemyGroup> Groups)
{
    public IEnumerable<string> Atlases => Groups.SelectMany(group => group.Atlases).Distinct(StringComparer.OrdinalIgnoreCase);
    public int PrefabCount => Groups.Sum(group => group.Prefabs.Count);
    public override string ToString() => $"{Index}:{Name} ({Groups.Count} group(s))";
}

/// <summary>
/// The game's enemies — every boss and every note — as a list SkinForger can dump and replace.
///
/// Where the list comes from, and why it is not a config table. A character's prefabs are named in the
/// <c>character</c> table, which is why <see cref="PrefabIndex"/> can read them. There is no such table for
/// the things a song throws at you: the boss table (BOSSInfo) names bosses only, and the prefab a note
/// spawns is chosen by the chart at runtime. What DOES name all of them is the game's own Addressables
/// catalog, <c>MuseDash_Data\StreamingAssets\aa\catalog.json</c>, because every one of these prefabs has to
/// be addressable for the game to load it. Reading it is how SkinForger learns the whole list at once,
/// without a song playing and without missing the scenes only one chart ever uses.
///
/// The layout the catalog shows:
///
///   Data/GameScenes/01/Nodes/0101/0101_boss.prefab          the boss of map 1
///                                /anime/spi/0101.atlas.txt  its Spine atlas
///   Data/GameScenes/01/Nodes/0103/010301_road_nor_1.prefab  one of map 1's note enemies
///   Data/GameScenes/Common/s00/0002/000201_road_nor_1.prefab the heart note, in every song
///
/// Two rules decide what is in and what is out, and neither of them guesses from a name:
///
///   * SPINE DATA LEADS. A folder is worth visiting only because a Spine SKELETON or atlas lives at or
///     below it. A prefab with neither has no picture for SkinForger to replace, so it is never spawned.
///     This is what keeps effects, tutorial points and the empty placeholder prefabs out without a list of
///     name patterns that would go stale the first time the game adds one.
///     The skeleton has to count, not only the atlas: map 2 keeps fifteen of its seventeen note groups'
///     pictures in ONE shared page, Nodes\s02Atlas\s02_atlas, and that folder holds no prefab at all.
///     Going by atlases alone found three groups out of seventeen and would have dumped almost nothing.
///   * THE NEAREST FOLDER THAT HAS PREFABS OWNS THE DATA. The atlas of group 0101 sits two folders down
///     in anime\spi; its prefabs sit in 0101 itself. Walking up from the data to the first folder that
///     holds prefabs pairs them without hard-coding "anime/spi", which the game spells four different ways
///     already (anime, anmie, altas, image). Data no prefab folder contains — the shared page again — has
///     no owner and names no group of its own; it is written anyway, by whichever group's skeleton turns
///     out to draw from it.
///
/// Left out on purpose: <c>Environments</c> / <c>Enviroment</c> (the map itself — the background, which is
/// drawn with sprites and is its own feature) and <c>ResultPanel</c> (the victory and fail characters,
/// which belong to the character list).
///
/// Pure (no Unity): the caller hands over the catalog's text, and everything after that is checked offline
/// against the real file.
/// </summary>
public static class EnemyRoster
{
    /// <summary>Every enemy folder under Images starts with this, so one glance says what it is.</summary>
    public const string FolderPrefix = "Scene";

    /// <summary>The scene the notes every song uses belong to: hearts, score notes, gears, long presses.</summary>
    public const string CommonCode = "Common";

    /// <summary>The part of an asset path that says "this is a game scene's own data".</summary>
    public const string ScenesRoot = CatalogPaths.GameScenesRoot;

    /// <summary>Folders under a scene that hold no enemy: the map, and the result panel's characters.</summary>
    public static readonly string[] NotEnemies = { "Environments", "Enviroment", "ResultPanel" };

    /// <summary>
    /// Every asset path in the catalog, from the one shared pass. <see cref="Split"/> ignores anything
    /// that is not under a game scene, so the backgrounds' paths coming through here cost one test each.
    /// </summary>
    public static List<string> AssetPathsIn(string? catalogText) => CatalogPaths.AllIn(catalogText);

    /// <summary>
    /// The scenes, in index order, built from the catalog's asset paths. A scene with no atlas at all is
    /// left out: there is nothing in it SkinForger could replace.
    /// </summary>
    public static List<EnemyScene> Parse(IEnumerable<string>? assetPaths)
    {
        var scenes = new List<EnemyScene>();
        if (assetPaths == null) return scenes;

        // scene code -> folder -> the names in it, one map per kind of asset.
        var prefabs = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
        var atlases = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
        var skeletons = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);

        foreach (string path in assetPaths)
        {
            if (!Split(path, out string code, out string folder, out string name, out EnemyAsset kind)) continue;
            Dictionary<string, Dictionary<string, List<string>>> into = kind switch
            {
                EnemyAsset.Atlas => atlases,
                EnemyAsset.Skeleton => skeletons,
                _ => prefabs,
            };
            if (!into.TryGetValue(code, out Dictionary<string, List<string>>? byFolder))
                into[code] = byFolder = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (!byFolder.TryGetValue(folder, out List<string>? list))
                byFolder[folder] = list = new List<string>();
            if (!list.Contains(name, StringComparer.OrdinalIgnoreCase)) list.Add(name);
        }

        var codes = new List<string>();
        foreach (string code in atlases.Keys.Concat(skeletons.Keys))
            if (!codes.Contains(code, StringComparer.OrdinalIgnoreCase)) codes.Add(code);

        foreach (string code in codes.OrderBy(IndexOf).ThenBy(c => c, StringComparer.OrdinalIgnoreCase))
        {
            Dictionary<string, List<string>> prefabFolders =
                prefabs.TryGetValue(code, out Dictionary<string, List<string>>? found)
                    ? found
                    : new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (prefabFolders.Count == 0) continue;

            // A skeleton makes its owning folder a group; an atlas does that AND names a page to expect.
            var grouped = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            void Claim(Dictionary<string, Dictionary<string, List<string>>> source, bool namesPages)
            {
                if (!source.TryGetValue(code, out Dictionary<string, List<string>>? byFolder)) return;
                foreach ((string dataFolder, List<string> names) in byFolder)
                {
                    string? owner = NearestWithPrefabs(dataFolder, prefabFolders.Keys);
                    if (owner == null) continue;   // nothing can be spawned for it; a sibling group finds it
                    if (!grouped.TryGetValue(owner, out List<string>? list)) grouped[owner] = list = new List<string>();
                    if (!namesPages) continue;
                    foreach (string name in names)
                        if (!list.Contains(name, StringComparer.OrdinalIgnoreCase)) list.Add(name);
                }
            }
            Claim(atlases, namesPages: true);
            Claim(skeletons, namesPages: false);
            if (grouped.Count == 0) continue;

            var groups = new List<EnemyGroup>();
            foreach (string folder in grouped.Keys.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                List<string> spawn = prefabFolders[folder]
                    .Where(name => !DumpNaming.IsCensoredName(name))
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (spawn.Count == 0) continue;
                List<string> pages = grouped[folder]
                    .Where(name => !DumpNaming.IsCensoredName(name))
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                groups.Add(new EnemyGroup(folder, spawn, pages));
            }
            if (groups.Count == 0) continue;
            scenes.Add(new EnemyScene(IndexOf(code), FolderNameOf(code), code, groups));
        }
        return scenes.OrderBy(scene => scene.Index).ToList();
    }

    /// <summary>
    /// Pulls a path apart into the scene it belongs to, the folder it sits in (relative to that scene) and
    /// the asset's own name. False for anything that is not an enemy's prefab, atlas or skeleton.
    /// </summary>
    public static bool Split(string? path, out string code, out string folder, out string name, out EnemyAsset kind)
    {
        code = folder = name = string.Empty;
        kind = EnemyAsset.Prefab;
        if (string.IsNullOrEmpty(path)) return false;

        int at = path!.IndexOf(ScenesRoot, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return false;
        string rest = path[(at + ScenesRoot.Length)..].Replace('\\', '/');

        int slash = rest.IndexOf('/');
        if (slash <= 0) return false;
        code = rest[..slash];
        string inside = rest[(slash + 1)..];
        if (inside.Length == 0) return false;

        int lastSlash = inside.LastIndexOf('/');
        folder = lastSlash < 0 ? string.Empty : inside[..lastSlash];
        string file = lastSlash < 0 ? inside : inside[(lastSlash + 1)..];

        // The map and the result panel are other features' business, whatever depth they appear at.
        foreach (string excluded in NotEnemies)
            if (folder.Equals(excluded, StringComparison.OrdinalIgnoreCase) ||
                folder.StartsWith(excluded + "/", StringComparison.OrdinalIgnoreCase)) return false;

        if (file.EndsWith(".atlas.txt", StringComparison.OrdinalIgnoreCase))
        {
            kind = EnemyAsset.Atlas;
            name = file[..^".atlas.txt".Length];
        }
        else if (file.EndsWith(".skel.bytes", StringComparison.OrdinalIgnoreCase))
        {
            kind = EnemyAsset.Skeleton;
            name = file[..^".skel.bytes".Length];
        }
        else if (file.EndsWith(".skel.txt", StringComparison.OrdinalIgnoreCase))
        {
            kind = EnemyAsset.Skeleton;
            name = file[..^".skel.txt".Length];
        }
        else if (file.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
        {
            kind = EnemyAsset.Prefab;
            name = file[..^".prefab".Length];
        }
        else return false;

        return name.Length > 0 && !DumpNaming.IsCensoredName(name) && !DumpNaming.IsCensoredName(code);
    }

    /// <summary>
    /// The deepest of <paramref name="candidates"/> that is <paramref name="folder"/> or contains it, or
    /// null when none of them does. This is what pairs an atlas buried in anime\spi with the prefabs that
    /// use it, without knowing the name of a single intermediate folder.
    /// </summary>
    public static string? NearestWithPrefabs(string folder, IEnumerable<string> candidates)
    {
        string? best = null;
        foreach (string candidate in candidates)
        {
            bool contains = candidate.Length == 0 ||
                            folder.Equals(candidate, StringComparison.OrdinalIgnoreCase) ||
                            folder.StartsWith(candidate + "/", StringComparison.OrdinalIgnoreCase);
            if (!contains) continue;
            if (best == null || candidate.Length > best.Length) best = candidate;
        }
        return best;
    }

    /// <summary>
    /// The folder under SkinCreator\Images. The scene code is kept as the game spells it, so the folder a
    /// creator opens says which map it is and a package made from it means the same thing everywhere.
    /// </summary>
    public static string FolderNameOf(string? code) =>
        string.IsNullOrWhiteSpace(code) ? FolderPrefix : FolderPrefix + code!.Trim();

    /// <summary>
    /// The key SavedEnemy.json stores a choice under. Taken from the scene CODE, never from a position in
    /// a list: a scene the game adds later must not move everyone else's saved choice. The shared notes
    /// are 0, map 1 is 1, and anything that is not a number is parked above the maps by its first letter.
    /// </summary>
    public static int IndexOf(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return -1;
        string value = code!.Trim();
        if (int.TryParse(value, out int number) && number >= 0) return number;
        if (value.Equals(CommonCode, StringComparison.OrdinalIgnoreCase)) return 0;
        // A named scene (a collaboration's own map) sits past the numbered ones, ordered by its name so
        // the key never depends on which order the catalog happened to list things in.
        int hash = 0;
        foreach (char letter in value.ToLowerInvariant()) hash = hash * 31 + letter;
        return 1000 + (Math.Abs(hash) % 1000);
    }

    /// <summary>The scene a folder name belongs to, or an empty string when it is not an enemy folder.</summary>
    public static string CodeOfFolder(string? folderName) =>
        !string.IsNullOrEmpty(folderName) && folderName!.StartsWith(FolderPrefix, StringComparison.OrdinalIgnoreCase)
            ? folderName[FolderPrefix.Length..]
            : string.Empty;

    // ------------------------------------------------------------------ saying what a folder holds
    //
    // 2026-11-24, the player: "I dumped it, I opened the folder, and I have no idea what any of this is."
    // He was right, and the folder names cannot be fixed: an atlas folder is named after the game's own
    // page because that name is how a part is looked up again when the skin is applied. Renaming 0103 to
    // something readable would mean nothing is ever replaced.
    //
    // So the folder is made to explain itself in what-is-in-here.txt: every page of this map, how many
    // pictures it has, and which of the three things it is -- the boss, an ordinary enemy, or none of the
    // two. The hints claim only what a page's own name actually says; a page named 0105 gets no label,
    // because a wrong one is worse than none.
    //
    // A whole-page reference picture was written beside this until 2026-11-25. It had done its job -- the
    // creator used it to find the boss and the monsters on his first dump -- and he asked for it to go:
    // SkinForger replaces single pictures, never a page, so the sheet was art nobody would ever edit,
    // sitting in a folder whose every other PNG is packed into a .sfskin by name.

    /// <summary>The plain-language index written at the top of a scene's folder.</summary>
    public const string IndexFileName = "what-is-in-here.txt";

    /// <summary>What one scene is, in a few words, for the window and the index file.</summary>
    public static string DescriptionOf(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return string.Empty;
        string value = code!.Trim();
        if (value.Equals(CommonCode, StringComparison.OrdinalIgnoreCase))
            return "the notes every song uses, whatever map it is on - the heart that heals you, " +
                   "the score pick-up, the wall";
        return int.TryParse(value, out int map)
            ? $"map {map}: its boss and the monsters that come at you on it"
            : $"the {value} map: its boss and its monsters";
    }

    /// <summary>
    /// Whatever a page's own name gives away, or an empty string. Deliberately thin: a wrong label is
    /// worse than none, and the reference sheet is the thing that actually answers the question.
    /// </summary>
    public static string HintFor(string? atlasName)
    {
        string name = (atlasName ?? string.Empty).Trim();
        if (name.Length == 0) return string.Empty;
        string lower = name.ToLowerInvariant();

        if (lower.StartsWith("s", StringComparison.Ordinal) && lower.Contains("atlas"))
            return "this map's shared page - several of its enemies draw from it";
        if (lower.Contains("hp")) return "the heart that heals you";
        if (lower.Contains("score")) return "the score pick-up";
        if (lower.Contains("wall")) return "the wall";
        if (lower.Contains("fire")) return "an effect, not an enemy";
        if (IsBossPage(lower)) return "this map's boss";

        bool air = lower.Contains("_air"), road = lower.Contains("_road");
        string where = air ? "in the air, you jump to hit it" : road ? "on the ground" : string.Empty;
        if (lower.Contains("double")) return "the double note" + (where.Length > 0 ? " (" + where + ")" : string.Empty);
        if (where.Length > 0) return "an enemy " + where;
        return "an enemy of this map";
    }

    /// <summary>
    /// A page named after group 01 of its map, which the boss config says is that map's boss:
    /// 0101_boss on scene_01, 0201_boss on scene_02, and so on for all twelve.
    /// </summary>
    public static bool IsBossPage(string lowerName) =>
        lowerName.Length >= 4 && lowerName[..4].All(char.IsDigit) && lowerName[2] == '0' && lowerName[3] == '1';

    /// <summary>
    /// Which of the three a page is. The boss comes from the game's own boss config (one per map, group
    /// 01); the "not an enemy" ones are the handful whose names say outright what they are. Everything
    /// left is an ordinary enemy — which is the honest answer, because a page named 0105 says nothing and
    /// guessing would be worse than the reference sheet the author is being pointed at anyway.
    /// </summary>
    public static EnemyPageKind KindOf(string? atlasName)
    {
        string lower = (atlasName ?? string.Empty).Trim().ToLowerInvariant();
        if (lower.Length == 0) return EnemyPageKind.Other;
        if (IsBossPage(lower)) return EnemyPageKind.Boss;
        if (lower.Contains("hp") || lower.Contains("score") || lower.Contains("wall") || lower.Contains("fire"))
            return EnemyPageKind.Other;
        return EnemyPageKind.Enemy;
    }

    /// <summary>The heading each group of pages is listed under.</summary>
    public static string HeadingOf(EnemyPageKind kind) => kind switch
    {
        EnemyPageKind.Boss => "THE BOSS -- the one with a human shape",
        EnemyPageKind.Enemy => "ORDINARY ENEMIES -- the monsters that come at you",
        _ => "NOT ENEMIES -- pick-ups, the wall, effects",
    };

    /// <summary>One page of a dumped scene, as the index file lists it.</summary>
    public readonly record struct SheetRow(string Atlas, int Parts, int Width, int Height);

    /// <summary>
    /// The index file's text. Pure, so the wording can be read and checked without a game.
    /// </summary>
    public static string WhatIsInHere(string sceneName, string description, IEnumerable<SheetRow> rows)
    {
        var lines = new List<string>
        {
            "SkinForger - " + sceneName + (description.Length > 0 ? "  (" + description + ")" : string.Empty),
            new string('-', 78),
            string.Empty,
            "Every folder beside this file is ONE page of the game's art, named as the game names it.",
            "Do not rename a folder: that name is how SkinForger finds your picture again.",
            string.Empty,
            "The boss is listed first, then the ordinary enemies, then everything that is neither.",
            string.Empty,
        };
        List<SheetRow> listed = rows.OrderBy(row => row.Atlas, StringComparer.OrdinalIgnoreCase).ToList();
        if (listed.Count == 0)
        {
            lines.Add("  (nothing was written - see MelonLoader's log)");
            lines.Add(string.Empty);
            return string.Join(Environment.NewLine, lines) + Environment.NewLine;
        }

        int width = Math.Max(8, listed.Max(row => row.Atlas.Length));
        foreach (EnemyPageKind kind in new[] { EnemyPageKind.Boss, EnemyPageKind.Enemy, EnemyPageKind.Other })
        {
            List<SheetRow> here = listed.Where(row => KindOf(row.Atlas) == kind).ToList();
            if (here.Count == 0) continue;
            lines.Add(HeadingOf(kind));
            foreach (SheetRow row in here)
            {
                string hint = HintFor(row.Atlas);
                lines.Add($"  {row.Atlas.PadRight(width)}  {row.Parts,4} picture(s)  " +
                          $"{row.Width}x{row.Height}".PadRight(12) + (hint.Length > 0 ? "  " + hint : string.Empty));
            }
            lines.Add(string.Empty);
        }
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    /// <summary>The scenes as the roster rows the window draws from.</summary>
    public static List<RosterEntry> Entries(IEnumerable<EnemyScene> scenes) =>
        scenes.Select(scene => new RosterEntry(scene.Index, scene.Name)).ToList();
}
