using System.Text;
using System.Text.Json;

namespace GlassDeck.Core;

/// <summary>
/// Flat key→string translations from locales/&lt;lang&gt;.json beside the exe
/// (then the working directory), layered over a built-in English table so a
/// missing file or missing key never breaks the UI.
/// </summary>
public class Localizer
{
    public static string[] AvailableLanguages { get; } =
        { "en", "fr", "ar", "es", "de", "pt", "it", "ja", "zh" };

    public string Language { get; private set; } = "en";
    public bool IsRtl { get { return Language == "ar"; } }

    private readonly Dictionary<string, string> _strings;

    public Localizer()
    {
        _strings = new Dictionary<string, string>(BuiltInEnglish, StringComparer.OrdinalIgnoreCase);
    }

    private Localizer(string language, Dictionary<string, string> strings)
    {
        Language = language;
        _strings = strings;
    }

    public static Localizer Load(string language)
    {
        string lang = NormalizeLanguage(language);
        Dictionary<string, string> strings =
            new Dictionary<string, string>(BuiltInEnglish, StringComparer.OrdinalIgnoreCase);

        foreach (string candidate in CandidatePaths(lang))
        {
            try
            {
                if (!File.Exists(candidate)) continue;
                string json = File.ReadAllText(candidate, Encoding.UTF8);
                Dictionary<string, string> map =
                    JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (map == null) continue;
                foreach (KeyValuePair<string, string> pair in map)
                {
                    if (!string.IsNullOrEmpty(pair.Key) && pair.Value != null)
                        strings[pair.Key] = pair.Value;
                }
                break; // first found file wins
            }
            catch
            {
                // A broken locale file falls back to built-in English.
            }
        }
        return new Localizer(lang, strings);
    }

    private static IEnumerable<string> CandidatePaths(string lang)
    {
        string file = lang + ".json";
        if (!string.IsNullOrEmpty(AppContext.BaseDirectory))
            yield return Path.Combine(AppContext.BaseDirectory, "locales", file);
        yield return Path.Combine(Directory.GetCurrentDirectory(), "locales", file);
        if (!string.IsNullOrEmpty(AppContext.BaseDirectory))
            yield return Path.Combine(AppContext.BaseDirectory, file);
    }

    /// <summary>"fr-FR" → "fr"; unknown codes → "en".</summary>
    public static string NormalizeLanguage(string language)
    {
        if (string.IsNullOrWhiteSpace(language)) return "en";
        string lang = language.Trim().ToLowerInvariant();
        int dash = lang.IndexOf('-');
        if (dash > 0) lang = lang.Substring(0, dash);
        int underscore = lang.IndexOf('_');
        if (underscore > 0) lang = lang.Substring(0, underscore);
        foreach (string available in AvailableLanguages)
            if (available == lang) return lang;
        return "en";
    }

    /// <summary>Translated string, English fallback, or the key itself when unknown.</summary>
    public string T(string key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        string value;
        return _strings.TryGetValue(key, out value) ? value : key;
    }

    private static readonly Dictionary<string, string> BuiltInEnglish =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "appName", "GlassDeck" },
        { "peek", "Peek" },
        { "search", "Search" },
        { "searchPlaceholder", "Type to find a file…" },
        { "settings", "Settings" },
        { "exit", "Exit" },
        { "newFence", "New fence" },
        { "newTab", "New tab" },
        { "newFolderFence", "New folder fence" },
        { "newSmartFence", "New smart fence" },
        { "newNotes", "New notes" },
        { "newClock", "New clock" },
        { "rename", "Rename" },
        { "deleteFence", "Delete fence" },
        { "deleteTab", "Delete tab" },
        { "color", "Color" },
        { "opacity", "Opacity" },
        { "viewIcons", "Icons view" },
        { "viewList", "List view" },
        { "lockLayout", "Lock layout" },
        { "unlockLayout", "Unlock layout" },
        { "hideFences", "Hide fences" },
        { "showFences", "Show fences" },
        { "snapshot", "Snapshot" },
        { "saveSnapshot", "Save snapshot" },
        { "restoreSnapshot", "Restore snapshot" },
        { "open", "Open" },
        { "openLocation", "Open file location" },
        { "removeFromFence", "Remove from fence" },
        { "back", "Back" },
        { "refresh", "Refresh" },
        { "theme", "Theme" },
        { "themeSystem", "System" },
        { "themeDark", "Dark" },
        { "themeLight", "Light" },
        { "language", "Language" },
        { "iconSize", "Icon size" },
        { "accent", "Accent color" },
        { "hotkey", "Peek shortcut" },
        { "searchWholePc", "Search the whole PC" },
        { "everythingPath", "Everything (es.exe) path" },
        { "startWithWindows", "Start with Windows" },
        { "hideDesktopIcons", "Hide desktop icons" },
        { "showClockSeconds", "Show seconds on clock" },
        { "exportConfig", "Export config" },
        { "importConfig", "Import config" },
        { "general", "General" },
        { "appearance", "Appearance" },
        { "about", "About" },
        { "programs", "Programs" },
        { "folders", "Folders" },
        { "documents", "Documents" },
        { "downloads", "Downloads" },
        { "notes", "Notes" },
        { "clock", "Clock" },
        { "fence", "Fence" },
        { "untitled", "Untitled" },
        { "edit", "Edit" },
        { "done", "Done" },
        { "toggleDone", "Toggle done on line" },
        { "noResults", "No results" },
        { "ok", "OK" },
        { "cancel", "Cancel" },
        { "apply", "Apply" },
        { "close", "Close" },
        { "color.amber", "Amber" },
        { "color.blue", "Blue" },
        { "color.default", "Default" },
        { "color.graphite", "Graphite" },
        { "color.green", "Green" },
        { "color.rose", "Rose" },
        { "color.teal", "Teal" },
        { "color.violet", "Violet" },
        { "common.apply", "Apply" },
        { "common.browse", "Browse…" },
        { "common.cancel", "Cancel" },
        { "common.delete", "Delete" },
        { "common.ok", "OK" },
        { "confirm.deletePanel", "Delete this fence? Files are not deleted." },
        { "confirm.deleteTab", "Delete this tab? Files are not deleted." },
        { "confirm.snapshotRestore", "Restore this snapshot? Current layout will be backed up first." },
        { "fence.back", "Back" },
        { "fence.dropped", "Dropped" },
        { "fence.empty", "Drop files here" },
        { "fence.filter", "Filter…" },
        { "fence.new", "New fence" },
        { "fence.noResults", "No matches" },
        { "item.copyPath", "Copy path" },
        { "item.open", "Open" },
        { "item.openLocation", "Open file location" },
        { "item.remove", "Remove from fence" },
        { "kind.clock", "Clock" },
        { "kind.files", "Files" },
        { "kind.folder", "Folder" },
        { "kind.notes", "Notes" },
        { "kind.smart", "Smart" },
        { "menu.chooseFolder", "Choose folder…" },
        { "menu.color", "Color" },
        { "menu.deletePanel", "Delete fence" },
        { "menu.deleteTab", "Delete tab" },
        { "menu.lockLayout", "Lock layout" },
        { "menu.newPanel", "New fence" },
        { "menu.newTab", "New tab" },
        { "menu.opacity", "Opacity" },
        { "menu.panel", "Fence" },
        { "menu.rename", "Rename" },
        { "menu.rollUp", "Roll up" },
        { "menu.unroll", "Unroll" },
        { "menu.view", "View" },
        { "menu.viewIcons", "Icons" },
        { "menu.viewList", "List" },
        { "notes.edit", "Edit" },
        { "notes.empty", "Click Edit to write a note. Lines starting with [ ] become to-dos." },
        { "notes.firstTodo", "[ ] First to-do" },
        { "notes.save", "Save" },
        { "peek.hint", "Type to find a file · Enter opens · Esc returns" },
        { "peek.noResults", "No results" },
        { "settings.accent", "Accent color" },
        { "settings.accentInvalid", "Use a hex color like #7C5CFF" },
        { "settings.appearance", "Appearance" },
        { "settings.behaviour", "Behaviour" },
        { "settings.configFile", "Config file" },
        { "settings.configPath", "Config location" },
        { "settings.data", "Data" },
        { "settings.everythingDetect", "Detect" },
        { "settings.everythingFound", "Everything found" },
        { "settings.everythingNotFound", "Everything (es.exe) not found" },
        { "settings.everythingPath", "Everything (es.exe) path" },
        { "settings.export", "Export config…" },
        { "settings.exported", "Config exported" },
        { "settings.hideDesktopIcons", "Hide desktop icons" },
        { "settings.hotkeyInvalid", "Invalid shortcut" },
        { "settings.hotkeyOk", "Shortcut active" },
        { "settings.hotkeyTaken", "Shortcut already in use" },
        { "settings.iconSize", "Icon size" },
        { "settings.import", "Import config…" },
        { "settings.importInvalid", "That file is not a valid GlassDeck config" },
        { "settings.imported", "Config imported" },
        { "settings.language", "Language" },
        { "settings.lockLayout", "Lock layout" },
        { "settings.opacity", "Opacity" },
        { "settings.peekHotkey", "Peek shortcut" },
        { "settings.search", "Search" },
        { "settings.searchHint", "Whole-PC search uses Everything when available, otherwise your user folders." },
        { "settings.searchWholePc", "Search the whole PC" },
        { "settings.showClockSeconds", "Show seconds on clock" },
        { "settings.snapshotRestore", "Restore" },
        { "settings.snapshotSave", "Save snapshot" },
        { "settings.snapshotSaved", "Snapshot saved" },
        { "settings.snapshots", "Snapshots" },
        { "settings.startWithWindows", "Start with Windows" },
        { "settings.theme", "Theme" },
        { "settings.themeDark", "Dark" },
        { "settings.themeLight", "Light" },
        { "settings.themeSystem", "System" },
        { "settings.title", "GlassDeck Settings" },
        { "tray.exit", "Exit" },
        { "tray.hide", "Hide fences" },
        { "tray.newFence", "New fence" },
        { "tray.peek", "Peek" },
        { "tray.settings", "Settings" },
        { "tray.show", "Show fences" },
        { "tray.snapshot", "Take snapshot" },
    };
}
