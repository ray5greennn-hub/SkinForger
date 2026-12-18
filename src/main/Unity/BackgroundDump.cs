using Il2CppSpine;
using MelonLoader;
using SkinForger.Main.Pure;
using UnityEngine;
using UnityEngine.UI;

namespace SkinForger.Main.Unity;

/// <summary>
/// Writes one background into SkinCreator\Images\Bg&lt;Name&gt;.
///
/// A background is not one kind of thing, and the Dump has to write both:
///
///   * the main menu's backgrounds are SPINE. main_bg_mutown.atlas.txt sits beside the prefab, so each
///     page goes through the same <see cref="DumpSession"/> every costume uses, into its own subfolder
///     with the manifest that names its parts.
///   * a map is SPRITES. In the game's source assets they look like one .psd per cloud, lamp-post and
///     manhole — and Unity packs them, at build time, into one page per map. So a map arrives here as a
///     single 2048x2048 jigsaw, and writing that out is what the creator got on his first dump
///     ("BgMap05Christmas is just one big atlas picture", 2026-11-25). Every sprite knows its own
///     rectangle on that page, so the page is CUT UP: one PNG per piece, in a folder named after the
///     page, beside a sprites.json that records where each piece goes back.
///     A texture that carries exactly one picture — a lobby's backdrop, a raw image — skips all that and
///     is written whole, which is the simpler thing to edit when it is available.
///
/// The two never collide: a page's parts are always inside a subfolder, loose pictures are always at the
/// root, and the replacement reads them by different routes for exactly that reason.
///
/// The sidecar's size is the thing that makes the loose half safe. A picture is matched back by the
/// texture's NAME, and the game names a lot of things "bg" and "cloud" — map 2 and map 6 both do. The
/// recorded size is compared against the live texture's size, so map 2's picture is not put on map 6's
/// sky. It is the GAME's size, never the author's: an author who draws a bigger picture is still matched.
/// </summary>
public static class BackgroundDump
{
    private const string Prefix = "[SkinForge][Main][Backgrounds]";

    /// <summary>What the sidecar calls a picture taken straight off a renderer.</summary>
    public const string PictureKind = "Background";

    /// <summary>Dumps one background. Returns how many files were written.</summary>
    public static int Dump(BackgroundEntry? background, MainLayout layout)
    {
        if (background == null) return 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string folder = Path.Combine(layout.Images, background.Name);

        var pages = new List<EnemyRoster.SheetRow>();
        var pictures = new List<string>();
        var sheets = new List<string>();
        int written = 0, kept = 0;

        // Nothing spawned while this runs may be given a skin: the Dump must read the game's own art.
        bool autoApply = SkeletonHooks.AutoApply;
        SkeletonHooks.AutoApply = false;
        try
        {
            bool spawned = GamePrefabs.Spawn(background.Prefab, copy =>
            {
                var doneAtlas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Skeleton skeleton in SkeletonHooks.SkeletonsIn(copy))
                    foreach ((string atlas, Texture2D texture) in SkeletonHooks.AtlasesOf(skeleton))
                    {
                        if (!doneAtlas.Add(atlas)) continue;
                        DumpResult one = DumpSession.Run(skeleton, texture, background.Name, atlas, layout, shadow: false);
                        written += one.Written;
                        pages.Add(new EnemyRoster.SheetRow(atlas, one.Parts, texture.width, texture.height));
                    }

                foreach ((Texture2D texture, List<Sprite> sprites) in TexturesOf(copy))
                {
                    string stem = MainLayout.SafeFileName(OtherPictures.FileStemOf(texture.name));
                    if (stem.Length == 0 || DumpNaming.IsCensoredName(stem)) continue;

                    if (WholePicture(texture, sprites))
                    {
                        switch (WritePicture(folder, stem, texture, background))
                        {
                            case 1: written++; pictures.Add(stem); break;
                            case 0: kept++; pictures.Add(stem); break;
                        }
                        continue;
                    }
                    (int wrote, int had) = WriteSheet(folder, stem, texture, sprites, background);
                    written += wrote;
                    kept += had;
                    if (wrote + had > 0) sheets.Add($"{stem}  ({wrote + had} piece(s) of a {texture.width}x{texture.height} page)");
                }
            });
            if (!spawned)
            {
                MelonLogger.Warning($"{Prefix} {background.Name}: the game could not load \"{background.Prefab}\"");
                return 0;
            }
        }
        finally { SkeletonHooks.AutoApply = autoApply; }

        WriteIndex(background, pages, pictures, sheets, folder);

        MelonLogger.Msg($"{Prefix} {background.Name}: {written} written, {kept} kept; " +
                        $"{pages.Count} Spine page(s), {pictures.Count} whole picture(s), " +
                        $"{sheets.Count} cut-up page(s), in {clock.ElapsedMilliseconds} ms -> {folder}");
        return written;
    }

    /// <summary>
    /// Every texture the prefab draws that is NOT part of a Spine atlas, each with the sprites that read
    /// from it. Inactive objects included — a map keeps pieces switched off until their moment.
    ///
    /// Grouped by TEXTURE rather than listed per renderer, because the question the Dump has to answer
    /// about each one is "how many pictures are on this page", and that cannot be answered one renderer
    /// at a time.
    /// </summary>
    private static List<(Texture2D Texture, List<Sprite> Sprites)> TexturesOf(GameObject root)
    {
        var byTexture = new Dictionary<int, (Texture2D Texture, List<Sprite> Sprites)>();
        var seenSprite = new HashSet<int>();

        void Note(Texture2D? texture, Sprite? sprite)
        {
            if (texture == null || texture.Pointer == IntPtr.Zero) return;
            if (texture.width <= 0 || texture.height <= 0) return;
            string name = texture.name ?? string.Empty;
            if (name.Length == 0) return;
            if (name.StartsWith("SkinForger:", StringComparison.Ordinal)) return;   // our own work
            int id = texture.GetInstanceID();
            if (!byTexture.TryGetValue(id, out var entry))
                byTexture[id] = entry = (texture, new List<Sprite>());
            if (sprite != null && sprite.Pointer != IntPtr.Zero && seenSprite.Add(sprite.GetInstanceID()))
                entry.Sprites.Add(sprite);
        }

        foreach (SpriteRenderer renderer in root.GetComponentsInChildren<SpriteRenderer>(true))
        {
            Sprite? sprite = Safe(() => renderer.sprite);
            Note(Safe(() => sprite?.texture), sprite);
        }
        foreach (Image image in root.GetComponentsInChildren<Image>(true))
        {
            Sprite? sprite = Safe(() => image.sprite);
            Note(Safe(() => sprite?.texture), sprite);
        }
        foreach (RawImage raw in root.GetComponentsInChildren<RawImage>(true))
            Note(Safe(() => raw.texture?.TryCast<Texture2D>()), null);

        return byTexture.Values.ToList();
    }

    /// <summary>
    /// Whether this texture holds one picture and nothing else, so it can be written whole.
    ///
    /// True for a raw image (no sprite at all) and for a sprite that covers its texture corner to corner.
    /// Anything else is a packed page, and writing it whole is what gave the creator a 2048x2048 jigsaw.
    /// </summary>
    private static bool WholePicture(Texture2D texture, List<Sprite> sprites)
    {
        if (sprites.Count == 0) return true;
        if (sprites.Count > 1) return false;
        try
        {
            Rect rect = sprites[0].textureRect;
            return RotationOf(sprites[0]) == 0 &&
                   Mathf.RoundToInt(rect.x) == 0 && Mathf.RoundToInt(rect.y) == 0 &&
                   Mathf.RoundToInt(rect.width) == texture.width &&
                   Mathf.RoundToInt(rect.height) == texture.height;
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// Cuts a packed page into one PNG per sprite and writes sprites.json beside them.
    /// Returns (written, kept) — a picture already there is the author's and is never written over.
    /// </summary>
    private static (int Written, int Kept) WriteSheet(string folder, string stem, Texture2D texture,
        List<Sprite> sprites, BackgroundEntry background)
    {
        int written = 0, kept = 0;
        string into = Path.Combine(folder, stem);
        try
        {
            byte[]? page = TextureBridge.ToRgba(texture, out int pageWidth, out int pageHeight);
            if (page == null)
            {
                MelonLogger.Warning($"{Prefix} {background.Name}/{stem}: the page could not be read");
                return (0, 0);
            }

            var slots = new List<SpriteSlot>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Sprite sprite in sprites)
            {
                string name = MainLayout.SafeFileName(sprite.name ?? string.Empty);
                if (name.Length == 0 || DumpNaming.IsCensoredName(name)) continue;
                if (!used.Add(name)) continue;   // two renderers on one sprite is one picture

                int rotation = RotationOf(sprite);
                if (!SpriteSheet.CanTurn(rotation))
                {
                    MelonLogger.Warning($"{Prefix} {background.Name}/{stem}/{name}: the packer mirrored this " +
                                        "one, which SkinForger cannot undo, so it is left out");
                    continue;
                }

                Rect rect = sprite.textureRect;
                int width = Mathf.RoundToInt(rect.width), height = Mathf.RoundToInt(rect.height);
                // Unity counts from the BOTTOM-left of a texture and SkinForger from the top-left.
                int top = pageHeight - Mathf.RoundToInt(rect.y) - height;
                var placed = new PixelRect(Mathf.RoundToInt(rect.x), top, width, height)
                    .ClampedTo(pageWidth, pageHeight);
                if (placed.IsEmpty) continue;
                slots.Add(new SpriteSlot(name, placed, rotation));

                string png = Path.Combine(into, name + ".png");
                if (File.Exists(png)) { kept++; continue; }

                byte[] piece = PixelMath.Crop(page, pageWidth, pageHeight, placed);
                int pieceWidth = placed.Width, pieceHeight = placed.Height;
                if (rotation != 0)
                    piece = PixelMath.RotateClockwise(piece, pieceWidth, pieceHeight, 360 - rotation,
                                                      out pieceWidth, out pieceHeight);
                if (TextureBridge.SavePng(png, piece, pieceWidth, pieceHeight)) written++;
            }

            if (slots.Count == 0) return (0, 0);
            Directory.CreateDirectory(into);
            File.WriteAllText(Path.Combine(into, SpriteSheet.FileName),
                SpriteSheet.TextOf(texture.name ?? stem, pageWidth, pageHeight, slots));
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {background.Name}/{stem}: {exception.GetBaseException().Message}");
        }
        return (written, kept);
    }

    /// <summary>How far clockwise the packer turned a sprite, in degrees. 0 for almost everything.</summary>
    private static int RotationOf(Sprite sprite)
    {
        try
        {
            if (!sprite.packed) return 0;
            // This Unity's SpritePackingRotation is { None, FlipHorizontal, FlipVertical, Rotate180,
            // Any }: the only real turn in it is the half turn. A mirror is not a turn, and "Any" does
            // not say which was used, so neither can be undone and both are left out with a word in the
            // log rather than written out wrong.
            return sprite.packingRotation switch
            {
                SpritePackingRotation.None => 0,
                SpritePackingRotation.Rotate180 => 180,
                _ => -1,
            };
        }
        catch (Exception) { return 0; }
    }

    /// <summary>1 written, 0 already there and kept, -1 could not be read.</summary>
    private static int WritePicture(string folder, string stem, Texture2D texture, BackgroundEntry background)
    {
        string png = Path.Combine(folder, stem + ".png");
        string sidecar = Path.Combine(folder, stem + ".json");
        try
        {
            if (File.Exists(png))
            {
                // A Dump FILLS IN what is missing and never writes over a picture the author has drawn.
                // The sidecar is still filled in for a picture that has none, which is the one thing that
                // can be added to someone else's work without changing it.
                if (!File.Exists(sidecar)) WriteSidecar(sidecar, texture, background);
                return 0;
            }
            byte[]? pixels = TextureBridge.ToRgba(texture, out int width, out int height);
            if (pixels == null)
            {
                MelonLogger.Warning($"{Prefix} {background.Name}/{stem}: the texture could not be read");
                return -1;
            }
            if (!TextureBridge.SavePng(png, pixels, width, height)) return -1;
            WriteSidecar(sidecar, texture, background);
            return 1;
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {background.Name}/{stem}: {exception.GetBaseException().Message}");
            return -1;
        }
    }

    /// <summary>
    /// The sidecar beside a loose picture, in the shape <see cref="OtherPictures.Describe"/> reads.
    /// The size is the GAME's, and it is what stops one map's "bg" from landing on another's.
    /// </summary>
    private static void WriteSidecar(string path, Texture2D texture, BackgroundEntry background)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,
                "{\n" +
                "  \"version\": 1,\n" +
                $"  \"dumpedWidth\": {texture.width},\n" +
                $"  \"dumpedHeight\": {texture.height},\n" +
                $"  \"kind\": \"{PictureKind}\",\n" +
                $"  \"source\": \"{background.Prefab}\"\n" +
                "}\n");
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {Path.GetFileName(path)}: {exception.GetBaseException().Message}");
        }
    }

    private static void WriteIndex(BackgroundEntry background, List<EnemyRoster.SheetRow> pages,
        List<string> pictures, List<string> sheets, string folder)
    {
        if (pages.Count == 0 && pictures.Count == 0 && sheets.Count == 0) return;
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, BackgroundRoster.IndexFileName),
                BackgroundIndex(background, pages, pictures, sheets));
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {background.Name}: {BackgroundRoster.IndexFileName} " +
                                $"could not be written: {exception.GetBaseException().Message}");
        }
    }

    private static string BackgroundIndex(BackgroundEntry background, List<EnemyRoster.SheetRow> pages,
        List<string> pictures, List<string> sheets)
    {
        var lines = new List<string>
        {
            $"SkinForger - {background.Name}  ({BackgroundRoster.DescriptionOf(background)})",
            new string('-', 78),
            string.Empty,
        };
        if (pictures.Count > 0)
        {
            lines.Add("PICTURES - one PNG per piece of scenery, named as the game names its texture.");
            lines.Add("Edit them where they are. The .json beside each one records how big the game's own");
            lines.Add("picture was; leave it alone, it is what keeps this map's sky off another map.");
            lines.Add("You may draw bigger than the original - the size in the .json is not your size.");
            lines.Add(string.Empty);
            foreach (string stem in pictures.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                lines.Add("  " + stem + ".png");
            lines.Add(string.Empty);
        }
        if (sheets.Count > 0)
        {
            lines.Add("CUT-UP PAGES - the game packs a map's scenery into one big picture, so each of these");
            lines.Add("folders is one packed page already cut into its pieces. Edit the single PNGs inside.");
            lines.Add("sprites.json says where each piece goes back; leave it alone and do not rename a PNG.");
            lines.Add("A piece CANNOT grow: its place on the page is fixed and the scenery beside it is a few");
            lines.Add("pixels away, so a bigger drawing is scaled down into the space it owns.");
            lines.Add(string.Empty);
            foreach (string sheet in sheets.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                lines.Add("  " + sheet);
            lines.Add(string.Empty);
        }
        if (pages.Count > 0)
        {
            lines.Add("SPINE PAGES - each folder is one page of the game's art, named as the game names it.");
            lines.Add("Do not rename a folder: that name is how SkinForger finds your picture again.");
            lines.Add(string.Empty);
            int width = Math.Max(8, pages.Max(page => page.Atlas.Length));
            foreach (EnemyRoster.SheetRow page in pages.OrderBy(p => p.Atlas, StringComparer.OrdinalIgnoreCase))
                lines.Add($"  {page.Atlas.PadRight(width)}  {page.Parts,4} picture(s)  {page.Width}x{page.Height}");
            lines.Add(string.Empty);
        }
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static T? Safe<T>(Func<T?> get) where T : class
    {
        try { return get(); }
        catch (Exception) { return null; }
    }
}
