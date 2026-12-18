using MelonLoader;
using SkinForger.Main.Pure;
using UnityEngine;

namespace SkinForger.Main.Unity;

/// <summary>
/// Puts a cut-up page back together: the game's own page with the author's pieces painted into it.
///
/// This is the other half of <see cref="SpriteSheet"/>. A map's scenery lives on one packed page, the
/// Dump cut that page into a folder of single pictures, and this builds the page the game will actually
/// sample from — a copy of the game's own, with every picture the author has drawn blitted into the
/// rectangle it came out of.
///
/// Why composing beats repacking, and it is not a close call. The sprites that read from a page already
/// know their rectangles, and those rectangles live in Sprite objects all over the scene. Repacking
/// would move every piece and leave every one of those rectangles pointing at the wrong pixels. Painting
/// over the page in place changes nothing anyone is holding: the layout is the game's, to the pixel, and
/// a picture the author has not touched is still the game's own pixels in the same place.
///
/// Built once per page and kept, because a song puts the same page in front of thousands of sprites.
/// </summary>
public static class SpriteSheets
{
    private const string Prefix = "[SkinForge][Main][Backgrounds]";

    /// <summary>A sheet and the folder its pictures are in.</summary>
    private readonly record struct Known(SpriteSheet Sheet, string Folder);

    /// <summary>Page name -> the sheet that was cut from it. Rebuilt when the chosen backgrounds change.</summary>
    private static Dictionary<string, Known>? _sheets;
    private static string _sheetsFrom = string.Empty;

    /// <summary>Live page instance id -> the page composed for it.</summary>
    private static readonly Dictionary<int, Texture2D> Composed = new();

    private static readonly HashSet<string> Logged = new(StringComparer.Ordinal);

    /// <summary>Drops every composed page and re-reads the folders (a Reload, or a choice changed).</summary>
    public static void Forget()
    {
        foreach (Texture2D page in Composed.Values)
            try { if (page != null && page.Pointer != IntPtr.Zero) UnityEngine.Object.Destroy(page); }
            catch (Exception) { }
        Composed.Clear();
        _sheets = null;
        _sheetsFrom = string.Empty;
        Logged.Clear();
    }

    /// <summary>
    /// The page to use in place of <paramref name="live"/>, or null when no chosen background has one
    /// cut from it. The answer is remembered per page, so the thousandth sprite costs a lookup.
    /// </summary>
    public static Texture2D? ComposedFor(Texture2D? live)
    {
        if (live == null || live.Pointer == IntPtr.Zero) return null;
        string name = live.name ?? string.Empty;
        if (name.Length == 0 || name.StartsWith("SkinForger:", StringComparison.Ordinal)) return null;

        Dictionary<string, Known> sheets = Sheets();
        if (sheets.Count == 0) return null;

        int id = live.GetInstanceID();
        if (Composed.TryGetValue(id, out Texture2D? had))
            return had != null && had.Pointer != IntPtr.Zero ? had : null;

        if (!sheets.TryGetValue(OtherPictures.FileStemOf(name), out Known known) ||
            !known.Sheet.Matches(name, live.width, live.height))
            return null;

        Texture2D? built = Compose(live, known);
        Composed[id] = built!;   // a null is remembered too: the next sprite must not try again
        return built;
    }

    /// <summary>
    /// The folders that may hold a cut-up page: the chosen backgrounds, and Images\Other.
    ///
    /// Images\Other is here because the "pictures on screen" list cuts a packed sprite page up the same
    /// way a map's scenery is cut (2026-11-26). Nothing else changes: a folder under Other with a
    /// sprites.json in it is a cut-up page, and one without is just a folder of loose pictures.
    /// </summary>
    private static IEnumerable<string> Roots()
    {
        string packages = SkinFiles.PackageOtherPictures ?? string.Empty;
        if (packages.Length > 0) yield return packages;
        string own = Path.Combine(SkinForgerMod.Layout.Images, OtherPictures.FolderName);
        yield return own;
        foreach (string folder in SkinForgerMod.SelectedBackgroundFolders()) yield return folder;
    }

    /// <summary>The sheets of every folder that can hold one, read once per choice.</summary>
    private static Dictionary<string, Known> Sheets()
    {
        List<string> folders = Roots().ToList();
        string from = string.Join("|", folders);
        if (_sheets != null && from == _sheetsFrom) return _sheets;

        var found = new Dictionary<string, Known>(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in folders)
        {
            try
            {
                if (!SkinFiles.DirectoryExists(folder)) continue;
                foreach (string inside in SkinFiles.GetDirectories(folder))
                {
                    string file = Path.Combine(inside, SpriteSheet.FileName);
                    if (!SkinFiles.Exists(file)) continue;
                    SpriteSheet? sheet = SpriteSheet.Read(SkinFiles.ReadAllBytes(file));
                    if (sheet == null) continue;
                    found[OtherPictures.FileStemOf(sheet.Texture)] = new Known(sheet, inside);
                }
            }
            catch (Exception exception)
            {
                MelonLogger.Warning($"{Prefix} could not read {folder}: {exception.GetBaseException().Message}");
            }
        }
        _sheets = found;
        _sheetsFrom = from;
        if (found.Count > 0 && Logged.Add("sheets|" + from))
            MelonLogger.Msg($"{Prefix} {found.Count} cut-up page(s) ready: {string.Join(", ", found.Keys.Take(4))}");
        return found;
    }

    /// <summary>The game's page with the author's pieces painted in, or null when none of them is there.</summary>
    private static Texture2D? Compose(Texture2D live, Known known)
    {
        try
        {
            byte[]? page = TextureBridge.ToRgba(live, out int width, out int height);
            if (page == null)
            {
                Warn(known, "the game's page could not be read");
                return null;
            }

            int painted = 0, scaled = 0;
            foreach (SpriteSlot slot in known.Sheet.Slots())
            {
                string file = Path.Combine(known.Folder, slot.Name + ".png");
                if (!SkinFiles.Exists(file)) continue;   // untouched: the game's own pixels stay
                byte[]? picture = TextureBridge.LoadPng(file, out int pictureWidth, out int pictureHeight);
                if (picture == null) continue;

                if (slot.Rotation != 0)
                    picture = PixelMath.RotateClockwise(picture, pictureWidth, pictureHeight, slot.Rotation,
                                                        out pictureWidth, out pictureHeight);
                if (pictureWidth != slot.Rect.Width || pictureHeight != slot.Rect.Height)
                {
                    picture = PixelMath.Scale(picture, pictureWidth, pictureHeight, slot.Rect.Width, slot.Rect.Height);
                    pictureWidth = slot.Rect.Width;
                    pictureHeight = slot.Rect.Height;
                    scaled++;
                }
                PixelMath.Blit(page, width, height, picture, pictureWidth, pictureHeight, slot.Rect.X, slot.Rect.Y);
                painted++;
            }

            if (painted == 0) return null;

            Texture2D made = TextureBridge.FromRgba(page, width, height, linear: false,
                name: "SkinForger:Sheet:" + OtherPictures.FileStemOf(known.Sheet.Texture));
            SkinForgerMod.ApplyTextureSettings(made);
            MelonLogger.Msg($"{Prefix} {Path.GetFileName(known.Folder)}: {painted} piece(s) painted into the " +
                            $"game's {width}x{height} page" +
                            (scaled > 0 ? $", {scaled} of them scaled to fit their place on it" : string.Empty));
            return made;
        }
        catch (Exception exception)
        {
            Warn(known, exception.GetBaseException().Message);
            return null;
        }
    }

    private static void Warn(Known known, string what)
    {
        if (Logged.Add("warn|" + known.Folder + "|" + what))
            MelonLogger.Warning($"{Prefix} {Path.GetFileName(known.Folder)}: {what}");
    }
}
