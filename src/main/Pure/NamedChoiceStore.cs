using System.Text.Json;

namespace SkinForger.Main.Pure;

/// <summary>
/// Which skin each background is showing: <c>SavedBackground.json</c> in SkinCreator.
///
/// Keyed by the folder NAME, not by a number, and that is the one way it differs from the other three
/// selection files. Saved.json and SavedElfin.json are numbered because players' existing files are
/// numbered and the format is frozen; SavedEnemy.json is numbered because a map already has a number of
/// its own that the game gives it. A background has neither — the list mixes twelve maps, their seasonal
/// variants and nine lobbies — so a number would have to be invented, and an invented number is exactly
/// the thing that moves under everyone's saved choice the day the game adds a map. The folder name is
/// derived from the prefab, the prefab does not change, and <c>{ "BgMap01": 0 }</c> can be read by the
/// person whose file it is.
///
/// Unreadable files load as "nothing chosen" rather than throwing, like the other three.
/// Pure (no Unity).
/// </summary>
public sealed class NamedChoiceStore
{
    private readonly Dictionary<string, int> _chosen;
    private readonly string _file;

    public NamedChoiceStore(MainLayout layout, string fileName)
        : this(layout, fileName, new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)) { }

    public NamedChoiceStore(MainLayout layout, string fileName, Dictionary<string, int> chosen)
    {
        _file = Path.Combine(layout.CreatorRoot, fileName);
        _chosen = chosen;
    }

    /// <summary>Where the choices are kept.</summary>
    public string File => _file;

    /// <summary>The live choices, for anything that has to look at all of them at once.</summary>
    public Dictionary<string, int> Live => _chosen;

    public int Count => _chosen.Count;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public void Load()
    {
        _chosen.Clear();
        if (!System.IO.File.Exists(_file)) return;
        try
        {
            var stored = JsonSerializer.Deserialize<Dictionary<string, int>>(System.IO.File.ReadAllBytes(_file));
            if (stored == null) return;
            foreach ((string key, int value) in stored)
                if (!string.IsNullOrWhiteSpace(key)) _chosen[key.Trim()] = value;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            _chosen.Clear();
        }
    }

    /// <summary>The chosen position of one background, or <see cref="SelectionStore.Original"/>.</summary>
    public int Get(string? name) =>
        !string.IsNullOrEmpty(name) && _chosen.TryGetValue(name!, out int value) ? value : SelectionStore.Original;

    /// <summary>Sets one choice and writes the file, so it survives a crash like the other three.</summary>
    public void Set(string name, int position)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        _chosen[name.Trim()] = position;
        Save();
    }

    /// <summary>Puts everything back to the game's own art.</summary>
    public void Clear()
    {
        foreach (string name in _chosen.Keys.ToList()) _chosen[name] = SelectionStore.Original;
        Save();
    }

    public void Save()
    {
        try
        {
            var stored = _chosen.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                                .ToDictionary(pair => pair.Key, pair => pair.Value);
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            string temporary = _file + ".partial";
            System.IO.File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(stored, Options));
            if (System.IO.File.Exists(_file)) System.IO.File.Delete(_file);
            System.IO.File.Move(temporary, _file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A choice that could not be written is still in effect for this session; losing it on the
            // next start is better than taking the window down over a locked file.
        }
    }

    /// <summary>Every background that is not showing the game's own art.</summary>
    public IEnumerable<string> Replaced() =>
        _chosen.Where(pair => pair.Value != SelectionStore.Original)
               .Select(pair => pair.Key)
               .OrderBy(name => name, StringComparer.OrdinalIgnoreCase);
}
