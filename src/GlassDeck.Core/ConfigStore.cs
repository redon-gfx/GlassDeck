using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GlassDeck.Core;

/// <summary>
/// Reads and writes config.json. Saves are atomic (temp file + replace) and
/// keep the previous version beside it as config.json.bak, so any mutation —
/// from the app, the CLI or an AI agent — can be undone by hand.
/// </summary>
public static class ConfigStore
{
    public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Serialize(AppConfig cfg)
    {
        return JsonSerializer.Serialize(cfg, JsonOptions);
    }

    /// <summary>Parse + normalize config JSON. Returns false with a reason instead of throwing.</summary>
    public static bool TryParse(string json, out AppConfig cfg, out string error)
    {
        cfg = null;
        error = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "config JSON is empty";
            return false;
        }
        try
        {
            AppConfig parsed = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
            if (parsed == null)
            {
                error = "config JSON did not contain an object";
                return false;
            }
            cfg = Normalize(parsed);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Resolution order: explicit path (--config) → GLASSDECK_CONFIG env →
    /// portable mode (--portable flag or portable.txt beside the exe, giving
    /// ./config/config.json beside the exe) → per-user app-data folder.
    /// </summary>
    public static string ResolvePath(string explicitPath, bool portable)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(explicitPath.Trim()));

        string env = Environment.GetEnvironmentVariable("GLASSDECK_CONFIG");
        if (!string.IsNullOrWhiteSpace(env))
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(env.Trim()));

        string baseDir = AppContext.BaseDirectory;
        bool portableMode = portable ||
            (!string.IsNullOrEmpty(baseDir) && File.Exists(Path.Combine(baseDir, "portable.txt")));
        if (portableMode)
            return Path.Combine(baseDir, "config", "config.json");

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(appData))
                appData = Path.Combine(HomeDir(), "AppData", "Roaming");
            return Path.Combine(appData, "GlassDeck", "config.json");
        }
        return Path.Combine(HomeDir(), ".config", "glassdeck", "config.json");
    }

    public static string HomeDir()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home)) return home;
        home = Environment.GetEnvironmentVariable("HOME");
        return string.IsNullOrEmpty(home) ? Directory.GetCurrentDirectory() : home;
    }

    /// <summary>
    /// Load config from path. Missing file → default config is created and saved.
    /// Corrupt file → the bad file is preserved as config.json.corrupt-&lt;time&gt;.bak
    /// and a default config takes its place. Never throws for bad content.
    /// </summary>
    public static AppConfig Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            path = ResolvePath(null, false);

        if (!File.Exists(path))
        {
            AppConfig fresh = CreateDefault();
            Save(path, fresh);
            return fresh;
        }

        string json;
        try
        {
            json = File.ReadAllText(path, Encoding.UTF8);
        }
        catch
        {
            return CreateDefault();
        }

        AppConfig cfg;
        string error;
        if (TryParse(json, out cfg, out error))
            return cfg;

        // Corrupt: keep the evidence, start clean.
        try
        {
            string stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
            File.Copy(path, path + ".corrupt-" + stamp + ".bak", true);
        }
        catch
        {
            // Best effort only; recovering matters more than the backup.
        }
        AppConfig fallback = CreateDefault();
        Save(path, fallback);
        return fallback;
    }

    /// <summary>Atomic save: write a temp file in the same folder, then replace.</summary>
    public static void Save(string path, AppConfig cfg)
    {
        if (string.IsNullOrWhiteSpace(path))
            path = ResolvePath(null, false);
        if (cfg == null) cfg = CreateDefault();
        Normalize(cfg);

        string full = Path.GetFullPath(path);
        string dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string temp = full + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, Serialize(cfg) + "\n", new UTF8Encoding(false));
            if (File.Exists(full))
            {
                // Keep the previous version recoverable, then swap atomically.
                try { File.Copy(full, full + ".bak", true); } catch { }
                File.Replace(temp, full, null);
            }
            else
            {
                File.Move(temp, full);
            }
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    /// <summary>Copy the current config to config.json.bak. Returns the backup path or "".</summary>
    public static string Backup(string path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                string bak = path + ".bak";
                File.Copy(path, bak, true);
                return bak;
            }
        }
        catch
        {
            // Backup is best-effort; callers still proceed.
        }
        return "";
    }

    /// <summary>Fill in nulls and clamp values so hand-edited or partial JSON is safe to use.</summary>
    public static AppConfig Normalize(AppConfig cfg)
    {
        if (cfg == null) cfg = new AppConfig();
        if (cfg.Version <= 0) cfg.Version = 1;
        if (cfg.Settings == null) cfg.Settings = new AppSettings();
        if (cfg.Panels == null) cfg.Panels = new List<Panel>();

        AppSettings s = cfg.Settings;
        if (string.IsNullOrWhiteSpace(s.Theme)) s.Theme = "system";
        s.Theme = s.Theme.Trim().ToLowerInvariant();
        if (s.Theme != "dark" && s.Theme != "light" && s.Theme != "system") s.Theme = "system";
        if (string.IsNullOrWhiteSpace(s.Language)) s.Language = "en";
        if (s.Opacity < 0.15) s.Opacity = 0.15;
        if (s.Opacity > 1.0) s.Opacity = 1.0;
        if (s.IconSize < 24) s.IconSize = 24;
        if (s.IconSize > 96) s.IconSize = 96;
        if (string.IsNullOrWhiteSpace(s.Accent)) s.Accent = "#7C5CFF";
        if (string.IsNullOrWhiteSpace(s.PeekHotkey)) s.PeekHotkey = "Ctrl+Alt+Space";
        if (s.EverythingPath == null) s.EverythingPath = "";

        foreach (Panel panel in cfg.Panels)
        {
            if (string.IsNullOrWhiteSpace(panel.Id)) panel.Id = Guid.NewGuid().ToString();
            if (panel.Width < 120) panel.Width = 120;
            if (panel.Height < 60) panel.Height = 60;
            if (panel.Opacity.HasValue)
            {
                if (panel.Opacity.Value < 0.15) panel.Opacity = 0.15;
                if (panel.Opacity.Value > 1.0) panel.Opacity = 1.0;
            }
            if (panel.Tabs == null) panel.Tabs = new List<Fence>();
            if (panel.Tabs.Count == 0)
                panel.Tabs.Add(new Fence { Title = "Fence", Kind = FenceKinds.Files });
            panel.Desktop = DesktopFilter.Normalize(panel.Desktop);
            if (panel.ActiveTab < 0) panel.ActiveTab = 0;
            if (panel.ActiveTab >= panel.Tabs.Count) panel.ActiveTab = panel.Tabs.Count - 1;

            foreach (Fence fence in panel.Tabs)
            {
                if (string.IsNullOrWhiteSpace(fence.Id)) fence.Id = Guid.NewGuid().ToString();
                if (fence.Title == null) fence.Title = "";
                fence.Kind = FenceKinds.Normalize(fence.Kind);
                if (fence.Items == null) fence.Items = new List<string>();
                if (fence.Roots == null) fence.Roots = new List<string>();
                if (fence.FolderPath == null) fence.FolderPath = "";
                if (fence.NoteText == null) fence.NoteText = "";
                if (string.IsNullOrWhiteSpace(fence.View)) fence.View = "icons";
                fence.View = fence.View.Trim().ToLowerInvariant() == "list" ? "list" : "icons";
                if (fence.Rule == null) fence.Rule = new SmartRule();
                SmartRule r = fence.Rule;
                if (r.Extensions == null) r.Extensions = new List<string>();
                if (r.Kinds == null) r.Kinds = new List<string>();
                if (r.NameContains == null) r.NameContains = "";
                if (r.Wildcard == null) r.Wildcard = "";
                if (r.MaxResults <= 0) r.MaxResults = 200;
                if (r.MaxResults > 2000) r.MaxResults = 2000;
            }
        }
        return cfg;
    }

    /// <summary>
    /// First-run layout: Programs / Folders / Documents (empty reference fences the
    /// app fills from the Desktop) plus a Downloads smart fence (last 7 days).
    /// </summary>
    public static AppConfig CreateDefault()
    {
        string downloads = Path.Combine(HomeDir(), "Downloads");

        AppConfig cfg = new AppConfig();
        cfg.Panels.Add(MakePanel(40, 40, new Fence { Title = "Programs", Kind = FenceKinds.Files }));
        cfg.Panels.Add(MakePanel(480, 40, new Fence { Title = "Folders", Kind = FenceKinds.Files }));
        cfg.Panels.Add(MakePanel(40, 380, new Fence { Title = "Documents", Kind = FenceKinds.Files }));

        Fence smart = new Fence { Title = "Downloads", Kind = FenceKinds.Smart };
        smart.Roots.Add(downloads);
        smart.Rule.ModifiedWithinDays = 7;
        smart.Rule.Recursive = false;
        smart.Rule.MaxResults = 200;
        cfg.Panels.Add(MakePanel(480, 380, smart));
        return cfg;
    }

    private static Panel MakePanel(double x, double y, Fence fence)
    {
        Panel panel = new Panel { X = x, Y = y, Width = 420, Height = 320 };
        panel.Tabs.Add(fence);
        return panel;
    }
}
