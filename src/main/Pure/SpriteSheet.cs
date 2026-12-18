using System.Text.Json;
using System.Text.Json.Serialization;

namespace SkinForger.Main.Pure;

/// <summary>One sprite's place on a packed page.</summary>
/// <param name="Name">The sprite's own name, which is the PNG's name.</param>
/// <param name="Rect">Where it sits on the page, in TOP-LEFT pixels like everything else in SkinForger.</param>
/// <param name="Rotation">
/// How far clockwise the packer turned the picture to make it fit, in degrees: 0 for almost everything.
/// The PNG on disk is always the right way up; this is what has to be undone to read it off the page and
/// re-done to put it back.
/// </param>
public sealed record SpriteSlot(string Name, PixelRect Rect, int Rotation)
{
    public override string ToString() => $"{Name} {Rect.Width}x{Rect.Height}@{Rect.X},{Rect.Y}" +
                                         (Rotation == 0 ? string.Empty : $" turned {Rotation}");
}

/// <summary>
/// A page of the game's art that carries MANY pictures, and where each one sits on it.
///
/// Why this exists (2026-11-25, the creator: "BgMap05Christmas is just one big atlas picture"). A map's
/// scenery looked like one texture per cloud and lamp-post in the game's source assets, and it is not:
/// Unity packs them, at build time, into one page called
/// SpriteAtlasTexture-scene_05_christmas-2048x2048-fmt25. Writing that page out is writing out the whole
/// map as a single 2048x2048 jigsaw, which is not something anyone can edit.
///
/// So the Dump cuts it up and the replacement puts it back together. The cut is exact — every sprite
/// knows its own rectangle on the page — and the layout never changes, which is what makes the putting
/// back simple: the composed page is the game's page with some rectangles painted over, so every sprite
/// still finds its picture exactly where it has always been. Nothing is repacked and nothing moves.
///
/// That is also the one limit worth stating plainly: a picture here CANNOT grow. Its rectangle on the
/// page belongs to the page, and the neighbours are a few pixels away. A bigger drawing is scaled down
/// into the rectangle it owns rather than spilling over the scenery beside it.
/// Pure (no Unity).
/// </summary>
public sealed class SpriteSheet
{
    /// <summary>The file written beside the cut-up pictures.</summary>
    public const string FileName = "sprites.json";

    /// <summary>The page's own texture name — what a live texture is matched against.</summary>
    [JsonPropertyName("texture")] public string Texture { get; set; } = string.Empty;

    /// <summary>The page's size. A live page of another size is a different page that shares a name.</summary>
    [JsonPropertyName("width")] public int Width { get; set; }
    [JsonPropertyName("height")] public int Height { get; set; }

    [JsonPropertyName("sprites")] public List<SpriteSheetEntry> Sprites { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string TextOf(string texture, int width, int height, IEnumerable<SpriteSlot> slots)
    {
        var sheet = new SpriteSheet { Texture = texture, Width = width, Height = height };
        foreach (SpriteSlot slot in slots.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
            sheet.Sprites.Add(new SpriteSheetEntry
            {
                Name = slot.Name,
                X = slot.Rect.X, Y = slot.Rect.Y,
                Width = slot.Rect.Width, Height = slot.Rect.Height,
                Rotation = slot.Rotation,
            });
        return JsonSerializer.Serialize(sheet, Options);
    }

    /// <summary>Reads one back. Null when the text is not a sheet; a damaged file never costs an exception.</summary>
    public static SpriteSheet? Read(byte[]? json)
    {
        if (json is not { Length: > 0 }) return null;
        try
        {
            SpriteSheet? sheet = JsonSerializer.Deserialize<SpriteSheet>(json);
            if (sheet == null || sheet.Width <= 0 || sheet.Height <= 0) return null;
            return sheet;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The slots, as the rest of the code works with them.</summary>
    public List<SpriteSlot> Slots() =>
        Sprites.Where(entry => !string.IsNullOrEmpty(entry.Name) && entry.Width > 0 && entry.Height > 0)
               .Select(entry => new SpriteSlot(entry.Name,
                   new PixelRect(entry.X, entry.Y, entry.Width, entry.Height), entry.Rotation))
               .ToList();

    /// <summary>Whether a live page is the one this sheet was cut from: the same name and the same size.</summary>
    public bool Matches(string? textureName, int width, int height) =>
        Width == width && Height == height &&
        OtherPictures.FileStemOf(Texture).Equals(OtherPictures.FileStemOf(textureName),
                                                 StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The rotations the packer can apply that SkinForger can undo. Anything else is left on the page:
    /// a picture written out mirrored would be a picture the author cannot work with, and silently
    /// writing one is worse than saying it was skipped.
    /// </summary>
    public static bool CanTurn(int rotation) => rotation is 0 or 90 or 180 or 270;
}

/// <summary>One row of <see cref="SpriteSheet.FileName"/>. Flat, so the file reads well in a diff.</summary>
public sealed class SpriteSheetEntry
{
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("x")] public int X { get; set; }
    [JsonPropertyName("y")] public int Y { get; set; }
    [JsonPropertyName("width")] public int Width { get; set; }
    [JsonPropertyName("height")] public int Height { get; set; }
    [JsonPropertyName("rotation")] public int Rotation { get; set; }
}
