using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SkinForger.SkinPackages;

/// <summary>
/// Where a picture's placement record is written down, for everyone who reads one.
///
/// There are two shapes, and both are the author's:
///   <c>&lt;part&gt;.json</c>  next to the picture -- one file per picture, and it WINS where it exists.
///   <c>anchors.json</c>    one file for the whole folder, under "parts": { "&lt;picture&gt;": { ... } }
///                          (a frame-by-frame skin's rule, 2026-11-20; every loose Spine page since
///                          2026-12-07).
///
/// 2026-12-07, the reason this class exists: the folder shape was taught to exactly two readers -- Main's
/// RegionAnchorFile and this module's AutoAnchor -- while FOUR more read &lt;part&gt;.json straight off the
/// disk (R4-12's SpecResolver and PartTransforms, PlacementCanvasClamp, EditDetector). Cat skins never had
/// a sidecar, so those four had never had one to lose and nobody noticed. The moment a folder's existing
/// sidecars were folded into one file, the expansion geometry stopped finding an anchor and fell back to
/// "assume the room was added evenly on both sides" -- the author's enlarged frames moved. One reader, one
/// rule, so the next shape cannot be taught to half the project again.
///
/// Reads go through <see cref="VirtualFiles"/>, so a skin mounted from a .sfskin package answers too.
/// </summary>
internal static class AnchorRecords
{
    internal const string FolderFileName = "anchors.json";

    /// <summary>The picture's own sidecar path ("...\body.png" -> "...\body.json").</summary>
    internal static string OwnFileOf(string png) => Path.ChangeExtension(png, ".json");

    /// <summary>The one file that covers the whole folder.</summary>
    internal static string FolderFileOf(string png) =>
        Path.Combine(Path.GetDirectoryName(png) ?? string.Empty, FolderFileName);

    /// <summary>The key a picture has inside the folder file ("...\body_1.png" -> "body_1").</summary>
    internal static string KeyOf(string png) => Path.GetFileNameWithoutExtension(png);

    /// <summary>True when this picture has a record at all, in either shape.</summary>
    internal static bool Exists(string png) => Text(png) != null;

    /// <summary>
    /// This picture's record as JSON text, or null when it has none. A per-image sidecar wins; otherwise
    /// the folder file's entry for it, with the folder's "origin" filled in (the folder file states the
    /// convention once, at the top, and an entry inherits it -- a reader that insists on "top-left" must
    /// not reject an entry for not repeating it).
    /// </summary>
    internal static string? Text(string png)
    {
        if (string.IsNullOrEmpty(png)) return null;
        try
        {
            string own = OwnFileOf(png);
            if (VirtualFiles.FileExists(own)) return VirtualFiles.ReadAllText(own);

            string folder = FolderFileOf(png);
            if (!VirtualFiles.FileExists(folder)) return null;
            if (JsonNode.Parse(VirtualFiles.ReadAllText(folder)) is not JsonObject root ||
                root["parts"] is not JsonObject parts ||
                parts[KeyOf(png)] is not JsonObject entry) return null;

            JsonObject copy = JsonNode.Parse(entry.ToJsonString()) as JsonObject ?? new JsonObject();
            if (copy["origin"] == null && root["origin"] is JsonValue origin &&
                origin.TryGetValue(out string? convention) && !string.IsNullOrWhiteSpace(convention))
                copy["origin"] = convention;
            return copy.ToJsonString();
        }
        catch (Exception) { return null; }   // a hand-edited broken file must never break a build
    }

    /// <summary>
    /// How much room the author says they added on the LEFT and on the TOP of this picture, in pixels:
    /// "extraLeft" / "extraTop" in its own entry, else stated once at the top of the folder file for every
    /// picture in it. Null when they said nothing.
    ///
    /// It is the author's own word for the one thing no measurement can settle -- a part that was REDRAWN
    /// has no original left inside it to find -- and it is read on every load, so editing it moves the
    /// part. AutoAnchor has honoured it since 2026-11-16; the expansion geometry was taught it on
    /// 2026-12-07, because the two were deciding the same picture's placement from different files.
    /// </summary>
    internal static (double Left, double Top)? Extra(string png, double extraWidth, double extraHeight)
    {
        try
        {
            double? left = null, top = null;
            using (JsonDocument? mine = Open(png))
                if (mine != null)
                {
                    left = Number(mine.RootElement, "extraLeft");
                    top = Number(mine.RootElement, "extraTop");
                }
            // Same order as AutoAnchor.AuthorExtra, deliberately: the folder's defaults are consulted only
            // when the picture's own entry says NOTHING, and a side the author did not mention keeps the
            // middle. The two must decide alike, or the anchor and the geometry part company again.
            if (left == null && top == null)
            {
                string folder = FolderFileOf(png);
                if (VirtualFiles.FileExists(folder))
                {
                    using JsonDocument shared = JsonDocument.Parse(VirtualFiles.ReadAllText(folder));
                    left = Number(shared.RootElement, "extraLeft");
                    top = Number(shared.RootElement, "extraTop");
                }
            }
            if (left == null && top == null) return null;
            return (Math.Clamp(left ?? Math.Max(0, extraWidth) / 2, 0, Math.Max(0, extraWidth)),
                    Math.Clamp(top ?? Math.Max(0, extraHeight) / 2, 0, Math.Max(0, extraHeight)));
        }
        catch (Exception) { return null; }
    }

    private static double? Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number) && double.IsFinite(number)
            ? number
            : null;

    /// <summary>
    /// This picture's record, parsed. The caller owns the document and disposes it; null when there is
    /// no record or it cannot be read.
    /// </summary>
    internal static JsonDocument? Open(string png)
    {
        string? text = Text(png);
        if (text == null) return null;
        try { return JsonDocument.Parse(text); }
        catch (JsonException) { return null; }
    }
}
