using MelonLoader;
using SkinForger.Main.Pure;
using UnityEngine;

namespace SkinForger.Main.Unity;

/// <summary>
/// Puts the picture in Images\Cursor back on screen as the game's mouse pointer.
///
/// Until 2026-11-24 the Cursor folder was WRITE-ONLY, exactly as Images\Other had been: Core's CursorDump
/// wrote MouseIcon.png into it and said so in its own summary ("SkinForger cannot put a replaced cursor
/// back into the game yet"), and nothing read it. An author could repaint the arrow, press Reload, and
/// watch the game go on drawing its own — which is what the creator reported.
///
/// Why this needs a path of its own, and cannot ride on OtherTextures: the pointer is not a UI object.
/// Nothing in the scene draws it, so there is no RawImage, Image or SpriteRenderer to find and no texture
/// name to match against. The game never calls Cursor.SetCursor either (the only cursor code in
/// Assembly-CSharp is HideCursor, which only toggles Cursor.visible), so MouseIcon is Unity's DEFAULT
/// cursor, handed to the OS by the player settings before any mod runs. The one way back in is to call
/// Cursor.SetCursor ourselves, which overrides that default for the rest of the session.
///
/// The hotspot is the pixel the click lands on, and it is NOT in the sidecar: the anchorX / anchorY there
/// are the middle of the picture, written by the sidecar writer every dumped image shares. Muse Dash's
/// arrow points up and to the left, so its hotspot is the top-left corner — the Unity default, and what
/// is used unless the author writes hotspotX / hotspotY into MouseIcon.json themselves.
/// </summary>
public static class CursorSkin
{
    private const string Prefix = "[SkinForge][Main][Cursor]";

    /// <summary>The folder under Images. Reserved: it is not a costume, whatever its name looks like.</summary>
    public const string FolderName = "Cursor";

    /// <summary>The game's cursor texture, and so the file name Core's dump writes.</summary>
    public const string PictureName = "MouseIcon";

    /// <summary>
    /// Past this, Windows cannot make a hardware cursor of the picture and Unity falls back to drawing it
    /// in software — which only shows inside the window and lags the real pointer. Worth one line in the
    /// log rather than silence, because "my cursor replacement feels wrong" is otherwise unexplainable.
    /// </summary>
    private const int ComfortableSize = 64;

    private static MainLayout? _layout;
    private static Texture2D? _loaded;
    private static string _applied = string.Empty;
    private static Vector2 _hotspot;
    private static float _nextCheck;

    /// <summary>
    /// How often the override is said again, for as long as the game runs.
    ///
    /// 2026-11-24, the player: the replaced pointer was there while the game was starting and turned back
    /// into the game's own somewhere in the middle, and only a Reload brought it back. The first version
    /// repeated the call three times over the first half-minute and then stopped, on the assumption that
    /// only the engine's own start-up could overwrite it. Whatever actually did it happened later than
    /// that, and there is nothing to detect it with: Unity can SET a cursor and cannot say which one is
    /// showing, so "has ours been replaced?" is not a question that can be asked.
    ///
    /// Saying it again on a timer is therefore the whole mechanism, and it has to carry on for the whole
    /// session. The cost is one native call every two seconds against a 25x29 picture that is already
    /// decoded and resident; the worst a player can now see is two seconds of the game's own arrow.
    /// </summary>
    private const float HeartbeatSeconds = 2f;

    public static void Initialize(MainLayout layout)
    {
        _layout = layout;
        Apply();
    }

    /// <summary>The file the author edits, whether or not it is there.</summary>
    public static string PictureFile =>
        _layout == null ? string.Empty : Path.Combine(_layout.Images, FolderName, PictureName + ".png");

    /// <summary>Re-reads the picture; called from a Reload, like every other folder.</summary>
    public static void Forget()
    {
        _applied = string.Empty;
        _nextCheck = 0f;
        Apply();
    }

    /// <summary>
    /// Says the override again, every couple of seconds, for the whole session.
    ///
    /// See <see cref="HeartbeatSeconds"/> for why it never stops: something in the game puts its own
    /// pointer back partway through start-up, and Unity offers no way to ask which cursor is showing, so
    /// there is nothing to react to — only a claim to keep making. Does nothing at all when the author has
    /// no picture in Images\Cursor, so a player who never used this feature is left alone.
    /// </summary>
    public static void Sweep()
    {
        if (_layout == null || _applied.Length == 0) return;
        float now = Time.unscaledTime;
        if (now < _nextCheck) return;
        _nextCheck = now + HeartbeatSeconds;

        // The picture itself may be gone, which is the fault this whole feature kept tripping over:
        // see Apply(). Saying the override again with a destroyed texture puts the game's own pointer
        // back, so the liveness test has to come first, and reading the file again is the answer.
        if (!Alive(_loaded))
        {
            _loaded = null;
            _applied = string.Empty;
            Apply();
            return;
        }
        try { Cursor.SetCursor(_loaded, _hotspot, CursorMode.Auto); }
        catch (Exception) { }
    }

    /// <summary>
    /// Whether a texture is still there, in Unity's sense rather than C#'s.
    ///
    /// A destroyed UnityEngine.Object keeps a perfectly good managed wrapper and a non-zero Il2Cpp
    /// pointer; what it loses is the native object behind it. The usual SkinForger test —
    /// <c>texture != null &amp;&amp; texture.Pointer != IntPtr.Zero</c> — therefore says "fine" about a
    /// texture that no longer exists. UnityEngine.Object's own implicit bool is the test that knows the
    /// difference, and it is the only one that does.
    /// </summary>
    private static bool Alive(Texture2D? texture)
    {
        // The cast to UnityEngine.Object is what picks Unity's own implicit bool rather than a plain
        // null test; it is the conversion, so it cannot be written as a call.
        try { return texture != null && texture.Pointer != IntPtr.Zero && (UnityEngine.Object)texture; }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// Reads the picture and hands it to the OS. With no picture there, the game's own cursor is put back
    /// (SetCursor(null) is exactly "use the default again"), so deleting the file undoes the change.
    /// </summary>
    public static void Apply()
    {
        if (_layout == null) return;
        string file = PictureFile;
        try
        {
            if (!SkinFiles.Exists(file))
            {
                if (_applied.Length == 0 && _loaded == null) return;   // nothing of ours was ever on
                Restore();
                return;
            }

            // Re-reading on every Reload is the whole point: the author just edited this file.
            byte[]? pixels = TextureBridge.LoadPng(file, out int width, out int height);
            if (pixels == null)
            {
                MelonLogger.Warning($"{Prefix} {PictureName}.png could not be read — the cursor is unchanged");
                return;
            }

            Texture2D made = TextureBridge.FromRgba(pixels, width, height, linear: false,
                name: "SkinForger:Cursor:" + PictureName);
            // THE fix for "it was my cursor at start-up and the game's own by the time I was playing"
            // (2026-11-24, twice). Every other picture SkinForger makes is handed to something in the
            // scene — a RawImage, a Sprite, a material — and Unity can see that something is using it.
            // The pointer is the one exception: Cursor.SetCursor copies the pixels and keeps no reference,
            // so from Unity's side this texture is an asset nobody wants. The game's first big load calls
            // Resources.UnloadUnusedAssets, which is exactly the thing that deletes assets nobody wants,
            // and the pointer fell back to the game's own that moment. Saying the override again could not
            // help: the texture it named no longer existed. This flag is what takes it off that list.
            made.hideFlags = HideFlags.HideAndDontSave;
            Vector2 hotspot = HotspotFor(file, width, height);

            Cursor.SetCursor(made, hotspot, CursorMode.Auto);
            Destroy(_loaded);
            _loaded = made;
            _applied = file;
            _hotspot = hotspot;

            MelonLogger.Msg($"{Prefix} {PictureName}.png is now the mouse pointer ({width}x{height}, " +
                            $"hotspot {hotspot.x:0.#},{hotspot.y:0.#})" +
                            (width > ComfortableSize || height > ComfortableSize
                                ? " -- bigger than Windows draws a hardware cursor, so it may lag the real pointer"
                                : string.Empty));
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {PictureName}.png: {exception.GetBaseException().Message}");
        }
    }

    /// <summary>Gives the game its own pointer back and drops ours.</summary>
    private static void Restore()
    {
        try { Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto); }
        catch (Exception) { }
        Destroy(_loaded);
        _loaded = null;
        _applied = string.Empty;
        MelonLogger.Msg($"{Prefix} no {PictureName}.png: the game's own pointer is back");
    }

    /// <summary>
    /// The click point, in pixels from the TOP-left of the picture — which is the corner Unity's hotspot
    /// counts from, and the same corner every SkinForger sidecar uses.
    ///
    /// Only hotspotX / hotspotY are read. anchorX / anchorY are deliberately ignored: the dump fills those
    /// with the middle of the picture for every image it writes, and taking that as a hotspot would move
    /// every click half a cursor down and to the right.
    /// </summary>
    private static Vector2 HotspotFor(string pngFile, int width, int height)
    {
        string sidecar = Path.ChangeExtension(pngFile, ".json");
        float x = 0f, y = 0f;
        try
        {
            if (SkinFiles.Exists(sidecar))
            {
                using var document = System.Text.Json.JsonDocument.Parse(SkinFiles.ReadAllBytes(sidecar));
                System.Text.Json.JsonElement root = document.RootElement;
                if (root.TryGetProperty("hotspotX", out var hx) && hx.TryGetSingle(out float valueX)) x = valueX;
                if (root.TryGetProperty("hotspotY", out var hy) && hy.TryGetSingle(out float valueY)) y = valueY;
            }
        }
        catch (Exception) { /* a hand-edited sidecar must not cost the author their cursor */ }
        // Outside the picture the OS ignores the whole call, so an impossible hotspot is pulled back in.
        return new Vector2(Math.Clamp(x, 0f, Math.Max(0, width - 1)), Math.Clamp(y, 0f, Math.Max(0, height - 1)));
    }

    private static void Destroy(Texture2D? texture)
    {
        try { if (texture != null && texture.Pointer != IntPtr.Zero) UnityEngine.Object.Destroy(texture); }
        catch (Exception) { }
    }
}
