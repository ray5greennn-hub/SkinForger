using Il2CppSpine;
using MelonLoader;
using SkinForger.Main.Pure;
using UnityEngine;

namespace SkinForger.Main.Unity;

/// <summary>
/// Writes one game scene's enemies into SkinCreator\Images\Scene&lt;NN&gt;.
///
/// The work itself is the Dump every costume already uses — <see cref="DumpSession.Run"/> against a
/// skeleton and the atlas it draws from. Only the way the skeletons are FOUND is new, and it is new for one
/// reason: an enemy has no show prefab in any config table, so <see cref="GamePrefabs.PrefabsOf"/> has
/// nothing to say about it. <see cref="EnemyCatalog"/> answers that instead, from the game's own asset
/// catalog, and what arrives here is a list of folders, each with the prefabs to spawn and the atlas pages
/// those prefabs are expected to carry.
///
/// Knowing the expected pages is what makes this affordable. Map 1 alone names 230 note prefabs, and every
/// prefab of a group draws from the same one or two pages; spawning all of them would be 229 instantiations
/// for nothing. A group therefore stops as soon as every page the catalog promised has been written, which
/// in practice is after the first prefab or two.
///
/// While this runs, newly spawned Spine objects are NOT given a skin. The character Dump gets that from
/// SkinForger.Core's DumpIsolation, which patches DumpCostume by name and knows nothing about enemies; the
/// same guarantee is made here directly, because reading the game's own art is the whole point of a Dump
/// and a half-applied skin on a prefab spawned a moment ago would be read straight back out into the PNGs.
/// </summary>
public static class EnemyDump
{
    private const string Prefix = "[SkinForge][Main][Enemies]";

    /// <summary>
    /// How many prefabs of one group may fail to load before the rest are skipped.
    ///
    /// A group whose prefabs are not addressable by their bare name is a group SkinForger cannot reach at
    /// all, and 230 identical warnings in the log say it no better than three do.
    /// </summary>
    private const int GiveUpAfterFailures = 3;

    /// <summary>
    /// How many prefabs in a row may add no new page before the rest of the group is skipped.
    ///
    /// Most note groups have no page of their own: fifteen of map 2's seventeen draw from the map's one
    /// shared atlas, so there is nothing for the catalog to promise and nothing to wait for. A few spawns
    /// settle what the group draws from, and the rest of its hundred-odd prefabs would each cost an
    /// instantiation to learn the same thing again. A group that IS still missing a page the catalog named
    /// keeps going regardless of this — that case is road-and-air, where the second picture only turns up
    /// several prefabs in.
    /// </summary>
    private const int StopAfterQuietSpawns = 3;

    /// <summary>
    /// The most prefabs one group may ever cost, however many pages are still missing.
    ///
    /// A page the catalog names but no spawned prefab draws is a page that is not Spine, or belongs to
    /// something the game builds another way. Without this, hunting for it would spawn all 78 prefabs of
    /// map 8's biggest group to come back with nothing.
    /// </summary>
    private const int MostSpawnsPerGroup = 24;

    /// <summary>Dumps one scene. Returns what each atlas produced, in the order they were written.</summary>
    public static List<DumpResult> DumpScene(EnemyScene? scene, MainLayout layout)
    {
        var results = new List<DumpResult>();
        if (scene == null) return results;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pages = new List<EnemyRoster.SheetRow>();
        int spawned = 0, skipped = 0;

        // Nothing spawned while this runs may be given a skin: the Dump must read the game's own art.
        bool autoApply = SkeletonHooks.AutoApply;
        SkeletonHooks.AutoApply = false;
        try
        {
            foreach (EnemyGroup group in scene.Groups)
            {
                int failures = 0, quiet = 0, tries = 0;
                foreach (string prefab in group.Prefabs)
                {
                    bool missing = group.Atlases.Any(atlas => !done.Contains(atlas));
                    bool worthIt = missing || quiet < StopAfterQuietSpawns;
                    if (!worthIt || failures >= GiveUpAfterFailures || tries >= MostSpawnsPerGroup)
                    {
                        skipped++;
                        continue;
                    }

                    int before = done.Count;
                    spawned++;
                    tries++;
                    bool ok = GamePrefabs.Spawn(prefab, copy =>
                    {
                        foreach (Skeleton skeleton in SkeletonHooks.SkeletonsIn(copy))
                            foreach ((string atlas, Texture2D texture) in SkeletonHooks.AtlasesOf(skeleton))
                            {
                                if (!done.Add(atlas)) continue;
                                DumpResult one = DumpSession.Run(skeleton, texture, scene.Name, atlas, layout, shadow: false);
                                results.Add(one);
                                pages.Add(new EnemyRoster.SheetRow(atlas, one.Parts, texture.width, texture.height));
                            }
                    });
                    if (!ok) failures++;
                    quiet = done.Count == before ? quiet + 1 : 0;
                }

                List<string> unwritten = group.Atlases.Where(atlas => !done.Contains(atlas)).ToList();
                if (unwritten.Count > 0)
                    MelonLogger.Msg($"{Prefix} {scene.Name}/{group.Folder}: {unwritten.Count} page(s) the catalog names " +
                                    $"were never drawn by a spawned prefab ({string.Join(", ", unwritten.Take(4))}) — " +
                                    "they are not Spine, or they belong to a prefab the game spawns another way");
            }
        }
        finally { SkeletonHooks.AutoApply = autoApply; }

        WriteIndex(scene, pages, layout);

        int written = results.Sum(result => result.Written);
        MelonLogger.Msg($"{Prefix} {scene.Name}: {written} image(s) from {results.Count} atlas(es); " +
                        $"{spawned} prefab(s) spawned, {skipped} skipped once their pages were written, " +
                        $"in {clock.ElapsedMilliseconds} ms");
        return results;
    }

    /// <summary>
    /// Writes what-is-in-here.txt at the top of the scene's folder: every page, how many pictures it has,
    /// and whatever its own name gives away. Rewritten on every Dump, because it describes what is there
    /// now; it is SkinForger's own note, not any of the author's work.
    /// </summary>
    private static void WriteIndex(EnemyScene scene, List<EnemyRoster.SheetRow> pages, MainLayout layout)
    {
        if (pages.Count == 0) return;
        try
        {
            string folder = Path.Combine(layout.Images, scene.Name);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, EnemyRoster.IndexFileName),
                EnemyRoster.WhatIsInHere(scene.Name, EnemyRoster.DescriptionOf(scene.Code), pages));
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {scene.Name}: {EnemyRoster.IndexFileName} could not be written: " +
                                exception.GetBaseException().Message);
        }
    }
}
