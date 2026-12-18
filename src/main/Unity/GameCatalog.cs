using MelonLoader;
using SkinForger.Main.Pure;
using UnityEngine;

namespace SkinForger.Main.Unity;

/// <summary>
/// Finds the game's Addressables catalog and reads the paths out of it, once.
///
/// Read LAZILY. The file is about 13 MB, which is nothing to read but is not worth reading at start-up
/// for lists most sessions never open. The first time the Enemies or Backgrounds list is drawn, or one is
/// dumped, it is read and kept; a Reload forgets it, the same as every other list.
///
/// Opened read-only, and nothing the game owns is ever written.
/// </summary>
public static class GameCatalog
{
    private const string Prefix = "[SkinForge][Main][Catalog]";

    /// <summary>Where Unity puts the Addressables catalog, under StreamingAssets.</summary>
    public const string CatalogFolder = "aa";

    private static List<string>? _paths;
    private static string _problem = string.Empty;

    /// <summary>Every interesting asset path, read on first use. Empty when the catalog could not be read.</summary>
    public static IReadOnlyList<string> Paths => _paths ??= Read();

    /// <summary>Why the list is empty, for a window to show instead of nothing at all.</summary>
    public static string Problem { get { _ = Paths; return _problem; } }

    /// <summary>Forgets the paths; the next use reads the catalog again (after a Reload).</summary>
    public static void Forget()
    {
        _paths = null;
        _problem = string.Empty;
    }

    /// <summary>The catalog files. Normally exactly one.</summary>
    public static List<string> Files()
    {
        var files = new List<string>();
        try
        {
            string folder = Path.Combine(Application.streamingAssetsPath, CatalogFolder);
            if (!Directory.Exists(folder)) return files;
            files.AddRange(Directory.GetFiles(folder, "catalog*.json", SearchOption.TopDirectoryOnly));
            files.Sort(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} the catalog folder could not be listed: {exception.GetBaseException().Message}");
        }
        return files;
    }

    private static List<string> Read()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        List<string> files = Files();
        if (files.Count == 0)
        {
            _problem = "the game's asset catalog was not found under StreamingAssets\\" + CatalogFolder;
            MelonLogger.Warning($"{Prefix} {_problem}");
            return new List<string>();
        }

        var paths = new List<string>();
        foreach (string file in files)
        {
            try { paths.AddRange(CatalogPaths.AllIn(File.ReadAllText(file))); }
            catch (Exception exception)
            {
                MelonLogger.Warning($"{Prefix} {Path.GetFileName(file)}: {exception.GetBaseException().Message}");
            }
        }
        if (paths.Count == 0) _problem = "the catalog was read but names nothing SkinForger can dump";
        MelonLogger.Msg($"{Prefix} {paths.Count} path(s) from {files.Count} catalog file(s) in {clock.ElapsedMilliseconds} ms");
        return paths;
    }
}
