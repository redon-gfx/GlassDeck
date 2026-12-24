using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GlassDeck.Core;

/// <summary>
/// The agent/script interface. Every invocation prints exactly one JSON object
/// to stdout: {"ok":true,"data":...} or {"ok":false,"error":...,"hint":...}.
/// Mutations back the config up first (config.json.bak) and say what changed.
/// Run `glassdeck-cli describe` for the full catalog.
/// </summary>
public static partial class CliRunner
{
    public const string Version = "0.2.0";

    private class CliException : Exception
    {
        public string Hint;
        public int ExitCode;
        public CliException(string message, string hint) : base(message)
        {
            Hint = hint;
            ExitCode = 1;
        }
        public CliException(string message, string hint, int exitCode) : base(message)
        {
            Hint = hint;
            ExitCode = exitCode;
        }
    }

    private class Context
    {
        public string ConfigPath;
        public bool Portable;
        public bool Pretty;
        public AppConfig Config; // lazily loaded

        public AppConfig Load()
        {
            if (Config == null) Config = ConfigStore.Load(ConfigPath);
            return Config;
        }

        public string Save()
        {
            string backup = ConfigStore.Backup(ConfigPath);
            ConfigStore.Save(ConfigPath, Config);
            return backup;
        }
    }

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (stdout == null) stdout = Console.Out;
        Context ctx = new Context();
        List<string> rest = new List<string>();
        string explicitConfig = null;

        string[] argv = args ?? new string[0];
        for (int i = 0; i < argv.Length; i++)
        {
            string a = argv[i];
            if (a == "--pretty") ctx.Pretty = true;
            else if (a == "--portable") ctx.Portable = true;
            else if (a == "--json") { /* JSON is always on */ }
            else if (a == "--config" && i + 1 < argv.Length) explicitConfig = argv[++i];
            else if (a.StartsWith("--config=", StringComparison.Ordinal))
                explicitConfig = a.Substring("--config=".Length);
            else rest.Add(a);
        }
        ctx.ConfigPath = ConfigStore.ResolvePath(explicitConfig, ctx.Portable);

        try
        {
            object data = Dispatch(ctx, rest);
            WriteJson(stdout, ctx.Pretty, true, data, null, null);
            return 0;
        }
        catch (CliException ex)
        {
            WriteJson(stdout, ctx.Pretty, false, null, ex.Message, ex.Hint);
            return ex.ExitCode;
        }
        catch (Exception ex)
        {
            WriteJson(stdout, ctx.Pretty, false, null, ex.Message,
                "Run 'glassdeck-cli describe' for the command catalog.");
            return 1;
        }
    }

    private static void WriteJson(TextWriter stdout, bool pretty, bool ok,
        object data, string error, string hint)
    {
        Dictionary<string, object> envelope = new Dictionary<string, object>();
        envelope["ok"] = ok;
        if (ok) envelope["data"] = data;
        else
        {
            envelope["error"] = error ?? "unknown error";
            envelope["hint"] = hint ?? "Run 'glassdeck-cli describe' for the command catalog.";
        }
        JsonSerializerOptions options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = pretty,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        stdout.WriteLine(JsonSerializer.Serialize(envelope, options));
        stdout.Flush();
    }

    private static object Dispatch(Context ctx, List<string> args)
    {
        if (args.Count == 0) return Describe();
        string command = args[0].ToLowerInvariant();
        List<string> tail = args.GetRange(1, args.Count - 1);

        switch (command)
        {
            case "describe":
            case "help":
            case "--help":
            case "-h":
                return Describe();
            case "version":
            case "--version":
                return Obj("name", "glassdeck-cli", "version", Version);
            case "doctor": return Doctor(ctx);
            case "config": return ConfigCommand(ctx, tail);
            case "settings": return SettingsCommand(ctx, tail);
            case "panel": return PanelCommand(ctx, tail);
            case "tab": return TabCommand(ctx, tail);
            case "item": return ItemCommand(ctx, tail);
            case "smart": return SmartCommand(ctx, tail);
            case "search": return SearchCommand(ctx, tail);
            case "snapshot": return SnapshotCommand(ctx, tail);
            default:
                throw new CliException("unknown command: " + args[0],
                    "Run 'glassdeck-cli describe' for the command catalog.", 2);
        }
    }

    // ---------- small helpers ----------

    private static Dictionary<string, object> Obj(params object[] keysAndValues)
    {
        Dictionary<string, object> map = new Dictionary<string, object>();
        for (int i = 0; i + 1 < keysAndValues.Length; i += 2)
            map[(string)keysAndValues[i]] = keysAndValues[i + 1];
        return map;
    }

    private class Opts
    {
        public readonly List<string> Pos = new List<string>();
        private readonly Dictionary<string, List<string>> _map =
            new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        public static Opts Parse(List<string> args)
        {
            Opts opts = new Opts();
            for (int i = 0; i < args.Count; i++)
            {
                string a = args[i];
                if (a.StartsWith("--", StringComparison.Ordinal) && a.Length > 2)
                {
                    string body = a.Substring(2);
                    string key;
                    string value;
                    int eq = body.IndexOf('=');
                    if (eq >= 0)
                    {
                        key = body.Substring(0, eq);
                        value = body.Substring(eq + 1);
                    }
                    else
                    {
                        key = body;
                        if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                            value = args[++i];
                        else
                            value = "true";
                    }
                    List<string> list;
                    if (!opts._map.TryGetValue(key, out list))
                    {
                        list = new List<string>();
                        opts._map[key] = list;
                    }
                    list.Add(value);
                }
                else
                {
                    opts.Pos.Add(a);
                }
            }
            return opts;
        }

        public bool Has(string key) { return _map.ContainsKey(key); }

        public string Get(string key, string fallback)
        {
            List<string> list;
            return _map.TryGetValue(key, out list) && list.Count > 0 ? list[list.Count - 1] : fallback;
        }

        public List<string> GetAll(string key)
        {
            List<string> list;
            return _map.TryGetValue(key, out list) ? new List<string>(list) : new List<string>();
        }

        public string Require(string key, string usage)
        {
            string value = Get(key, null);
            if (string.IsNullOrWhiteSpace(value) || value == "true")
                throw new CliException("missing --" + key, "Usage: " + usage);
            return value;
        }

        public double GetDouble(string key, double fallback)
        {
            string raw = Get(key, null);
            if (raw == null) return fallback;
            double value;
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                throw new CliException("--" + key + " must be a number, got: " + raw,
                    "Use invariant decimals, e.g. --" + key + " 0.5");
            return value;
        }

        public int GetInt(string key, int fallback)
        {
            string raw = Get(key, null);
            if (raw == null) return fallback;
            int value;
            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                throw new CliException("--" + key + " must be an integer, got: " + raw,
                    "Example: --" + key + " 7");
            return value;
        }

        public bool GetBool(string key, bool fallback)
        {
            string raw = Get(key, null);
            if (raw == null) return fallback;
            return ParseBool(raw, "--" + key);
        }
    }

    private static bool ParseBool(string raw, string what)
    {
        string v = (raw ?? "").Trim().ToLowerInvariant();
        if (v == "true" || v == "1" || v == "yes" || v == "on") return true;
        if (v == "false" || v == "0" || v == "no" || v == "off") return false;
        throw new CliException(what + " must be true or false, got: " + raw,
            "Accepted: true, false, 1, 0, yes, no, on, off.");
    }

    private static string Subcommand(List<string> args, string group, string usage)
    {
        if (args.Count == 0)
            throw new CliException("missing " + group + " subcommand", "Usage: " + usage, 2);
        return args[0].ToLowerInvariant();
    }

    private static List<string> Tail(List<string> args)
    {
        return args.Count <= 1 ? new List<string>() : args.GetRange(1, args.Count - 1);
    }

    private static Panel FindPanel(AppConfig cfg, string idOrTitle)
    {
        if (string.IsNullOrWhiteSpace(idOrTitle))
            throw new CliException("missing panel id or title",
                "Run 'glassdeck-cli panel list' to see panels.");
        foreach (Panel panel in cfg.Panels)
            if (string.Equals(panel.Id, idOrTitle, StringComparison.OrdinalIgnoreCase))
                return panel;
        foreach (Panel panel in cfg.Panels)
            foreach (Fence tab in panel.Tabs)
                if (string.Equals(tab.Title, idOrTitle, StringComparison.OrdinalIgnoreCase))
                    return panel;
        throw new CliException("panel not found: " + idOrTitle,
            "Run 'glassdeck-cli panel list' to see panel ids and titles.");
    }

    private static Fence FindTab(Panel panel, string idOrTitle)
    {
        if (string.IsNullOrWhiteSpace(idOrTitle))
        {
            int i = panel.ActiveTab;
            if (i < 0 || i >= panel.Tabs.Count) i = 0;
            return panel.Tabs[i];
        }
        foreach (Fence tab in panel.Tabs)
            if (string.Equals(tab.Id, idOrTitle, StringComparison.OrdinalIgnoreCase))
                return tab;
        foreach (Fence tab in panel.Tabs)
            if (string.Equals(tab.Title, idOrTitle, StringComparison.OrdinalIgnoreCase))
                return tab;
        throw new CliException("tab not found in panel: " + idOrTitle,
            "Run 'glassdeck-cli panel list' to see tab ids and titles.");
    }

    private static string ValidateKind(string raw, string usage)
    {
        if (!FenceKinds.IsValid(raw))
            throw new CliException("invalid kind: " + raw,
                "Kind must be one of: " + string.Join(", ", FenceKinds.All) + ". Usage: " + usage);
        return raw.Trim().ToLowerInvariant();
    }

    private static string ValidateColor(string raw)
    {
        if (raw == null) return null;
        string v = raw.Trim();
        if (v.Equals("null", StringComparison.OrdinalIgnoreCase) ||
            v.Equals("clear", StringComparison.OrdinalIgnoreCase) ||
            v.Equals("none", StringComparison.OrdinalIgnoreCase))
            return null;
        if (!Regex.IsMatch(v, "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"))
            throw new CliException("invalid color: " + raw, "Use #RRGGBB, e.g. #7C5CFF, or 'clear'.");
        return v.ToUpperInvariant();
    }

    // ---------- doctor / config ----------

    private static object Doctor(Context ctx)
    {
        bool exists = File.Exists(ctx.ConfigPath);
        AppConfig cfg = ctx.Load();
        int fences = 0;
        foreach (Panel panel in cfg.Panels) fences += panel.Tabs.Count;
        string everything = !string.IsNullOrWhiteSpace(cfg.Settings.EverythingPath)
            ? cfg.Settings.EverythingPath
            : SearchService.FindEverything();
        return Obj(
            "name", "glassdeck-cli",
            "version", Version,
            "configPath", ctx.ConfigPath,
            "configExists", exists,
            "portable", ctx.Portable,
            "panelCount", cfg.Panels.Count,
            "fenceCount", fences,
            "language", cfg.Settings.Language,
            "everythingPath", everything,
            "everythingFound", !string.IsNullOrEmpty(everything) && File.Exists(everything),
            "snapshots", SnapshotStore.List(ctx.ConfigPath));
    }

    private static object ConfigCommand(Context ctx, List<string> args)
    {
        string sub = Subcommand(args, "config",
            "glassdeck-cli config path|get|export <file>|import <file>");
        List<string> tail = Tail(args);
        switch (sub)
        {
            case "path":
                return Obj("path", ctx.ConfigPath, "exists", File.Exists(ctx.ConfigPath));
            case "get":
                return ctx.Load();
            case "export":
            {
                if (tail.Count == 0)
                    throw new CliException("missing export file",
                        "Usage: glassdeck-cli config export <file>");
                string target = Path.GetFullPath(Environment.ExpandEnvironmentVariables(tail[0]));
                string dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                AppConfig cfg = ctx.Load();
                File.WriteAllText(target, ConfigStore.Serialize(cfg) + "\n", new UTF8Encoding(false));
                return Obj("exportedTo", target, "panelCount", cfg.Panels.Count);
            }
            case "import":
            {
                if (tail.Count == 0)
                    throw new CliException("missing import file",
                        "Usage: glassdeck-cli config import <file>");
                string source = Path.GetFullPath(Environment.ExpandEnvironmentVariables(tail[0]));
                if (!File.Exists(source))
                    throw new CliException("import file not found: " + source,
                        "Check the path, or run 'glassdeck-cli config export <file>' first.");
                string json = File.ReadAllText(source, Encoding.UTF8);
                AppConfig imported;
                string error;
                if (!ConfigStore.TryParse(json, out imported, out error))
                    throw new CliException("invalid config file: " + error,
                        "The file must match the schema in 'glassdeck-cli describe'. Nothing was changed.");
                string backup = ConfigStore.Backup(ctx.ConfigPath);
                ctx.Config = imported;
                ConfigStore.Save(ctx.ConfigPath, imported);
                return Obj("importedFrom", source, "backup", backup,
                    "panelCount", imported.Panels.Count);
            }
            default:
                throw new CliException("unknown config subcommand: " + sub,
                    "Usage: glassdeck-cli config path|get|export <file>|import <file>", 2);
        }
    }
}
