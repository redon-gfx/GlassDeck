using System.Text.Json.Serialization;

namespace GlassDeck.Core;

/// <summary>String constants for fence kinds (stored verbatim in config JSON).</summary>
public static class FenceKinds
{
    public const string Files = "files";
    public const string Folder = "folder";
    public const string Smart = "smart";
    public const string Notes = "notes";
    public const string Clock = "clock";
    public const string Calendar = "calendar";

    public static readonly string[] All = { Files, Folder, Smart, Notes, Clock, Calendar };

    public static bool IsValid(string kind)
    {
        if (string.IsNullOrWhiteSpace(kind)) return false;
        string k = kind.Trim().ToLowerInvariant();
        foreach (string valid in All)
            if (valid == k) return true;
        return false;
    }

    public static string Normalize(string kind)
    {
        return IsValid(kind) ? kind.Trim().ToLowerInvariant() : Files;
    }
}

/// <summary>String constants for the file categories a smart rule can match.</summary>
public static class RuleKinds
{
    public const string File = "file";
    public const string Folder = "folder";
    public const string Shortcut = "shortcut";
    public const string Image = "image";
    public const string Document = "document";
    public const string Audio = "audio";
    public const string Video = "video";
    public const string Archive = "archive";
    public const string Program = "program";

    public static readonly string[] All =
    {
        File, Folder, Shortcut, Image, Document, Audio, Video, Archive, Program
    };

    public static bool IsValid(string kind)
    {
        if (string.IsNullOrWhiteSpace(kind)) return false;
        string k = kind.Trim().ToLowerInvariant();
        foreach (string valid in All)
            if (valid == k) return true;
        return false;
    }
}

public class AppConfig
{
    public int Version { get; set; } = 1;
    public AppSettings Settings { get; set; } = new AppSettings();
    public List<Panel> Panels { get; set; } = new List<Panel>();
}

public class AppSettings
{
    public string Theme { get; set; } = "system";          // system | dark | light
    public string Language { get; set; } = "en";
    public double Opacity { get; set; } = 0.72;            // 0.15 .. 1
    public int IconSize { get; set; } = 40;                // 24 .. 96
    public string Accent { get; set; } = "#7C5CFF";
    public string PeekHotkey { get; set; } = "Ctrl+Alt+Space";
    public string EverythingPath { get; set; } = "";
    public bool SearchWholePc { get; set; } = false;
    public bool StartWithWindows { get; set; } = false;
    public bool HideDesktopIcons { get; set; } = false;
    public bool LockLayout { get; set; } = false;
    public bool ShowClockSeconds { get; set; } = false;
    public bool EcoMode { get; set; } = true; // pause glass/clock + trim RAM when another app is in front
    public bool DoubleClickDesktop { get; set; } = true; // double-click empty desktop toggles fences
}

public class Panel
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public double X { get; set; } = 40;
    public double Y { get; set; } = 40;
    public double Width { get; set; } = 420;
    public double Height { get; set; } = 320;
    public double? Opacity { get; set; } = null;           // null = use global setting
    public string Color { get; set; } = null;              // null = theme default, else #RRGGBB
    public bool RolledUp { get; set; } = false;
    public string Desktop { get; set; } = null; // virtual-desktop GUID, or null/"all" = every desktop
    public int ActiveTab { get; set; } = 0;
    public List<Fence> Tabs { get; set; } = new List<Fence>();

    /// <summary>Convenience title: the active tab's title, else the first tab's.</summary>
    [JsonIgnore]
    public string Title
    {
        get
        {
            if (Tabs == null || Tabs.Count == 0) return "";
            int i = ActiveTab;
            if (i < 0 || i >= Tabs.Count) i = 0;
            return Tabs[i].Title ?? "";
        }
    }
}

public class Fence
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Title { get; set; } = "";
    public string Kind { get; set; } = FenceKinds.Files;
    public List<string> Items { get; set; } = new List<string>();   // files kind: referenced paths
    public string FolderPath { get; set; } = "";                    // folder kind
    public List<string> Roots { get; set; } = new List<string>();   // smart kind
    public SmartRule Rule { get; set; } = new SmartRule();          // smart kind
    public string NoteText { get; set; } = "";                      // notes kind
    public string View { get; set; } = "icons";                     // icons | list
}

/// <summary>
/// A saved search. Rules only decide what a fence shows; they never move,
/// rename or delete files.
/// </summary>
public class SmartRule
{
    public List<string> Extensions { get; set; } = new List<string>(); // without dot, e.g. "pdf"
    public string NameContains { get; set; } = "";
    public string Wildcard { get; set; } = "";                          // e.g. "*.pdf", "report-?.docx"
    public List<string> Kinds { get; set; } = new List<string>();       // see RuleKinds
    public long? MinSizeBytes { get; set; } = null;
    public long? MaxSizeBytes { get; set; } = null;
    public int? ModifiedWithinDays { get; set; } = null;
    public bool Recursive { get; set; } = true;
    public int MaxResults { get; set; } = 200;
}
