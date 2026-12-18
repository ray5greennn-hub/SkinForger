using System.Text.Json;

namespace SkinForger.Main.Pure;

/// <summary>
/// Which skin each game scene's enemies are showing: <c>SavedEnemy.json</c> in SkinCreator.
///
/// A separate file and a separate class, deliberately. <see cref="SelectionStore"/> holds the character and
/// elfin choices in the two dictionaries SkinForger.Core reads AND writes (DumpIsolation swaps them while a
/// Dump runs, CreatorWindowHooks rewrites a click into a Skin Library position). Its constructor shape, its
/// two files and the <c>elfin</c> flag that picks between them are a contract Core binds to by name; adding
/// a third category to it would change all three at once. Enemies therefore sit beside it rather than
/// inside it, and nothing Core already does has to be touched or re-checked.
///
/// The FORMAT is the same as the other two on purpose — <c>{ "1": 0, "8": -1 }</c>, index to position,
/// -1 for the game's own art — so a player who has learnt one file has learnt all three, and the same
/// writer (<see cref="SelectionStore.SaveTo"/>) does the writing.
///
/// The index is the scene's own number (<see cref="EnemyRoster.IndexOf"/>), not its position in a list, so
/// a scene the game adds later cannot move anyone else's saved choice.
/// Pure (no Unity).
/// </summary>
public sealed class EnemyStore
{
    /// <summary>The file, beside Saved.json and SavedElfin.json.</summary>
    public const string FileName = "SavedEnemy.json";

    private readonly Dictionary<int, int> _chosen;
    private readonly string _file;

    public EnemyStore(MainLayout layout) : this(layout, new Dictionary<int, int>()) { }

    public EnemyStore(MainLayout layout, Dictionary<int, int> chosen)
    {
        _file = Path.Combine(layout.CreatorRoot, FileName);
        _chosen = chosen;
    }

    /// <summary>Where the choices are kept.</summary>
    public string File => _file;

    /// <summary>The live choices, for anything that has to look at all of them at once.</summary>
    public Dictionary<int, int> Live => _chosen;

    /// <summary>Reads the file. An unreadable one loads as "nothing chosen", never as an exception.</summary>
    public void Load()
    {
        _chosen.Clear();
        if (!System.IO.File.Exists(_file)) return;
        try
        {
            var stored = JsonSerializer.Deserialize<Dictionary<string, int>>(System.IO.File.ReadAllBytes(_file));
            if (stored == null) return;
            foreach ((string key, int value) in stored)
                if (int.TryParse(key, out int index)) _chosen[index] = value;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            _chosen.Clear();
        }
    }

    /// <summary>The chosen position of one scene, or <see cref="SelectionStore.Original"/>.</summary>
    public int Get(int index) => _chosen.TryGetValue(index, out int value) ? value : SelectionStore.Original;

    /// <summary>Sets one choice and writes the file, so it survives a crash like the other two.</summary>
    public void Set(int index, int position)
    {
        _chosen[index] = position;
        Save();
    }

    /// <summary>Puts every scene back to the game's own art.</summary>
    public void Clear()
    {
        foreach (int index in _chosen.Keys.ToList()) _chosen[index] = SelectionStore.Original;
        Save();
    }

    public void Save() => SelectionStore.SaveTo(_chosen, _file);

    /// <summary>Every scene that is not showing the game's own art.</summary>
    public IEnumerable<int> Replaced() =>
        _chosen.Where(pair => pair.Value != SelectionStore.Original).Select(pair => pair.Key).OrderBy(index => index);

    public int Count => _chosen.Count;
}
