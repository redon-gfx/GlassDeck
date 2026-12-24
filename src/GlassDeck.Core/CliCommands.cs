using System.Globalization;

namespace GlassDeck.Core;

public static partial class CliRunner
{
    // ---------- settings ----------

    private static readonly string[] SettingKeys =
    {
        "theme", "language", "opacity", "iconSize", "accent", "peekHotkey",
        "everythingPath", "searchWholePc", "startWithWindows",
        "hideDesktopIcons", "lockLayout", "showClockSeconds", "ecoMode", "doubleClickDesktop"
    };

    private static string CanonicalSettingKey(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string squashed = raw.Trim().Replace("-", "").Replace("_", "").ToLowerInvariant();
        foreach (string key in SettingKeys)
            if (key.ToLowerInvariant() == squashed) return key;
        return null;
    }

    private static object GetSettingValue(AppSettings s, string key)
    {
        switch (key)
        {
            case "theme": return s.Theme;
            case "language": return s.Language;
            case "opacity": return s.Opacity;
            case "iconSize": return s.IconSize;
            case "accent": return s.Accent;
            case "peekHotkey": return s.PeekHotkey;
            case "everythingPath": return s.EverythingPath;
            case "searchWholePc": return s.SearchWholePc;
            case "startWithWindows": return s.StartWithWindows;
            case "hideDesktopIcons": return s.HideDesktopIcons;
            case "lockLayout": return s.LockLayout;
            case "showClockSeconds": return s.ShowClockSeconds;
            case "ecoMode": return s.EcoMode;
            case "doubleClickDesktop": return s.DoubleClickDesktop;
            default: return null;
        }
    }

    private static object SettingsCommand(Context ctx, List<string> args)
    {
        string sub = Subcommand(args, "settings",
            "glassdeck-cli settings get [key] | settings set <key> <value>");
        List<string> tail = Tail(args);
        AppConfig cfg = ctx.Load();

        if (sub == "get")
        {
            if (tail.Count == 0) return cfg.Settings;
            string key = CanonicalSettingKey(tail[0]);
            if (key == null)
                throw new CliException("unknown setting: " + tail[0],
                    "Settings: " + string.Join(", ", SettingKeys));
            return Obj("key", key, "value", GetSettingValue(cfg.Settings, key));
        }

        if (sub == "set")
        {
            if (tail.Count < 2)
                throw new CliException("usage: settings set <key> <value>",
                    "Settings: " + string.Join(", ", SettingKeys));
            string key = CanonicalSettingKey(tail[0]);
            if (key == null)
                throw new CliException("unknown setting: " + tail[0],
                    "Settings: " + string.Join(", ", SettingKeys));
            // Join the rest so values with spaces (hotkeys, paths) survive.
            string raw = string.Join(" ", tail.GetRange(1, tail.Count - 1));
            object previous = GetSettingValue(cfg.Settings, key);
            ApplySetting(cfg.Settings, key, raw);
            string backup = ctx.Save();
            return Obj("key", key, "value", GetSettingValue(cfg.Settings, key),
                "previous", previous, "backup", backup);
        }

        throw new CliException("unknown settings subcommand: " + sub,
            "Usage: glassdeck-cli settings get [key] | settings set <key> <value>", 2);
    }

    private static void ApplySetting(AppSettings s, string key, string raw)
    {
        string value = (raw ?? "").Trim();
        switch (key)
        {
            case "theme":
            {
                string v = value.ToLowerInvariant();
                if (v != "system" && v != "dark" && v != "light")
                    throw new CliException("theme must be system, dark or light, got: " + raw,
                        "Example: glassdeck-cli settings set theme dark");
                s.Theme = v;
                break;
            }
            case "language":
            {
                if (value.Length == 0 || value.Length > 16)
                    throw new CliException("language must be a short code, got: " + raw,
                        "Available: " + string.Join(", ", Localizer.AvailableLanguages));
                s.Language = value.ToLowerInvariant();
                break;
            }
            case "opacity":
            {
                double v;
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ||
                    v < 0.15 || v > 1.0)
                    throw new CliException("opacity must be a number from 0.15 to 1, got: " + raw,
                        "Example: glassdeck-cli settings set opacity 0.6");
                s.Opacity = v;
                break;
            }
            case "iconSize":
            {
                int v;
                double d;
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                {
                    // ok
                }
                else if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                {
                    v = (int)Math.Round(d);
                }
                else
                {
                    throw new CliException("iconSize must be an integer from 24 to 96, got: " + raw,
                        "Example: glassdeck-cli settings set iconSize 48");
                }
                if (v < 24 || v > 96)
                    throw new CliException("iconSize must be from 24 to 96, got: " + raw,
                        "Example: glassdeck-cli settings set iconSize 48");
                s.IconSize = v;
                break;
            }
            case "accent":
            {
                string color = ValidateColor(value);
                if (color == null)
                    throw new CliException("accent must be #RRGGBB, got: " + raw,
                        "Example: glassdeck-cli settings set accent #7C5CFF");
                s.Accent = color;
                break;
            }
            case "peekHotkey":
                if (value.Length == 0)
                    throw new CliException("peekHotkey must not be empty",
                        "Example: glassdeck-cli settings set peekHotkey Ctrl+Alt+Space");
                s.PeekHotkey = value;
                break;
            case "everythingPath":
                s.EverythingPath = value; // empty clears it (auto-detect)
                break;
            case "searchWholePc": s.SearchWholePc = ParseBool(value, "searchWholePc"); break;
            case "startWithWindows": s.StartWithWindows = ParseBool(value, "startWithWindows"); break;
            case "hideDesktopIcons": s.HideDesktopIcons = ParseBool(value, "hideDesktopIcons"); break;
            case "lockLayout": s.LockLayout = ParseBool(value, "lockLayout"); break;
            case "showClockSeconds": s.ShowClockSeconds = ParseBool(value, "showClockSeconds"); break;
            case "ecoMode": s.EcoMode = ParseBool(value, "ecoMode"); break;
            case "doubleClickDesktop": s.DoubleClickDesktop = ParseBool(value, "doubleClickDesktop"); break;
        }
    }

    // ---------- panels & tabs ----------

    private const string PanelCreateUsage =
        "glassdeck-cli panel create --title T [--x N --y N --width N --height N] " +
        "[--kind files|folder|smart|notes|clock|calendar] [--folder P] [--desktop GUID|all]";

    private static Panel NewPanel(AppConfig cfg, Opts opts, Fence fence)
    {
        int cascade = (cfg.Panels.Count % 5) * 32;
        Panel panel = new Panel
        {
            X = opts.GetDouble("x", 40 + cascade),
            Y = opts.GetDouble("y", 40 + cascade),
            Width = opts.GetDouble("width", 420),
            Height = opts.GetDouble("height", 320)
        };
        if (panel.Width < 120 || panel.Height < 60)
            throw new CliException("panel width must be >= 120 and height >= 60",
                "Usage: " + PanelCreateUsage);
        panel.Tabs.Add(fence);
        cfg.Panels.Add(panel);
        return panel;
    }

    private static Fence NewFenceFromOpts(Opts opts, string title, string usage)
    {
        string kind = ValidateKind(opts.Get("kind", FenceKinds.Files), usage);
        Fence fence = new Fence { Title = title, Kind = kind };
        string folder = opts.Get("folder", null);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            string full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder.Trim()));
            if (kind == FenceKinds.Folder) fence.FolderPath = full;
            else if (kind == FenceKinds.Smart) fence.Roots.Add(full);
        }
        string view = opts.Get("view", null);
        if (!string.IsNullOrWhiteSpace(view))
        {
            string v = view.Trim().ToLowerInvariant();
            if (v != "icons" && v != "list")
                throw new CliException("view must be icons or list, got: " + view,
                    "Usage: " + usage);
            fence.View = v;
        }
        return fence;
    }

    private static object PanelCommand(Context ctx, List<string> args)
    {
        string sub = Subcommand(args, "panel",
            "glassdeck-cli panel list|create|delete <idOrTitle>|set <idOrTitle> [options]");
        Opts opts = Opts.Parse(Tail(args));
        AppConfig cfg = ctx.Load();

        switch (sub)
        {
            case "list":
                return Obj("panels", cfg.Panels, "count", cfg.Panels.Count);
            case "create":
            {
                string title = opts.Get("title", opts.Pos.Count > 0 ? opts.Pos[0] : null);
                if (string.IsNullOrWhiteSpace(title))
                    throw new CliException("missing --title", "Usage: " + PanelCreateUsage);
                Fence fence = NewFenceFromOpts(opts, title.Trim(), PanelCreateUsage);
                Panel panel = NewPanel(cfg, opts, fence);
                if (opts.Has("desktop"))
                    panel.Desktop = DesktopFilter.Normalize(opts.Get("desktop", null));
                string backup = ctx.Save();
                return Obj("created", panel, "backup", backup);
            }
            case "delete":
            {
                if (opts.Pos.Count == 0)
                    throw new CliException("missing panel id or title",
                        "Usage: glassdeck-cli panel delete <idOrTitle>");
                Panel panel = FindPanel(cfg, opts.Pos[0]);
                string title = panel.Title;
                cfg.Panels.Remove(panel);
                string backup = ctx.Save();
                return Obj("deleted", panel.Id, "title", title,
                    "remainingPanels", cfg.Panels.Count, "backup", backup);
            }
            case "set":
            {
                if (opts.Pos.Count == 0)
                    throw new CliException("missing panel id or title",
                        "Usage: glassdeck-cli panel set <idOrTitle> --opacity 0.5 --color #RRGGBB " +
                        "--x N --y N --width N --height N --rolled-up true");
                Panel panel = FindPanel(cfg, opts.Pos[0]);
                List<string> changed = new List<string>();
                if (opts.Has("opacity"))
                {
                    string raw = opts.Get("opacity", "");
                    if (raw.Equals("null", StringComparison.OrdinalIgnoreCase) ||
                        raw.Equals("clear", StringComparison.OrdinalIgnoreCase))
                    {
                        panel.Opacity = null;
                    }
                    else
                    {
                        double v = opts.GetDouble("opacity", panel.Opacity ?? cfg.Settings.Opacity);
                        if (v < 0.15 || v > 1.0)
                            throw new CliException("opacity must be from 0.15 to 1, got: " + raw,
                                "Use --opacity clear to fall back to the global setting.");
                        panel.Opacity = v;
                    }
                    changed.Add("opacity");
                }
                if (opts.Has("color"))
                {
                    panel.Color = ValidateColor(opts.Get("color", null));
                    changed.Add("color");
                }
                if (opts.Has("x")) { panel.X = opts.GetDouble("x", panel.X); changed.Add("x"); }
                if (opts.Has("y")) { panel.Y = opts.GetDouble("y", panel.Y); changed.Add("y"); }
                if (opts.Has("width"))
                {
                    double v = opts.GetDouble("width", panel.Width);
                    if (v < 120) throw new CliException("width must be >= 120", "Example: --width 420");
                    panel.Width = v;
                    changed.Add("width");
                }
                if (opts.Has("height"))
                {
                    double v = opts.GetDouble("height", panel.Height);
                    if (v < 60) throw new CliException("height must be >= 60", "Example: --height 320");
                    panel.Height = v;
                    changed.Add("height");
                }
                if (opts.Has("rolled-up"))
                {
                    panel.RolledUp = opts.GetBool("rolled-up", panel.RolledUp);
                    changed.Add("rolledUp");
                }
                if (opts.Has("desktop"))
                {
                    panel.Desktop = DesktopFilter.Normalize(opts.Get("desktop", null));
                    changed.Add("desktop");
                }
                if (opts.Has("active-tab"))
                {
                    int v = opts.GetInt("active-tab", panel.ActiveTab);
                    if (v < 0 || v >= panel.Tabs.Count)
                        throw new CliException(
                            "active-tab must be 0.." + (panel.Tabs.Count - 1) + ", got: " + v,
                            "Run 'glassdeck-cli panel list' to see tabs.");
                    panel.ActiveTab = v;
                    changed.Add("activeTab");
                }
                if (changed.Count == 0)
                    throw new CliException("nothing to set",
                        "Pass at least one of --opacity --color --x --y --width --height --rolled-up --active-tab --desktop.");
                string backup = ctx.Save();
                return Obj("panel", panel, "changed", changed, "backup", backup);
            }
            default:
                throw new CliException("unknown panel subcommand: " + sub,
                    "Usage: glassdeck-cli panel list|create|delete <idOrTitle>|set <idOrTitle> [options]", 2);
        }
    }

    private static object TabCommand(Context ctx, List<string> args)
    {
        string sub = Subcommand(args, "tab",
            "glassdeck-cli tab add <panelIdOrTitle> --title T [--kind K] [--folder P] | " +
            "tab delete <panel> <tabIdOrTitle>");
        Opts opts = Opts.Parse(Tail(args));
        AppConfig cfg = ctx.Load();

        if (sub == "add")
        {
            if (opts.Pos.Count == 0)
                throw new CliException("missing panel id or title",
                    "Usage: glassdeck-cli tab add <panelIdOrTitle> --title T [--kind K] [--folder P]");
            Panel panel = FindPanel(cfg, opts.Pos[0]);
            string title = opts.Require("title",
                "glassdeck-cli tab add <panel> --title T [--kind files|folder|smart|notes|clock|calendar] [--folder P]");
            Fence fence = NewFenceFromOpts(opts, title.Trim(),
                "glassdeck-cli tab add <panel> --title T [--kind K] [--folder P]");
            panel.Tabs.Add(fence);
            panel.ActiveTab = panel.Tabs.Count - 1;
            string backup = ctx.Save();
            return Obj("panelId", panel.Id, "added", fence, "backup", backup);
        }

        if (sub == "delete")
        {
            if (opts.Pos.Count < 2)
                throw new CliException("missing panel or tab",
                    "Usage: glassdeck-cli tab delete <panelIdOrTitle> <tabIdOrTitle>");
            Panel panel = FindPanel(cfg, opts.Pos[0]);
            if (panel.Tabs.Count <= 1)
                throw new CliException("a panel must keep at least one tab",
                    "Delete the whole panel with 'glassdeck-cli panel delete <idOrTitle>' instead.");
            Fence tab = FindTab(panel, opts.Pos[1]);
            panel.Tabs.Remove(tab);
            if (panel.ActiveTab >= panel.Tabs.Count) panel.ActiveTab = panel.Tabs.Count - 1;
            string backup = ctx.Save();
            return Obj("panelId", panel.Id, "deleted", tab.Id, "title", tab.Title, "backup", backup);
        }

        throw new CliException("unknown tab subcommand: " + sub,
            "Usage: glassdeck-cli tab add <panel> --title T | tab delete <panel> <tab>", 2);
    }

    // ---------- items ----------

    private static object ItemCommand(Context ctx, List<string> args)
    {
        string sub = Subcommand(args, "item",
            "glassdeck-cli item add <panelIdOrTitle> <path> [--tab T] | item remove <panel> <path>");
        Opts opts = Opts.Parse(Tail(args));
        AppConfig cfg = ctx.Load();

        if (sub == "add")
        {
            if (opts.Pos.Count < 2)
                throw new CliException("missing panel or path",
                    "Usage: glassdeck-cli item add <panelIdOrTitle> <path> [--tab T]");
            Panel panel = FindPanel(cfg, opts.Pos[0]);
            Fence tab = FindTab(panel, opts.Get("tab", null));
            if (FenceKinds.Normalize(tab.Kind) != FenceKinds.Files)
                throw new CliException("tab '" + tab.Title + "' is a " + tab.Kind +
                    " fence; items can only be added to a files fence",
                    "Pick a files tab with --tab, or create one: glassdeck-cli tab add <panel> --title T");
            string path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(opts.Pos[1]));
            bool already = false;
            foreach (string item in tab.Items)
                if (string.Equals(item, path, StringComparison.OrdinalIgnoreCase)) already = true;
            if (!already) tab.Items.Add(path);
            string backup = ctx.Save();
            return Obj("panelId", panel.Id, "tab", tab.Title, "path", path,
                "added", !already, "exists", File.Exists(path) || Directory.Exists(path),
                "backup", backup);
        }

        if (sub == "remove")
        {
            if (opts.Pos.Count < 2)
                throw new CliException("missing panel or path",
                    "Usage: glassdeck-cli item remove <panelIdOrTitle> <path>");
            Panel panel = FindPanel(cfg, opts.Pos[0]);
            string path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(opts.Pos[1]));
            int removed = 0;
            foreach (Fence tab in panel.Tabs)
            {
                for (int i = tab.Items.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(tab.Items[i], path, StringComparison.OrdinalIgnoreCase))
                    {
                        tab.Items.RemoveAt(i);
                        removed++;
                    }
                }
            }
            if (removed == 0)
                throw new CliException("item not found in panel: " + path,
                    "Run 'glassdeck-cli panel list' to see referenced items. " +
                    "Removing an item never deletes the file.");
            string backup = ctx.Save();
            return Obj("panelId", panel.Id, "path", path, "removed", removed, "backup", backup);
        }

        throw new CliException("unknown item subcommand: " + sub,
            "Usage: glassdeck-cli item add <panel> <path> [--tab T] | item remove <panel> <path>", 2);
    }
}
