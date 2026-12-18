using MelonLoader;
using SkinForger.Main.Pure;

namespace SkinForger.Main.Unity;

/// <summary>
/// Turns the game's Addressables catalog into the Backgrounds list: the maps songs are played on, and
/// the main menu's own. The parsing is <see cref="BackgroundRoster"/> and is checked offline; the catalog
/// is read by <see cref="GameCatalog"/>, once and shared with the enemies.
/// </summary>
public static class BackgroundCatalog
{
    private const string Prefix = "[SkinForge][Main][Backgrounds]";

    private static List<BackgroundEntry>? _backgrounds;
    private static string _problem = string.Empty;

    /// <summary>The backgrounds, read on first use.</summary>
    public static IReadOnlyList<BackgroundEntry> Backgrounds => _backgrounds ??= Build();

    /// <summary>Why the list is empty, for the window to show instead of nothing at all.</summary>
    public static string Problem { get { _ = Backgrounds; return _problem; } }

    /// <summary>The roster rows the window draws from.</summary>
    public static IReadOnlyList<RosterEntry> Entries => BackgroundRoster.Entries(Backgrounds);

    /// <summary>One background by the row it is on, or null.</summary>
    public static BackgroundEntry? Of(int row) => Backgrounds.FirstOrDefault(background => background.Row == row);

    /// <summary>One background by its Images folder name, or null.</summary>
    public static BackgroundEntry? Named(string? name) =>
        string.IsNullOrEmpty(name)
            ? null
            : Backgrounds.FirstOrDefault(background =>
                background.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Forgets the list; the next use reads the catalog again (after a Reload).</summary>
    public static void Forget()
    {
        _backgrounds = null;
        _problem = string.Empty;
    }

    private static List<BackgroundEntry> Build()
    {
        List<BackgroundEntry> found = BackgroundRoster.Parse(GameCatalog.Paths);
        if (found.Count == 0)
            _problem = GameCatalog.Problem.Length > 0
                ? GameCatalog.Problem
                : "the catalog was read but names no background SkinForger can dump";
        else
            MelonLogger.Msg($"{Prefix} {found.Count} background(s): " +
                            $"{found.Count(b => !b.Home)} map(s), {found.Count(b => b.Home)} main-menu");
        return found;
    }
}
