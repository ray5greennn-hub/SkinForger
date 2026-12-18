using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;

namespace SkinForger.SkinPackages;

/// <summary>
/// Cuts a PACKED SPRITE PAGE out of the "pictures on screen" list into one small picture per sprite
/// (2026-11-26, user: "others 里面能导出小图就导出小图。大图根本没法修改").
///
/// Unity packs a scene's small pictures into one big page at BUILD time, so what the game draws is a
/// 2048x2048 jigsaw and what the creator wants is the one lamp-post on it. Every sprite that reads from
/// the page knows its own rectangle, so the cut is exact and costs nothing but arithmetic.
///
/// The output is the same shape the map backgrounds already use, because the Main already knows how to
/// put that shape back:
///
///     Images\Other\&lt;page&gt;\        one PNG per sprite + sprites.json
///
/// sprites.json records where each piece came from, and the Main's SpriteSheets paints the pieces the
/// creator has edited back into a copy of the GAME's page -- nothing is ever repacked, so every sprite
/// in the scene still finds its picture exactly where it has always been. The one limit that follows:
/// a piece cannot be drawn bigger than its place on the page. A bigger drawing is scaled back down.
///
/// CONTRACT: the field names written here are the ones SkinForger.Main's Pure\SpriteSheet.cs reads
/// (texture / width / height / sprites[] of name,x,y,width,height,rotation), and the rectangle is in
/// TOP-LEFT pixels, which is SkinForger's convention everywhere and NOT Unity's. Renaming a field on
/// either side makes every cut-up page stop being replaced, in silence.
/// Analysis\sheet-schema-parity.py checks that the two sides still agree.
/// </summary>
internal static class OtherSheetDump
{
    private const string Prefix = "[SkinForge][Seen][Sheet]";

    /// <summary>The file written beside the pieces. Must equal SpriteSheet.FileName in the Main.</summary>
    internal const string SheetFile = "sprites.json";

    /// <summary>One sprite's place on the page, in SkinForger's top-left pixels.</summary>
    private readonly record struct Slot(string Name, int X, int Y, int Width, int Height, int Rotation);

    /// <summary>What a cut did, for the line the window shows.</summary>
    internal readonly record struct Result(bool Cut, int Written, int Kept, string Folder, string Problem);

    private static Result NotCut(string why) => new(false, 0, 0, string.Empty, why);

    /// <summary>
    /// Cuts the page if it is worth cutting, into <paramref name="otherFolder"/>\&lt;stem&gt;\.
    ///
    /// "Worth cutting" means the sprites on it do not simply cover the whole thing. A UI picture drawn by
    /// one full-page sprite IS the picture the creator wants, and a Spine page has no sprites at all;
    /// both of those come back Cut=false, and the caller writes the flat PNG it always wrote.
    /// </summary>
    internal static Result Cut(Texture2D page, string otherFolder, string stem)
    {
        List<Sprite> sprites = SpritesOn(page);
        if (sprites.Count == 0) return NotCut("no sprite reads from this picture");
        if (sprites.Count == 1 && CoversAll(sprites[0], page))
            return NotCut("one sprite covers the whole picture");

        string into = Path.Combine(otherFolder, stem);
        int written = 0, kept = 0;
        try
        {
            Color32[] pixels = RoleSkins.ReadBack(page);
            int pageWidth = page.width, pageHeight = page.height;
            if (pixels.Length != pageWidth * pageHeight)
                return NotCut("the page could not be read back");

            var slots = new List<Slot>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Sprite sprite in sprites)
            {
                string name = Safe(sprite.name ?? string.Empty);
                if (name.Length == 0 || SfSkinFormat.IsCensoredName(name)) continue;
                if (!used.Add(name)) continue;   // two renderers on one sprite is one picture

                int rotation = RotationOf(sprite);
                if (rotation < 0)
                {
                    MelonLogger.Warning($"{Prefix} {stem}/{name}: the packer mirrored this one, which " +
                                        "SkinForger cannot undo, so it is left out");
                    continue;
                }

                Rect rect = sprite.textureRect;
                int left = Mathf.RoundToInt(rect.x), bottom = Mathf.RoundToInt(rect.y);
                int width = Mathf.RoundToInt(rect.width), height = Mathf.RoundToInt(rect.height);
                // Trim anything hanging off the page rather than dropping the piece: a packer can put a
                // rectangle a pixel past the edge and the sampler clamps it.
                if (left < 0) { width += left; left = 0; }
                if (bottom < 0) { height += bottom; bottom = 0; }
                if (left + width > pageWidth) width = pageWidth - left;
                if (bottom + height > pageHeight) height = pageHeight - bottom;
                if (width <= 0 || height <= 0) continue;

                // Unity counts rows from the BOTTOM of a texture, SkinForger from the top.
                slots.Add(new Slot(name, left, pageHeight - bottom - height, width, height, rotation));

                string file = Path.Combine(into, name + ".png");
                if (File.Exists(file)) { kept++; continue; }   // already the creator's
                if (WritePiece(pixels, pageWidth, left, bottom, width, height, rotation, file)) written++;
            }

            if (slots.Count == 0) return NotCut("none of the sprites on it could be cut out");
            Directory.CreateDirectory(into);
            File.WriteAllText(Path.Combine(into, SheetFile),
                              SheetText(page.name ?? stem, pageWidth, pageHeight, slots));
            MelonLogger.Msg($"{Prefix} {stem}: {slots.Count} piece(s) of a {pageWidth}x{pageHeight} page " +
                            $"({written} written, {kept} kept) -> {into}");
            return new Result(true, written, kept, into, string.Empty);
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {stem}: {exception.GetBaseException().Message}");
            return NotCut(exception.GetBaseException().Message);
        }
    }

    /// <summary>Every loaded sprite that reads from this page, on screen or not.</summary>
    private static List<Sprite> SpritesOn(Texture2D page)
    {
        var found = new List<Sprite>();
        try
        {
            int id = page.GetInstanceID();
            foreach (Sprite sprite in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (sprite == null || sprite.Pointer == IntPtr.Zero) continue;
                Texture2D? texture = sprite.texture;
                if (texture == null || texture.Pointer == IntPtr.Zero) continue;
                if (texture.GetInstanceID() != id) continue;
                found.Add(sprite);
            }
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} the loaded sprites could not be listed: " +
                                exception.GetBaseException().Message);
        }
        return found;
    }

    private static bool CoversAll(Sprite sprite, Texture2D page)
    {
        try
        {
            Rect rect = sprite.textureRect;
            return RotationOf(sprite) == 0 &&
                   Mathf.RoundToInt(rect.x) == 0 && Mathf.RoundToInt(rect.y) == 0 &&
                   Mathf.RoundToInt(rect.width) == page.width &&
                   Mathf.RoundToInt(rect.height) == page.height;
        }
        catch (Exception) { return true; }   // unreadable: treat it as the whole picture and write it flat
    }

    /// <summary>
    /// How far clockwise the packer turned a sprite, or -1 for a turn SkinForger cannot undo.
    /// This Unity's SpritePackingRotation has no Rotate90: the values are None, FlipHorizontal,
    /// FlipVertical, Rotate180 and Any, and a mirrored picture is not one a creator could work with.
    /// </summary>
    private static int RotationOf(Sprite sprite)
    {
        try
        {
            return sprite.packingRotation switch
            {
                SpritePackingRotation.None => 0,
                SpritePackingRotation.Rotate180 => 180,
                _ => -1,
            };
        }
        catch (Exception) { return 0; }
    }

    /// <summary>One piece of the page as its own PNG, the right way up.</summary>
    private static bool WritePiece(Color32[] page, int pageWidth, int left, int bottom,
        int width, int height, int rotation, string file)
    {
        Texture2D? copy = null;
        try
        {
            var piece = new Color32[width * height];
            for (int row = 0; row < height; row++)
                Array.Copy(page, (bottom + row) * pageWidth + left, piece, row * width, width);
            // 180 is the only turn there is, and reversing the pixels is exactly that turn.
            if (rotation == 180) Array.Reverse(piece);

            copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
            copy.SetPixels32(new Il2CppStructArray<Color32>(piece));
            copy.Apply(false, false);
            Il2CppStructArray<byte> png = ImageConversion.EncodeToPNG(copy);
            if (png == null || png.Length == 0) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, (byte[])png);
            return true;
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {Path.GetFileName(file)}: {exception.GetBaseException().Message}");
            return false;
        }
        finally
        {
            if (copy != null) UnityEngine.Object.Destroy(copy);
        }
    }

    /// <summary>sprites.json, in the shape the Main's SpriteSheet reads.</summary>
    private static string SheetText(string texture, int width, int height, List<Slot> slots)
    {
        var lines = new List<string>
        {
            "{",
            "  \"texture\": \"" + Escape(texture) + "\",",
            "  \"width\": " + width + ",",
            "  \"height\": " + height + ",",
            "  \"sprites\": [",
        };
        List<Slot> ordered = slots.OrderBy(slot => slot.Name, StringComparer.OrdinalIgnoreCase).ToList();
        for (int index = 0; index < ordered.Count; index++)
        {
            Slot slot = ordered[index];
            lines.Add("    { \"name\": \"" + Escape(slot.Name) + "\", \"x\": " + slot.X +
                      ", \"y\": " + slot.Y + ", \"width\": " + slot.Width +
                      ", \"height\": " + slot.Height + ", \"rotation\": " + slot.Rotation + " }" +
                      (index < ordered.Count - 1 ? "," : string.Empty));
        }
        lines.Add("  ]");
        lines.Add("}");
        return string.Join(Environment.NewLine, lines);
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string Safe(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
        return name.Trim().TrimEnd('.');
    }
}
