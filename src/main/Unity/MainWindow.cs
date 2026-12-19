using Il2CppInterop.Runtime;
using MelonLoader;
using SkinForger.Main.Pure;
using UnityEngine;

namespace SkinForger.Main.Unity;

/// <summary>
/// SkinForger's window: the Image page, where each character and elfin is set to the game's own art, to the
/// creator's edited images, or to a skin, and where the Dump is started.
///
/// Written against the game and <see cref="WindowModel"/>, not transcribed from the old Main or from
/// upstream SkinChanger. Two things are deliberately unchanged, because players and SkinForger.Core depend
/// on them: the stored positions in Saved.json keep their meaning, and SkinForger.Core draws its own tabs
/// (Text, Sound, Export, Settings) by patching DrawWindow, so DrawWindow stays the single entry point.
///
/// The one rename: upstream's "Root" button is labelled "Edited" — it shows the images in
/// SkinCreator\Images\&lt;Costume&gt;, which is what the creator has been editing.
/// </summary>
public static class MainWindow
{
    private const string Prefix = "[SkinForge][Main][Window]";
    private const int WindowId = 0x5F00;

    private static readonly Color Chosen = new(0.45f, 0.95f, 0.5f);

    private static Rect _rect;
    private static Vector2 _scroll;
    private static bool _showCharacters = true, _showElfins, _showEnemies, _showBackgrounds;
    private static string _status = string.Empty;
    private static KeyCode _menuKey = KeyCode.Insert;

    /// <summary>
    /// The key that opens this window. Public because Core owns SkinForger's hotkeys as a set (one place
    /// decides what every key does); Core reads the key Menukey.txt asked for and then sets this to None so
    /// that two handlers cannot toggle the window in the same frame. None simply never matches a key press.
    /// </summary>
    public static KeyCode MenuKey { get => _menuKey; set => _menuKey = value; }
    private static bool _ready;

    // Supplied by the melon at start-up. The window never reaches for the melon type itself: the drawing
    // function is handed in because Core patches SkinForgerMod.DrawWindow by name, so the window must be
    // drawn THROUGH that method for Core's pages and its Chinese interface to appear.
    private static MainLayout _layout = new(string.Empty);
    private static SelectionStore? _selections;
    private static Action<int>? _draw;
    private static GUI.WindowFunction? _drawFunction;

    /// <summary>Whether the window is on screen. The menu key toggles it.</summary>
    public static bool Shown { get; set; }

    /// <summary>
    /// Where the window is. SkinForger.Core reads it to place its own panels (the Skin Library) beside the
    /// window and to decide whether a click landed on SkinForger rather than on the game.
    /// </summary>
    public static Rect Rect => _rect;

    /// <summary>
    /// The Image page's scroll position. SkinForger.Core's wheel handling moves it: IMGUI scroll views in
    /// this game never receive wheel events, so the wheel is read from Input and applied here.
    /// </summary>
    public static Vector2 Scroll { get => _scroll; set => _scroll = value; }

    /// <summary>Set up from the files once the game is running.</summary>
    public static void Initialize(MainLayout layout, SelectionStore selections, Action<int> draw)
    {
        _layout = layout;
        _selections = selections;
        _draw = draw;
        _menuKey = ParseKey(MenuKeySettings.Load(layout.MenuKeyPath, w => MelonLogger.Warning($"{Prefix} {w}")));
        ResetWindow();
        _ready = true;
        MelonLogger.Msg($"{Prefix} ready: press {_menuKey} to open SkinForger");
    }

    /// <summary>A Unity key name, or Insert when the file holds something Unity does not know.</summary>
    public static KeyCode ParseKey(string? name)
    {
        if (!string.IsNullOrWhiteSpace(name) && Enum.TryParse(name, ignoreCase: true, out KeyCode key)) return key;
        MelonLogger.Warning($"{Prefix} \"{name}\" is not a key Unity knows; using {MenuKeySettings.DefaultKey}");
        return KeyCode.Insert;
    }

    /// <summary>
    /// Opens a folder in Explorer. Every Dump ends with this, so the pictures that were just written are
    /// in front of the creator instead of being somewhere to go and find (2026-12-18, asked for).
    ///
    /// <paramref name="status"/> false leaves the window's status line alone: after a Dump it already says
    /// what was written and where, and that sentence is worth more than "Opened ...".
    /// </summary>
    private static void OpenFolder(string folder, bool status = true)
    {
        try
        {
            if (folder.Length == 0) { if (status) _status = "That folder is not known yet."; return; }
            Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true,
            });
            if (status) _status = "Opened " + folder;
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} the folder could not be opened: " +
                                exception.GetBaseException().Message);
            if (status) _status = "The folder could not be opened - see the log.";
        }
    }

    /// <summary>
    /// Opens SkinForger\SkinCreator in Explorer. The folder is created first: a creator who has never
    /// dumped anything would otherwise press this and have nothing happen.
    /// </summary>
    private static void OpenCreatorFolder()
    {
        string folder = _layout.CreatorRoot;
        try
        {
            if (folder.Length == 0) { _status = "The SkinCreator folder is not known yet."; return; }
            Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true,
            });
            _status = "Opened " + folder;
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} the SkinCreator folder could not be opened: " +
                                exception.GetBaseException().Message);
            _status = "Could not open the folder: " + folder;
        }
    }

    /// <summary>
    /// The window back at its starting size and place: the top left corner (2026-11-22, user).
    ///
    /// It used to start a third of the way across and a quarter of the way down, which on a tall window put
    /// the creator page low on the left. Core s Skin Library opens on the RIGHT, so the left edge is where
    /// this one belongs, and starting at the top leaves the whole height for the page.
    /// </summary>
    public static void ResetWindow() =>
        _rect = new Rect(24f, 48f, Screen.width / 2.2f, Screen.height / 1.8f);

    public static void OnUpdate()
    {
        if (_ready && Input.GetKeyDown(_menuKey)) Shown = !Shown;
    }

    public static void OnGUI()
    {
        if (!_ready || !Shown) return;
        if (_draw == null) return;
        // Il2Cpp cannot take a managed method group as a Unity delegate: it has to be converted once and
        // kept alive, the way Core's Skin Library window and the Preview window already do it.
        _drawFunction ??= DelegateSupport.ConvertDelegate<GUI.WindowFunction>(new Action<int>(_draw));
        _rect = GUI.Window(WindowId, _rect, _drawFunction, "SkinForger");
    }

    /// <summary>
    /// The window's contents. SkinForger.Core patches this method: it enters its own drawing scope here
    /// (the Chinese interface) and appends its pages after the Image page, so everything the window shows
    /// goes through this one call.
    /// </summary>
    public static void Draw(int windowId)
    {
        // The Preview button, on its own line ABOVE the Reload row -- where the old build's Cecil step put
        // it, by inserting this call before the first instruction of DrawWindow (user, 2026-11-20: "the
        // button should be above Reload").
        SkinForger.Preview.PreviewManager.DrawLauncher();

        // Right above Reset Position (user, 2026-11-26). Everything a creator edits lives under
        // SkinCreator, and finding it means walking into the Steam library by hand every time.
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Open SkinCreator Folder", GUILayout.Width(190f))) OpenCreatorFolder();
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        // These three carried SkinChanger's wording until 2026-11-19. The behaviour was always this Main's
        // own; only the words were inherited, and inherited words are the one kind of upstream expression a
        // rewrite cannot remove by rewriting. They say what they do now, which reads better anyway.
        if (GUILayout.Button("Reload", GUILayout.Width(110f))) Reload();
        if (GUILayout.Button("Dump All", GUILayout.Width(100f))) DumpAll();
        if (GUILayout.Button("Clear Selection", GUILayout.Width(120f))) DeselectAll();
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Reset Position", GUILayout.Width(120f))) ResetWindow();
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        _showCharacters = GUILayout.Toggle(_showCharacters, " Characters", GUILayout.Width(130f));
        _showElfins = GUILayout.Toggle(_showElfins, " Elfins", GUILayout.Width(110f));
        _showEnemies = GUILayout.Toggle(_showEnemies, " Enemies", GUILayout.Width(110f));
        _showBackgrounds = GUILayout.Toggle(_showBackgrounds, " Backgrounds", GUILayout.Width(130f));
        GUILayout.FlexibleSpace();
        if (_status.Length > 0) GUILayout.Label(_status);
        GUILayout.EndHorizontal();

        _scroll = GUILayout.BeginScrollView(_scroll);
        if (_showCharacters) DrawList(false);
        if (_showElfins) DrawList(true);
        if (_showEnemies) DrawEnemyList();
        if (_showBackgrounds) DrawBackgroundList();
        if (!_showCharacters && !_showElfins && !_showEnemies && !_showBackgrounds)
            GUILayout.Label("Tick Characters, Elfins, Enemies or Backgrounds to see the list.");
        GUILayout.EndScrollView();

        GUI.DragWindow(new Rect(0f, 0f, Screen.width, 24f));
    }

    /// <summary>
    /// One list, characters or elfins. The rows themselves are drawn by
    /// SkinForgerMod.DrawSelectionList, because SkinForger.Core patches THAT method: it hides the Skin
    /// Library's own skins from this window and reapplies a skin whose files changed. Drawing the rows
    /// here would walk straight past both.
    /// </summary>
    private static void DrawList(bool elfin)
    {
        // "Sprites" / "Selection Thumbnail": the two pages of this list. SelectionThumbnailManager draws
        // the chooser and, when the thumbnail page is picked, the thumbnail list itself -- it returns false
        // and this list is not drawn. (The old build injected exactly this at the top of DrawSelectionList;
        // the authored Main had the manager initialised but nothing ever called it, so the chooser and the
        // whole thumbnail page were missing from the window. 2026-11-20.)
        if (!SkinForger.SelectionThumbnail.SelectionThumbnailManager.DrawCategory(elfin)) return;

        if (RowsOf(elfin).Count == 0)
        {
            GUILayout.Label(elfin ? "The game's elfin list is not loaded yet." : "The game's character list is not loaded yet.");
            return;
        }
        SkinForgerMod.DrawSelectionList(elfin);
    }

    // ------------------------------------------------------------------ enemies

    /// <summary>
    /// The Enemies list: one row per game scene — every boss and every note that scene throws at you.
    ///
    /// Drawn HERE and not through SkinForgerMod.DrawSelectionList, although the rows look the same.
    /// That method's shape is a contract: SkinForger.Core rewrites the button call that follows
    /// GetSkinLabel in it, so a second kind of row passing through it would be rewritten too, by a hook
    /// that knows only about characters and elfins. A separate method keeps both honest.
    ///
    /// A scene's folder is Images\Scene&lt;NN&gt;, and SceneCommon holds the notes every song uses (the
    /// hearts, the score notes, the gears). Which map a song plays on decides the rest.
    /// </summary>
    private static void DrawEnemyList()
    {
        List<CostumeRow> rows = EnemyRows();
        if (rows.Count == 0)
        {
            string problem = EnemyCatalog.Problem;
            GUILayout.Label(problem.Length > 0
                ? "Enemies: " + problem
                : "Reading the game's asset catalog...");
            return;
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label("Enemies — one row per map. After a Dump, the folder's what-is-in-here.txt says " +
                        "which page is the boss and which are the ordinary enemies.");
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Dump All Enemies", GUILayout.Width(150f))) DumpAllEnemies();
        GUILayout.EndHorizontal();

        Color content = GUI.contentColor;
        foreach (CostumeRow row in rows)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(row.Name, GUILayout.Width(150f));

            SkinChoice original = row.Choices[0];
            GUI.contentColor = row.IsOriginal ? Chosen : content;
            if (GUILayout.Button(original.Label, GUILayout.Width(110f))) ChooseEnemy(row, original);
            GUI.contentColor = content;
            if (GUILayout.Button("Dump", GUILayout.Width(90f))) DumpEnemy(row);

            for (int position = 1; position < row.Choices.Count; position++)
            {
                SkinChoice choice = row.Choices[position];
                GUI.contentColor = row.Selected == choice.Position ? Chosen : content;
                if (GUILayout.Button(choice.Label, GUILayout.Width(150f))) ChooseEnemy(row, choice);
                GUI.contentColor = content;
            }

            // What this row IS, in words, beside the buttons. The folder is named after the game's own
            // scene and cannot be renamed -- a part is looked up again by that name -- so saying it here
            // is the only place a player learns that SceneCommon is the hearts and not a monster.
            GUILayout.Space(8f);
            GUILayout.Label(EnemyRoster.DescriptionOf(EnemyCatalog.Of(row.Index)?.Code));

            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }
        GUI.contentColor = content;
    }

    /// <summary>The Enemies rows: the same row model the costume lists use, over the scene roster.</summary>
    internal static List<CostumeRow> EnemyRows() =>
        WindowModel.Rows(EnemyCatalog.Entries, elfin: false, _layout.Images,
            SkinFoldersOf, index => SkinForgerMod.Enemies.Get(index));

    private static void ChooseEnemy(CostumeRow row, SkinChoice choice)
    {
        int position = WindowModel.PositionAfterClick(row, choice);
        SkinForgerMod.SetEnemySelection(row.Index, position);
        _status = position == SelectionStore.Original
            ? $"{row.Name}: the game's own art"
            : $"{row.Name}: {choice.Label} (shown as each enemy next appears)";
        MelonLogger.Msg($"{Prefix} {row.Name} -> " +
                        (position == SelectionStore.Original ? WindowModel.OriginalLabel : choice.Label));
    }

    private static void DumpEnemy(CostumeRow row)
    {
        try
        {
            _status = $"Dumping {row.Name}...";
            int written = SkinForgerMod.DumpEnemyScene(row.Index);
            SkinForgerMod.ReloadSkins();
            SkinForgerMod.ReloadAssets();
            _status = written > 0
                ? $"{row.Name}: {written} image(s) written to SkinCreator\\Images\\{row.Name}"
                : $"{row.Name}: nothing was written - see the log";
            if (written > 0) OpenFolder(Path.Combine(_layout.Images, row.Name), status: false);
        }
        catch (Exception exception)
        {
            _status = $"{row.Name}: the dump failed - {exception.GetBaseException().Message}";
            MelonLogger.Warning($"{Prefix} dump of {row.Name}: {exception.GetBaseException()}");
        }
    }

    private static void DumpAllEnemies()
    {
        try
        {
            _status = "Dumping every scene's enemies...";
            int written = SkinForgerMod.DumpAllEnemies();
            SkinForgerMod.ReloadSkins();
            SkinForgerMod.ReloadAssets();
            _status = $"{written} image(s) written to SkinCreator\\Images";
            if (written > 0) OpenFolder(_layout.Images, status: false);
        }
        catch (Exception exception)
        {
            _status = $"the dump failed - {exception.GetBaseException().Message}";
            MelonLogger.Warning($"{Prefix} dump all enemies: {exception.GetBaseException()}");
        }
    }

    // ------------------------------------------------------------------ backgrounds

    /// <summary>
    /// The Backgrounds list: the maps songs are played on, then the main menu's own.
    ///
    /// Keyed by the folder NAME, not by a row number, because that is how SavedBackground.json stores a
    /// choice — the list mixes maps, their seasonal variants and the lobbies, and a number for each would
    /// be one SkinForger invented and would move under the player's saved choice the day a map is added.
    /// </summary>
    private static void DrawBackgroundList()
    {
        List<CostumeRow> rows = BackgroundRows();
        if (rows.Count == 0)
        {
            string problem = BackgroundCatalog.Problem;
            GUILayout.Label(problem.Length > 0 ? "Backgrounds: " + problem : "Reading the game's asset catalog...");
            return;
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label("Backgrounds — the maps songs are played on, then the main menu's own. " +
                        "After a Dump, read the folder's what-is-in-here.txt.");
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Dump All Backgrounds", GUILayout.Width(170f))) DumpAllBackgrounds();
        GUILayout.EndHorizontal();

        Color content = GUI.contentColor;
        foreach (CostumeRow row in rows)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(row.Name, GUILayout.Width(150f));

            SkinChoice original = row.Choices[0];
            GUI.contentColor = row.IsOriginal ? Chosen : content;
            if (GUILayout.Button(original.Label, GUILayout.Width(110f))) ChooseBackground(row, original);
            GUI.contentColor = content;
            if (GUILayout.Button("Dump", GUILayout.Width(90f))) DumpBackground(row);

            for (int position = 1; position < row.Choices.Count; position++)
            {
                SkinChoice choice = row.Choices[position];
                GUI.contentColor = row.Selected == choice.Position ? Chosen : content;
                if (GUILayout.Button(choice.Label, GUILayout.Width(150f))) ChooseBackground(row, choice);
                GUI.contentColor = content;
            }

            GUILayout.Space(8f);
            GUILayout.Label(BackgroundRoster.DescriptionOf(BackgroundCatalog.Of(row.Index)));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }
        GUI.contentColor = content;
    }

    /// <summary>The Backgrounds rows. The row carries the list position; the choice is stored by name.</summary>
    internal static List<CostumeRow> BackgroundRows() =>
        WindowModel.Rows(BackgroundCatalog.Entries, elfin: false, _layout.Images,
            SkinFoldersOf, row => SkinForgerMod.Backgrounds.Get(BackgroundCatalog.Of(row)?.Name));

    private static void ChooseBackground(CostumeRow row, SkinChoice choice)
    {
        int position = WindowModel.PositionAfterClick(row, choice);
        SkinForgerMod.SetBackgroundSelection(row.Name, position);
        _status = position == SelectionStore.Original
            ? $"{row.Name}: the game's own art"
            : $"{row.Name}: {choice.Label} (shown the next time that background is on screen)";
        MelonLogger.Msg($"{Prefix} {row.Name} -> " +
                        (position == SelectionStore.Original ? WindowModel.OriginalLabel : choice.Label));
    }

    private static void DumpBackground(CostumeRow row)
    {
        try
        {
            _status = $"Dumping {row.Name}...";
            int written = SkinForgerMod.DumpBackground(row.Index);
            SkinForgerMod.ReloadSkins();
            SkinForgerMod.ReloadAssets();
            _status = written > 0
                ? $"{row.Name}: {written} file(s) written to SkinCreator\\Images\\{row.Name}"
                : $"{row.Name}: nothing was written - see the log";
            if (written > 0) OpenFolder(Path.Combine(_layout.Images, row.Name), status: false);
        }
        catch (Exception exception)
        {
            _status = $"{row.Name}: the dump failed - {exception.GetBaseException().Message}";
            MelonLogger.Warning($"{Prefix} dump of {row.Name}: {exception.GetBaseException()}");
        }
    }

    private static void DumpAllBackgrounds()
    {
        try
        {
            _status = "Dumping every background...";
            int written = SkinForgerMod.DumpAllBackgrounds();
            SkinForgerMod.ReloadSkins();
            SkinForgerMod.ReloadAssets();
            _status = $"{written} file(s) written to SkinCreator\\Images";
            if (written > 0) OpenFolder(_layout.Images, status: false);
        }
        catch (Exception exception)
        {
            _status = $"the dump failed - {exception.GetBaseException().Message}";
            MelonLogger.Warning($"{Prefix} dump all backgrounds: {exception.GetBaseException()}");
        }
    }

    // ------------------------------------------------------------------ actions

    internal static void Choose(CostumeRow row, SkinChoice choice)
    {
        int position = WindowModel.PositionAfterClick(row, choice);
        // Through SkinForgerMod, not the store: SetSelection ends in SaveSelection, which is where
        // SkinForger.Core rewrites a click on "Edited" into the Skin Library position and records it.
        SkinForgerMod.SetSelection(row.Index, position, row.Elfin);
        // Applying happens here, with the player watching, rather than when a Spine object appears
        // (SkeletonHooks.AutoApply): a wrong assumption then shows up as a broken character on screen.
        int atlases = _selections == null ? 0 : SkeletonHooks.ApplyCostume(row.Index, row.Elfin, _layout, _selections);
        _status = position == SelectionStore.Original
            ? $"{row.Name}: the game's own art"
            : $"{row.Name}: {choice.Label}" + (atlases > 0 ? $" ({atlases} atlas(es) rebuilt)" : " (nothing on screen to change)");
        MelonLogger.Msg($"{Prefix} {row.Name} -> {(position == SelectionStore.Original ? WindowModel.OriginalLabel : choice.Label)}");
    }

    /// <summary>
    /// The Reload button: re-read everything from disk and let the next sweep rebuild from it.
    ///
    /// 2026-11-20: this used to forget the roster and re-read Saved.json only, which is why an edited PNG
    /// did not show -- the composed atlases stayed as they were, and SkinForger.Core's load caches
    /// (LoadCaches: region paths and PNG header sizes, R4-12's spec cache) hang off ReloadSkins /
    /// ReloadAssets and so were never cleared. A stale PNG size is the worst of them: an enlarged image
    /// keeps its old size for the rest of the session, so the new canvas is never even noticed.
    /// Both are called here, in this order: the lists and selections first, then the art.
    /// </summary>
    private static void Reload()
    {
        // The Preview holds its own clone and its own textures; it is torn down before the reload and
        // rebuilt after it, or it would be left pointing at atlases that no longer exist. (Another pair
        // the old build injected around this very sequence.)
        SkinForger.Preview.PreviewManager.BeforeHostReload();
        // Keep a copy of every image the author has changed since the last Reload, before anything reads
        // them again. The old build injected this call here too; without it SkinForger was quietly keeping
        // no backups at all of the creator's own work (2026-11-20).
        try { global::SkinForger.ReplacedBackup.BackupChangedAll(_layout.Images); }
        catch (Exception exception) { MelonLogger.Warning($"{Prefix} backup of changed images: {exception.GetBaseException().Message}"); }
        global::SkinForger.SkinForgerMod.ReloadSkins();    // selections, lists, backup (Core clears its caches on this)
        // The selection screen's cover pictures (SelectionThumbnail.png) are Unity Sprites this runtime
        // built once and cached; dropping the atlases does not touch them. The old build injected this
        // call right here -- InsertBefore(the first ReloadAssets call in DrawWindow) -- and without it an
        // edited thumbnail only appeared after restarting the game, with nothing in the log to say so
        // (found by Analysis/injection-parity.py on 2026-11-21, after the tool was taught to require a
        // QUALIFIED call: the bare name "Reload" matched this very method and read as "called").
        SkinForger.SelectionThumbnail.SelectionThumbnailManager.Reload();
        global::SkinForger.SkinForgerMod.ReloadAssets();   // drop the composed atlases: the next sweep reads the edited PNGs
        SkinForger.Preview.PreviewManager.AfterHostReload();
        _status = "Reloaded." + ArtNobodyReads();
    }

    private static void DeselectAll()
    {
        _selections?.Clear();
        // The enemies too: "Clear Selection" means everything on screen, and a player who cannot find
        // which of thirteen maps they set would have no other way back.
        SkinForgerMod.Enemies.Clear();
        SkinForgerMod.Backgrounds.Clear();
        SkeletonHooks.Forget();
        RuntimeAtlas.Forget();
        OtherTextures.Forget();
        _status = "Everything is showing the game's own art.";
    }

    /// <summary>
    /// A Dump is the first half of editing: the author asks for the pictures back in order to change them.
    /// The ReloadSkins inside the Dump has already put the row on the folder it just wrote
    /// (SkinForgerMod.UseOwnArtWhereItExists) -- all that is left here is to put it on screen, so the
    /// author does not have to press anything else to see where they now stand.
    ///
    /// 2026-12-18: the row used to stay on Original, which made the second half of editing silent -- the
    /// edited PNG was read by nobody and Reload answered "Reloaded." all the same.
    /// </summary>
    private static bool ApplyIfOwnArt(CostumeRow row)
    {
        try
        {
            if (_selections == null) return false;
            if (_selections.Get(row.Index, row.Elfin) == SelectionStore.Original) return false;
            int atlases = SkeletonHooks.ApplyCostume(row.Index, row.Elfin, _layout, _selections);
            MelonLogger.Msg($"{Prefix} {row.Name} is on its own folder after the dump " +
                            $"({atlases} atlas(es) rebuilt); an edit there shows after Reload");
            return true;
        }
        catch (Exception exception)
        {
            MelonLogger.Warning($"{Prefix} {row.Name}: the dumped folder could not be put on screen - " +
                                exception.GetBaseException().Message);
            return false;
        }
    }

    /// <summary>
    /// The costumes whose own folder is sitting unread because the row is on Original. "Reloaded." used to
    /// be the whole answer an author got after editing a picture that nothing reads, and Original means
    /// exactly that: nothing is read (2026-12-18).
    /// </summary>
    private static string ArtNobodyReads()
    {
        try
        {
            var waiting = new List<string>();
            foreach (bool elfin in new[] { false, true })
                foreach (CostumeRow row in RowsOf(elfin))
                    if (row.IsOriginal && row.HasEdited) waiting.Add(row.Name);
            if (waiting.Count == 0) return string.Empty;
            string names = string.Join(", ", waiting);
            MelonLogger.Msg($"{Prefix} your own folder is not being read for: {names} " +
                            "(you set that row to the game's own art by hand this session)");
            return $" {waiting.Count} costume(s) are still on the game's own art, because you set them " +
                   $"that way: {names}.";
        }
        catch (Exception) { return string.Empty; }
    }

    /// <summary>
    /// The Dump button: writes every image of this costume into SkinCreator\Images\&lt;Costume&gt;.
    ///
    /// 2026-11-20: the trigger was the one piece of the Dump this Main never got (the parts that do the
    /// work -- PartCollector, DumpPlan, DumpSession, GamePrefabs.Spawn -- were written and tested, and
    /// SkinForgerMod.DumpCostume has been calling them all along for SkinForger.Core). The button said
    /// "not wired up in this build yet", which is exactly what an author trying to get their art back
    /// does not need to read. It is wired now, and the Reload that follows it is part of the same click:
    /// a Dump writes images and a manifest, and everything that reads them has to look again.
    /// </summary>
    internal static void Dump(CostumeRow row)
    {
        try
        {
            _status = $"Dumping {row.Name}...";
            int written = SkinForgerMod.DumpCostume(row.Index, row.Elfin);
            SkinForgerMod.ReloadSkins();
            SkinForgerMod.ReloadAssets();
            _status = written > 0
                ? $"{row.Name}: {written} image(s) written to SkinCreator\\Images\\{row.Name}"
                : $"{row.Name}: nothing was written - see the log";
            MelonLogger.Msg($"{Prefix} dump of {row.Name}: {written} image(s)");
            if (written > 0)
            {
                if (ApplyIfOwnArt(row)) _status += " -- and the row is now on that folder";
                OpenFolder(SkinForgerMod.GetDumpSkinDirectory(row.Index, row.Elfin), status: false);
            }
        }
        catch (Exception exception)
        {
            _status = $"{row.Name}: the dump failed - {exception.GetBaseException().Message}";
            MelonLogger.Warning($"{Prefix} dump of {row.Name}: {exception.GetBaseException()}");
        }
    }

    /// <summary>The Dump All button: every character and every elfin the game's lists name.</summary>
    private static void DumpAll()
    {
        try
        {
            _status = "Dumping everything...";
            int written = SkinForgerMod.ExtractAll();
            SkinForgerMod.ReloadSkins();
            SkinForgerMod.ReloadAssets();
            _status = $"{written} image(s) written to SkinCreator\\Images";
            if (written > 0) OpenFolder(_layout.Images, status: false);
        }
        catch (Exception exception)
        {
            _status = $"the dump failed - {exception.GetBaseException().Message}";
            MelonLogger.Warning($"{Prefix} dump all: {exception.GetBaseException()}");
        }
    }

    // ------------------------------------------------------------------ model

    internal static List<CostumeRow> RowsOf(bool elfin) =>
        WindowModel.Rows(IdentityNamed(GameRoster.Of(elfin), elfin), elfin, _layout.Images,
            SkinFoldersOf, index => _selections?.Get(index, elfin) ?? SelectionStore.Original);

    /// <summary>
    /// The roster with every row named the way the REST of SkinForger names that costume: through
    /// GetCostumeName, which SkinForger.Core postfixes to keep the game's own English name when the
    /// player has renamed the costume in SkinCreator\Text.
    ///
    /// Reading the table text straight -- which is what GameRoster hands over, replacements and all --
    /// made the row show the renamed text AND look the costume's skins up under it. A renamed costume
    /// therefore lost every skin button it had: the Lilith row read "Red Hood...?" with nothing beside
    /// it but Original and Dump, while SkinCreator\Images\Lilith sat there unread, and a Dump from that
    /// row wrote into Images\Lilith where the row could never offer it back (2026-12-18).
    /// </summary>
    private static IReadOnlyList<RosterEntry> IdentityNamed(IReadOnlyList<RosterEntry> roster, bool elfin)
    {
        var named = new List<RosterEntry>(roster.Count);
        foreach (RosterEntry entry in roster)
        {
            string identity;
            try { identity = SkinForgerMod.GetCostumeName(entry.Index, elfin); }
            catch (Exception) { identity = string.Empty; }
            if (identity.Length == 0 || identity == entry.Name) { named.Add(entry); continue; }
            if (_renamedLogged.Add((elfin ? "e" : "c") + entry.Index))
                MelonLogger.Msg($"{Prefix} row {entry.Index} is \"{identity}\" (the game's own name); " +
                                $"the text shows \"{entry.Name}\"");
            named.Add(entry with { Name = identity });
        }
        return named;
    }

    /// <summary>Costumes whose renaming has been said once, so the log does not repeat it every frame.</summary>
    private static readonly HashSet<string> _renamedLogged = new(StringComparer.Ordinal);

    /// <summary>
    /// The skins a costume can be set to, lowest position first: SkinForgerMod.Skins, which holds the
    /// creator's own folder and every skin SkinForger.Core mounted from the Skin Library. Reading the
    /// folder directly instead would leave the player's packages out of the window.
    /// </summary>
    private static IReadOnlyList<string> SkinFoldersOf(string costume)
    {
        try
        {
            return SkinForgerMod.Skins.TryGetValue(costume, out List<string>? list)
                ? list
                : Array.Empty<string>();
        }
        catch (Exception) { return Array.Empty<string>(); }
    }
}
