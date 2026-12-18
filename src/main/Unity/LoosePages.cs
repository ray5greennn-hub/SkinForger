using MelonLoader;
using Il2CppSpine;
using Il2CppSpine.Unity;
using SkinForger.Main.Pure;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkinForger.Main.Unity;

/// <summary>
/// Spine pages that belong to no costume, dumped and replaced the costume way (2026-11-26, user:
/// "others 里面能导出小图就导出小图").
///
/// The "pictures on screen" list can show any texture the game draws, and a lot of them are Spine atlas
/// PAGES: char_1_cheer, for instance, is the 2048x1024 sheet of the cheering girl who stands beside the
/// stage. Writing that page out as one flat PNG is writing out a jigsaw -- the creator opened it, found
/// forty drawings in one picture, and could not edit any of them ("大图根本没法修改").
///
/// The cut already exists. SkinForger's costume Dump splits a Spine page into one PNG per part, each with
/// its own anchor and a manifest naming it, and the replacement path reads exactly that shape back. All
/// this does is point that machinery at a page nobody owns, using the PAGE's own name as the folder name:
///
///     Images\char_1_cheer\    manifest.json + hair.png, face.png, ... + their .json anchors
///
/// Putting it back costs nothing new either. Every Spine object in a song already goes through
/// ApplySkeletonByAtlas, which asks TryFindSelectedSkin which folder owns the page it is drawing; a folder
/// shaped like this one answers that question, so the parts are composed, anchored and expanded by the
/// same code a character's are. The folder is named after the PAGE, which is what answers that question.
///
/// 2026-12-07: the parts used to sit in a subfolder of the same name, because that made the folder look
/// exactly like a costume's. It also made the creator double-click twice to reach his own pictures
/// ("有两个 1110 你可以看见"), so a loose page is now flat -- one folder, pictures in it. Folders dumped
/// before that day still read, and a dump flattens one on the way past (see Flatten).
/// </summary>
public static class LoosePages
{
    private const string Prefix = "[SkinForge][Main][LoosePage]";

    /// <summary>Page name -> the folder that holds its parts. Built once; a Reload drops it.</summary>
    private static Dictionary<string, string>? _folders;

    /// <summary>Re-reads Images on the next lookup. Called from ReloadAssets, with every other cache.</summary>
    public static void Forget() => _folders = null;

    /// <summary>
    /// The folder holding a loose page's parts, or empty. Costumes are excluded by shape rather than by
    /// a list: a costume's folder is named after the CHARACTER and holds pages named after atlases, so
    /// "the folder and the page inside it share a name" is true only of one of these.
    /// </summary>
    public static string FolderFor(string atlasName)
    {
        if (string.IsNullOrEmpty(atlasName)) return string.Empty;
        Dictionary<string, string> known = Folders();
        return known.TryGetValue(atlasName, out string? folder) ? folder : string.Empty;
    }

    /// <summary>Every loose page the creator has dumped, by folder name. Core's costume check reads it.</summary>
    public static string[] Names() => Folders().Keys.ToArray();

    private static Dictionary<string, string> Folders()
    {
        if (_folders != null) return _folders;
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string images = SkinForgerMod.Layout.Images;
            if (SkinFiles.DirectoryExists(images))
                foreach (string folder in SkinFiles.GetDirectories(images))
                {
                    string name = Path.GetFileName(folder);
                    if (name.Length == 0 || MainLayout.IsReservedFolderName(name)) continue;
                    if (!SkinFiles.Exists(Path.Combine(folder, RegionManifest.FileName))) continue;
                    if (!IsLoosePageFolder(folder, name)) continue;
                    found[name] = folder;
                }
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} Images could not be read: {exception.GetBaseException().Message}");
        }
        _folders = found;
        if (found.Count > 0)
            MelonLogger.Msg($"{Prefix} {found.Count} loose Spine page(s) ready: " +
                            string.Join(", ", found.Keys.Take(6)));
        return found;
    }

    /// <summary>
    /// A folder under Images that holds ONE page's parts, in either shape:
    ///   flat (since 2026-12-07)  Images\char_1_cheer\hair.png
    ///   nested (older folders)   Images\char_1_cheer\char_1_cheer\hair.png
    /// A costume is excluded by shape, not by a list: its folder is named after the CHARACTER and always
    /// holds at least one atlas folder, so "no page folder inside, pictures lying straight in it" is true
    /// of a loose page only.
    /// </summary>
    private static bool IsLoosePageFolder(string folder, string name)
    {
        if (SkinFiles.DirectoryExists(Path.Combine(folder, name))) return true;   // the older, nested shape
        foreach (string sub in SkinFiles.GetDirectories(folder))
        {
            string child = Path.GetFileName(sub);
            if (child.Equals(DumpNaming.ReplacedFolder, StringComparison.OrdinalIgnoreCase) ||
                child.Equals(DumpNaming.ThumbnailFolder, StringComparison.OrdinalIgnoreCase) ||
                MainLayout.IsReservedFolderName(child)) continue;
            return false;   // an atlas folder of its own: this is a costume
        }
        return SkinFiles.GetFiles(folder, "*.png", SearchOption.TopDirectoryOnly).Length > 0;
    }

    /// <summary>
    /// Dumps the live Spine page called <paramref name="textureName"/> into Images\&lt;page&gt;\.
    ///
    /// Returns how many pictures were written, or -1 when nothing on screen draws that page -- which is a
    /// different answer from 0 ("it was found and every picture was already there") and the window says so.
    /// </summary>
    public static int Dump(string textureName)
    {
        string wanted = Bare(textureName);
        if (wanted.Length == 0) return -1;

        bool autoApply = SkeletonHooks.AutoApply;
        SkeletonHooks.AutoApply = false;   // a dump must not race the replacement sweep
        try
        {
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (!scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root == null || root.Pointer == IntPtr.Zero) continue;
                    foreach (Skeleton skeleton in SkeletonHooks.SkeletonsIn(root))
                        foreach ((string atlas, Texture2D texture) in SkeletonHooks.AtlasesOf(skeleton))
                        {
                            if (!atlas.Equals(wanted, StringComparison.OrdinalIgnoreCase)) continue;
                            Flatten(Path.Combine(SkinForgerMod.Layout.Images, wanted), wanted);
                            DumpResult result = DumpSession.Run(skeleton, texture, wanted, wanted,
                                                                SkinForgerMod.Layout, shadow: false, flat: true);
                            _folders = null;   // the folder it just wrote has to be findable at once
                            MelonLogger.Msg($"{Prefix} {wanted}: {result.Written} written, " +
                                            $"{result.Parts} part(s) on the page");
                            return result.Written;
                        }
                }
            }
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {wanted}: {exception.GetBaseException().Message}");
            return -1;
        }
        finally { SkeletonHooks.AutoApply = autoApply; }
        return -1;
    }

    /// <summary>
    /// Moves an older, nested folder's pictures up one level and rewrites its manifest, so the folder has
    /// the flat shape before a dump plans anything.
    ///
    /// This is not tidying for its own sake. A flat dump of a folder that is still nested would find NO
    /// picture where it is about to write, write fresh ones cut from the game, and leave the author's
    /// edited copies sitting unreferenced in the inner folder -- a dump that destroys drawings, which is
    /// the one thing a Dump must never do. Nothing is overwritten here either: a name that already exists
    /// up top is left where it is and reported.
    /// </summary>
    private static void Flatten(string folder, string page)
    {
        string inner = Path.Combine(folder, page);
        if (!Directory.Exists(inner)) return;

        int moved = 0, blocked = 0;
        try
        {
            foreach (string file in Directory.GetFiles(inner))
            {
                string target = Path.Combine(folder, Path.GetFileName(file));
                if (File.Exists(target)) { blocked++; continue; }
                File.Move(file, target);
                moved++;
            }

            string manifestPath = Path.Combine(folder, RegionManifest.FileName);
            if (File.Exists(manifestPath))
            {
                RegionManifest manifest = RegionManifest.Read(manifestPath);
                string prefix = page + "\\";
                int rewritten = 0;
                foreach (RegionManifestEntry entry in manifest.Regions)
                {
                    string value = RegionManifest.Normalize(entry.File);
                    if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    entry.File = value[prefix.Length..];
                    rewritten++;
                }
                if (rewritten > 0) manifest.Write(manifestPath);
                MelonLogger.Msg($"{Prefix} {page}: flattened -- {moved} file(s) moved up, " +
                                $"{rewritten} manifest entry/entries rewritten" +
                                (blocked > 0 ? $", {blocked} left alone (a file of that name was already up there)" : string.Empty));
            }

            if (Directory.GetFiles(inner).Length == 0 && Directory.GetDirectories(inner).Length == 0)
                Directory.Delete(inner);
            _folders = null;
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {page}: could not be flattened ({exception.GetBaseException().Message}); " +
                                "the folder is left as it is and still works nested");
        }
    }

    /// <summary>"char_1_cheer.png" -> "char_1_cheer": a page name as the Dump turns it into a folder.</summary>
    private static string Bare(string? value)
    {
        string name = MainLayout.SafeFileName(value ?? string.Empty);
        if (name.Equals("unnamed", StringComparison.Ordinal)) return string.Empty;
        int dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }
}
