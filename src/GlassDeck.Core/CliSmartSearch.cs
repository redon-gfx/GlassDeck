namespace GlassDeck.Core;

public static partial class CliRunner
{
    // ---------- smart fences ----------

    private const string SmartCreateUsage =
        "glassdeck-cli smart create --title T --root P [--root P2] [--ext pdf,docx] " +
        "[--name-contains s] [--wildcard *.pdf] [--kind document] [--modified-within-days 7] " +
        "[--min-size-mb N] [--max-size-mb N] [--max-results N] [--recursive true|false]";

    private static List<string> SplitCsv(IEnumerable<string> values)
    {
        List<string> result = new List<string>();
        foreach (string value in values)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            foreach (string part in value.Split(','))
            {
                string trimmed = part.Trim();
                if (trimmed.Length > 0) result.Add(trimmed);
            }
        }
        return result;
    }

    private static object SmartCommand(Context ctx, List<string> args)
    {
        string sub = Subcommand(args, "smart",
            SmartCreateUsage + " | glassdeck-cli smart preview <panelIdOrTitle> [--tab T]");
        Opts opts = Opts.Parse(Tail(args));
        AppConfig cfg = ctx.Load();

        if (sub == "create")
        {
            string title = opts.Require("title", SmartCreateUsage);
            List<string> roots = new List<string>();
            foreach (string root in opts.GetAll("root"))
            {
                if (string.IsNullOrWhiteSpace(root) || root == "true") continue;
                roots.Add(Path.GetFullPath(Environment.ExpandEnvironmentVariables(root.Trim())));
            }
            if (roots.Count == 0)
                throw new CliException("smart fence needs at least one --root folder",
                    "Usage: " + SmartCreateUsage);

            SmartRule rule = new SmartRule();
            foreach (string ext in SplitCsv(opts.GetAll("ext")))
                rule.Extensions.Add(ext.TrimStart('.').ToLowerInvariant());
            rule.NameContains = opts.Get("name-contains", "");
            rule.Wildcard = opts.Get("wildcard", "");
            foreach (string kind in SplitCsv(opts.GetAll("kind")))
            {
                if (!RuleKinds.IsValid(kind))
                    throw new CliException("invalid rule kind: " + kind,
                        "Rule kinds: " + string.Join(", ", RuleKinds.All));
                rule.Kinds.Add(kind.ToLowerInvariant());
            }
            if (opts.Has("modified-within-days"))
            {
                int days = opts.GetInt("modified-within-days", 7);
                if (days < 0)
                    throw new CliException("--modified-within-days must be >= 0",
                        "Example: --modified-within-days 7");
                rule.ModifiedWithinDays = days;
            }
            if (opts.Has("min-size-mb"))
            {
                double mb = opts.GetDouble("min-size-mb", 0);
                if (mb < 0) throw new CliException("--min-size-mb must be >= 0", "Example: --min-size-mb 10");
                rule.MinSizeBytes = (long)(mb * 1024 * 1024);
            }
            if (opts.Has("max-size-mb"))
            {
                double mb = opts.GetDouble("max-size-mb", 0);
                if (mb < 0) throw new CliException("--max-size-mb must be >= 0", "Example: --max-size-mb 100");
                rule.MaxSizeBytes = (long)(mb * 1024 * 1024);
            }
            if (rule.MinSizeBytes.HasValue && rule.MaxSizeBytes.HasValue &&
                rule.MinSizeBytes.Value > rule.MaxSizeBytes.Value)
                throw new CliException("--min-size-mb is larger than --max-size-mb",
                    "Swap them or widen the range.");
            if (opts.Has("max-results"))
            {
                int max = opts.GetInt("max-results", 200);
                if (max < 1 || max > 2000)
                    throw new CliException("--max-results must be 1..2000", "Example: --max-results 200");
                rule.MaxResults = max;
            }
            rule.Recursive = opts.GetBool("recursive", true);
            if (opts.Has("no-recursive")) rule.Recursive = false;

            Fence fence = new Fence
            {
                Title = title.Trim(),
                Kind = FenceKinds.Smart,
                Roots = roots,
                Rule = rule
            };
            Panel panel = NewPanel(cfg, opts, fence);
            string backup = ctx.Save();
            List<string> preview = RuleEngine.Evaluate(fence);
            return Obj("created", panel, "matchCount", preview.Count, "backup", backup);
        }

        if (sub == "preview")
        {
            if (opts.Pos.Count == 0)
                throw new CliException("missing panel id or title",
                    "Usage: glassdeck-cli smart preview <panelIdOrTitle> [--tab T]");
            Panel panel = FindPanel(cfg, opts.Pos[0]);
            Fence tab;
            string tabName = opts.Get("tab", null);
            if (!string.IsNullOrWhiteSpace(tabName))
            {
                tab = FindTab(panel, tabName);
            }
            else
            {
                tab = null;
                foreach (Fence candidate in panel.Tabs)
                    if (FenceKinds.Normalize(candidate.Kind) == FenceKinds.Smart) { tab = candidate; break; }
                if (tab == null) tab = FindTab(panel, null);
            }
            List<string> paths = RuleEngine.Evaluate(tab);
            return Obj("panelId", panel.Id, "tab", tab.Title, "kind", tab.Kind,
                "count", paths.Count, "paths", paths);
        }

        throw new CliException("unknown smart subcommand: " + sub,
            "Usage: " + SmartCreateUsage + " | glassdeck-cli smart preview <panelIdOrTitle>", 2);
    }

    // ---------- search & snapshots ----------

    private static object SearchCommand(Context ctx, List<string> args)
    {
        Opts opts = Opts.Parse(args);
        if (opts.Pos.Count == 0)
            throw new CliException("missing search query",
                "Usage: glassdeck-cli search <query> [--whole-pc] [--limit N]");
        string query = string.Join(" ", opts.Pos);
        int limit = opts.GetInt("limit", 50);
        if (limit < 1 || limit > 500)
            throw new CliException("--limit must be 1..500", "Example: --limit 20");
        bool wholePc = opts.Has("whole-pc") && opts.GetBool("whole-pc", true);

        AppConfig cfg = ctx.Load();
        List<SearchHit> hits = SearchService.SearchFences(cfg, query, limit);
        bool everythingUsed = false;

        if (wholePc && hits.Count < limit)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SearchHit hit in hits) seen.Add(hit.Path);

            string esPath = !string.IsNullOrWhiteSpace(cfg.Settings.EverythingPath)
                ? cfg.Settings.EverythingPath
                : SearchService.FindEverything();
            List<string> extra = new List<string>();
            string source = "folders";
            if (!string.IsNullOrEmpty(esPath) && File.Exists(RuleEngine.Expand(esPath)))
            {
                extra = SearchService.SearchEverything(esPath, query, limit);
                everythingUsed = true;
                source = "everything";
            }
            if (extra.Count == 0 && !everythingUsed)
            {
                extra = SearchService.SearchFolders(
                    SearchService.DefaultUserRoots(), query, limit);
            }
            foreach (string path in extra)
            {
                if (!seen.Add(path)) continue;
                hits.Add(new SearchHit
                {
                    Path = path,
                    Name = Path.GetFileName(path),
                    FenceTitle = "",
                    PanelId = "",
                    Source = source
                });
                if (hits.Count >= limit) break;
            }
        }

        return Obj("query", query, "wholePc", wholePc,
            "everythingUsed", everythingUsed, "count", hits.Count, "hits", hits);
    }

    private static object SnapshotCommand(Context ctx, List<string> args)
    {
        string sub = Subcommand(args, "snapshot",
            "glassdeck-cli snapshot save|list|restore|delete <name>");
        List<string> tail = Tail(args);

        if (sub == "list")
        {
            List<string> names = SnapshotStore.List(ctx.ConfigPath);
            return Obj("snapshots", names, "count", names.Count,
                "dir", SnapshotStore.SnapshotDir(ctx.ConfigPath));
        }

        if (sub != "save" && sub != "restore" && sub != "delete")
            throw new CliException("unknown snapshot subcommand: " + sub,
                "Usage: glassdeck-cli snapshot save|list|restore|delete <name>", 2);
        if (tail.Count == 0)
            throw new CliException("missing snapshot name",
                "Usage: glassdeck-cli snapshot " + sub + " <name>");
        string name = string.Join(" ", tail);
        string clean;
        try { clean = SnapshotStore.SanitizeName(name); }
        catch (ArgumentException ex)
        {
            throw new CliException(ex.Message, "Use letters, numbers, spaces, '-' or '_'.");
        }

        if (sub == "save")
        {
            ctx.Load(); // ensure a config exists to snapshot
            string path = SnapshotStore.Save(ctx.ConfigPath, clean);
            return Obj("saved", clean, "path", path,
                "snapshots", SnapshotStore.List(ctx.ConfigPath));
        }
        if (sub == "restore")
        {
            if (!SnapshotStore.Exists(ctx.ConfigPath, clean))
                throw new CliException("snapshot not found: " + clean,
                    "Run 'glassdeck-cli snapshot list' to see saved snapshots.");
            string backup = ConfigStore.Backup(ctx.ConfigPath);
            if (!SnapshotStore.Restore(ctx.ConfigPath, clean))
                throw new CliException("snapshot is corrupt and was not restored: " + clean,
                    "Your current config is unchanged. Pick another snapshot.");
            ctx.Config = null;
            AppConfig cfg = ctx.Load();
            return Obj("restored", clean, "backup", backup, "panelCount", cfg.Panels.Count);
        }
        // delete
        if (!SnapshotStore.Delete(ctx.ConfigPath, clean))
            throw new CliException("snapshot not found: " + clean,
                "Run 'glassdeck-cli snapshot list' to see saved snapshots.");
        return Obj("deleted", clean, "snapshots", SnapshotStore.List(ctx.ConfigPath));
    }

    // ---------- describe ----------

    private static Dictionary<string, object> Cmd(string command, string usage,
        string description, string example)
    {
        return Obj("command", command, "usage", usage,
            "description", description, "example", example);
    }

    private static object Describe()
    {
        List<object> commands = new List<object>
        {
            Cmd("describe", "glassdeck-cli describe",
                "This catalog: every command, the config schema and agent notes.",
                "glassdeck-cli describe --pretty"),
            Cmd("doctor", "glassdeck-cli doctor",
                "Config path/existence, panel and fence counts, Everything detection, version.",
                "glassdeck-cli doctor"),
            Cmd("config path", "glassdeck-cli config path",
                "Where the config file lives for this invocation.",
                "glassdeck-cli config path"),
            Cmd("config get", "glassdeck-cli config get",
                "The full current configuration as JSON.",
                "glassdeck-cli config get --pretty"),
            Cmd("config export", "glassdeck-cli config export <file>",
                "Write the full configuration to a file (settings, rules, layouts).",
                "glassdeck-cli config export \"$env:USERPROFILE\\glassdeck-before.json\""),
            Cmd("config import", "glassdeck-cli config import <file>",
                "Replace the configuration from a file. Validated first; current config backed up.",
                "glassdeck-cli config import backup.json"),
            Cmd("settings get", "glassdeck-cli settings get [key]",
                "All settings, or one setting by key.",
                "glassdeck-cli settings get opacity"),
            Cmd("settings set", "glassdeck-cli settings set <key> <value>",
                "Change one setting with type/range validation. Keys: " +
                string.Join(", ", SettingKeys) + ".",
                "glassdeck-cli settings set theme dark"),
            Cmd("panel list", "glassdeck-cli panel list",
                "All panels with their tabs, positions and rules.",
                "glassdeck-cli panel list --pretty"),
            Cmd("panel create", PanelCreateUsage,
                "Create a panel holding one fence tab. Kinds: files, folder, smart, notes, clock, calendar. --desktop GUID|all pins it to a virtual desktop.",
                "glassdeck-cli panel create --title Projects --kind folder --folder C:\\Work"),
            Cmd("panel delete", "glassdeck-cli panel delete <idOrTitle>",
                "Delete a panel (by id or any of its tab titles). Files are never deleted.",
                "glassdeck-cli panel delete Projects"),
            Cmd("panel set",
                "glassdeck-cli panel set <idOrTitle> [--opacity 0.5|clear] [--color #RRGGBB|clear] " +
                "[--x N] [--y N] [--width N] [--height N] [--rolled-up true] [--active-tab N] [--desktop GUID|all]",
                "Adjust one panel's appearance, position, state or virtual-desktop assignment (--desktop all = every desktop).",
                "glassdeck-cli panel set Projects --opacity 0.5 --color #223344"),
            Cmd("tab add",
                "glassdeck-cli tab add <panelIdOrTitle> --title T [--kind K] [--folder P] [--view icons|list]",
                "Add a tab (fence) to an existing panel and make it active.",
                "glassdeck-cli tab add Projects --title Ideas --kind notes"),
            Cmd("tab delete", "glassdeck-cli tab delete <panelIdOrTitle> <tabIdOrTitle>",
                "Remove a tab. A panel always keeps at least one tab.",
                "glassdeck-cli tab delete Projects Ideas"),
            Cmd("item add", "glassdeck-cli item add <panelIdOrTitle> <path> [--tab T]",
                "Reference a file/folder in a files fence. The file itself is not moved.",
                "glassdeck-cli item add Programs C:\\Tools\\app.exe"),
            Cmd("item remove", "glassdeck-cli item remove <panelIdOrTitle> <path>",
                "Remove a reference from a panel. The file itself is not deleted.",
                "glassdeck-cli item remove Programs C:\\Tools\\app.exe"),
            Cmd("smart create", SmartCreateUsage,
                "Create a smart fence: a live saved search over root folders. " +
                "New matching files appear automatically; files stay where they are.",
                "glassdeck-cli smart create --title PDFs --root C:\\Users\\me\\Downloads " +
                "--ext pdf --modified-within-days 7"),
            Cmd("smart preview", "glassdeck-cli smart preview <panelIdOrTitle> [--tab T]",
                "Evaluate a fence now and list the paths it would show.",
                "glassdeck-cli smart preview PDFs"),
            Cmd("search", "glassdeck-cli search <query> [--whole-pc] [--limit N]",
                "Search inside fences; --whole-pc also searches the PC via Everything " +
                "(es.exe) when available, else the user's main folders.",
                "glassdeck-cli search report --whole-pc --limit 20"),
            Cmd("snapshot save", "glassdeck-cli snapshot save <name>",
                "Save the current layout+config under a name.",
                "glassdeck-cli snapshot save before-cleanup"),
            Cmd("snapshot list", "glassdeck-cli snapshot list",
                "List saved snapshots.",
                "glassdeck-cli snapshot list"),
            Cmd("snapshot restore", "glassdeck-cli snapshot restore <name>",
                "Restore a snapshot (current config backed up first).",
                "glassdeck-cli snapshot restore before-cleanup"),
            Cmd("snapshot delete", "glassdeck-cli snapshot delete <name>",
                "Delete a snapshot.",
                "glassdeck-cli snapshot delete before-cleanup"),
        };

        return Obj(
            "name", "glassdeck-cli",
            "version", Version,
            "description",
                "Configure GlassDeck, a free open-source Windows desktop organizer: " +
                "glass panels (fences) grouping files, tabs per panel, smart fences " +
                "that fill themselves from saved search rules, Peek search.",
            "output",
                "Always one JSON object: {\"ok\":true,\"data\":...} or " +
                "{\"ok\":false,\"error\":\"...\",\"hint\":\"...\"}. Exit 0 ok, 1 error, 2 unknown command.",
            "globalFlags", new List<object>
            {
                Obj("flag", "--config <path>", "meaning",
                    "Use this config file (else GLASSDECK_CONFIG, portable.txt, or %APPDATA%\\GlassDeck\\config.json)"),
                Obj("flag", "--portable", "meaning", "Keep config in ./config beside the exe"),
                Obj("flag", "--pretty", "meaning", "Indent the JSON output"),
            },
            "commands", commands,
            "settings", Obj(
                "theme", "system|dark|light",
                "language", "language code; available: " + string.Join(", ", Localizer.AvailableLanguages),
                "opacity", "number 0.15..1 (global glass opacity)",
                "iconSize", "integer 24..96",
                "accent", "#RRGGBB",
                "peekHotkey", "e.g. Ctrl+Alt+Space",
                "everythingPath", "path to es.exe, empty = auto-detect",
                "searchWholePc", "boolean",
                "startWithWindows", "boolean",
                "hideDesktopIcons", "boolean",
                "lockLayout", "boolean",
                "showClockSeconds", "boolean",
                "ecoMode", "boolean (pause glass/clock in background)",
                "doubleClickDesktop", "boolean (double-click empty desktop toggles fences)"),
            "configSchema", Obj(
                "version", 1,
                "settings", "object, see 'settings' above",
                "panels", "array of panels; each panel is one glass window on the desktop",
                "panel", Obj(
                    "id", "guid string", "x", "number", "y", "number",
                    "width", "number >= 120", "height", "number >= 60",
                    "opacity", "number 0.15..1 or null (= global)",
                    "color", "#RRGGBB or null (= theme)",
                    "rolledUp", "boolean", "activeTab", "integer index",
                    "desktop", "virtual-desktop GUID or null (= every desktop)",
                    "tabs", "array of fences"),
                "fence", Obj(
                    "id", "guid string", "title", "string",
                    "kind", "files|folder|smart|notes|clock|calendar",
                    "items", "files kind: referenced paths (never moved)",
                    "folderPath", "folder kind: live folder to mirror",
                    "roots", "smart kind: folders to search",
                    "rule", "smart kind: saved search, see 'rule'",
                    "noteText", "notes kind: text; lines starting [ ] or [x] are to-dos",
                    "view", "icons|list"),
                "rule", Obj(
                    "extensions", "array without dot, e.g. [\"pdf\",\"docx\"]",
                    "nameContains", "substring of the file name",
                    "wildcard", "name pattern with * and ?, e.g. \"*.pdf\"",
                    "kinds", "array of file|folder|shortcut|image|document|audio|video|archive|program",
                    "minSizeBytes", "number or null", "maxSizeBytes", "number or null",
                    "modifiedWithinDays", "integer or null",
                    "recursive", "boolean", "maxResults", "integer 1..2000")),
            "agentNotes", new List<string>
            {
                "Inspect before changing: run doctor, config get and panel list first.",
                "Back up before bulk changes: config export <file> and/or snapshot save <name>.",
                "Every mutation also keeps the previous config as config.json.bak and reports it as data.backup.",
                "Panels and tabs can be addressed by id or by exact title (case-insensitive).",
                "Rules and smart fences never move, rename or delete files; they only choose what a fence shows.",
                "The running app watches the config file and applies CLI changes live.",
                "Prefer smart fences with rules over adding many items by hand, so new files sort themselves.",
            });
    }
}
