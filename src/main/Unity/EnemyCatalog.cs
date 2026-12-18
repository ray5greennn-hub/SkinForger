using MelonLoader;
using SkinForger.Main.Pure;

namespace SkinForger.Main.Unity;

/// <summary>
/// Turns the game's Addressables catalog into the Enemies list.
///
/// The parsing is <see cref="EnemyRoster"/> and is checked offline; this is only the part that has to know
/// where the file is and must not cost anything until someone asks.
///
/// The catalog itself is read by <see cref="GameCatalog"/>, once and lazily and shared with the
/// backgrounds; this only turns its paths into scenes and remembers the answer.
/// </summary>
public static class EnemyCatalog
{
    private const string Prefix = "[SkinForge][Main][Enemies]";

    private static List<EnemyScene>? _scenes;
    private static string _problem = string.Empty;

    /// <summary>The scenes, read on first use. Empty when the catalog could not be read — see <see cref="Problem"/>.</summary>
    public static IReadOnlyList<EnemyScene> Scenes => _scenes ??= Build();

    /// <summary>Why the list is empty, for the window to show instead of nothing at all.</summary>
    public static string Problem { get { _ = Scenes; return _problem; } }

    /// <summary>The roster rows the window and the selections key on.</summary>
    public static IReadOnlyList<RosterEntry> Entries => EnemyRoster.Entries(Scenes);

    /// <summary>One scene by the index its row carries, or null.</summary>
    public static EnemyScene? Of(int index) => Scenes.FirstOrDefault(scene => scene.Index == index);

    /// <summary>Forgets the list; the next use reads the catalog again (after a Reload).</summary>
    public static void Forget()
    {
        _scenes = null;
        _problem = string.Empty;
    }

    private static List<EnemyScene> Build()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        List<EnemyScene> scenes = EnemyRoster.Parse(GameCatalog.Paths);
        if (scenes.Count == 0)
            _problem = GameCatalog.Problem.Length > 0
                ? GameCatalog.Problem
                : "the catalog was read but names no game scene SkinForger can dump";
        else
            MelonLogger.Msg($"{Prefix} {scenes.Count} scene(s), " +
                            $"{scenes.Sum(s => s.Groups.Count)} group(s), " +
                            $"{scenes.Sum(s => s.Atlases.Count())} atlas(es), " +
                            $"{scenes.Sum(s => s.PrefabCount)} prefab(s) in {clock.ElapsedMilliseconds} ms");
        return scenes;
    }
}
