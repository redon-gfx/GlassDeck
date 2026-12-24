using System.Text;
using System.Text.Json;
using GlassDeck.Core;

// Assert-based console tests: no framework, exit 0 = all pass, 1 = failures.
int passed = 0;
int failed = 0;

void Check(bool condition, string name)
{
    if (condition)
    {
        passed++;
        Console.WriteLine("PASS " + name);
    }
    else
    {
        failed++;
        Console.WriteLine("FAIL " + name);
    }
}

void CheckEqual(object expected, object actual, string name)
{
    bool ok = expected == null ? actual == null : expected.Equals(actual);
    if (!ok)
        Console.WriteLine("  expected: " + (expected ?? "<null>") +
                          "  actual: " + (actual ?? "<null>"));
    Check(ok, name);
}

string root = Path.Combine(Path.GetTempPath(),
    "glassdeck-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);

try
{
    // ---------- config roundtrip + atomic save ----------
    string configPath = Path.Combine(root, "config.json");
    AppConfig cfg = ConfigStore.CreateDefault();
    CheckEqual(4, cfg.Panels.Count, "default config has 4 panels");
    CheckEqual("Downloads", cfg.Panels[3].Tabs[0].Title, "default 4th panel is Downloads");
    CheckEqual(FenceKinds.Smart, cfg.Panels[3].Tabs[0].Kind, "Downloads fence is smart");
    CheckEqual(7, cfg.Panels[3].Tabs[0].Rule.ModifiedWithinDays, "Downloads rule is last 7 days");

    cfg.Settings.Theme = "dark";
    cfg.Settings.Opacity = 0.5;
    cfg.Settings.IconSize = 48;
    cfg.Panels[0].Tabs[0].Items.Add(@"C:\Tools\app.exe");
    ConfigStore.Save(configPath, cfg);

    string json = File.ReadAllText(configPath);
    Check(json.Contains("\"iconSize\""), "config JSON uses camelCase iconSize");
    Check(!json.Contains("\"IconSize\""), "config JSON has no PascalCase IconSize");
    Check(json.Contains("\"peekHotkey\""), "config JSON uses camelCase peekHotkey");

    AppConfig loaded = ConfigStore.Load(configPath);
    CheckEqual("dark", loaded.Settings.Theme, "roundtrip theme");
    CheckEqual(0.5, loaded.Settings.Opacity, "roundtrip opacity");
    CheckEqual(48, loaded.Settings.IconSize, "roundtrip iconSize");
    CheckEqual(1, loaded.Panels[0].Tabs[0].Items.Count, "roundtrip items");
    CheckEqual(cfg.Panels[0].Id, loaded.Panels[0].Id, "roundtrip panel id");

    loaded.Settings.Theme = "light";
    ConfigStore.Save(configPath, loaded);
    Check(File.Exists(configPath + ".bak"), "save keeps config.json.bak");
    Check(File.ReadAllText(configPath + ".bak").Contains("\"dark\""),
        ".bak holds the previous version");
    CheckEqual("light", ConfigStore.Load(configPath).Settings.Theme, "second save wins");
    Check(Directory.GetFiles(root, "*.tmp.*").Length == 0, "no temp files left after save");

    // Partial / hand-edited JSON normalizes instead of crashing.
    AppConfig partial;
    string parseError;
    Check(ConfigStore.TryParse("{\"settings\":{\"opacity\":5},\"panels\":[{\"tabs\":[]}]}",
        out partial, out parseError), "partial JSON parses");
    CheckEqual(1.0, partial.Settings.Opacity, "opacity clamped to 1");
    CheckEqual(1, partial.Panels[0].Tabs.Count, "empty tabs get a default fence");
    Check(!ConfigStore.TryParse("{not json", out partial, out parseError) &&
          parseError != null, "invalid JSON rejected with error");

    // ---------- corrupt recovery ----------
    string corruptPath = Path.Combine(root, "corrupt.json");
    File.WriteAllText(corruptPath, "{ this is not json !!!");
    AppConfig recovered = ConfigStore.Load(corruptPath);
    CheckEqual(4, recovered.Panels.Count, "corrupt config recovers to default");
    bool corruptBackup = false;
    foreach (string file in Directory.GetFiles(root))
        if (Path.GetFileName(file).Contains("corrupt-") && file.EndsWith(".bak"))
            corruptBackup = true;
    Check(corruptBackup, "corrupt config preserved as .corrupt-*.bak");
    CheckEqual(4, ConfigStore.Load(corruptPath).Panels.Count,
        "recovered config file is valid afterwards");

    // Missing file is created.
    string missingPath = Path.Combine(root, "sub", "config.json");
    CheckEqual(4, ConfigStore.Load(missingPath).Panels.Count, "missing config created");
    Check(File.Exists(missingPath), "missing config written to disk");

    // ---------- rule matching ----------
    string filesDir = Path.Combine(root, "files");
    Directory.CreateDirectory(Path.Combine(filesDir, "sub"));
    string pdfNew = Path.Combine(filesDir, "report.pdf");
    string pdfOld = Path.Combine(filesDir, "old.pdf");
    string txt = Path.Combine(filesDir, "notes.txt");
    string png = Path.Combine(filesDir, "photo.png");
    string lnk = Path.Combine(filesDir, "shortcut.lnk");
    string big = Path.Combine(filesDir, "big.bin");
    string subPdf = Path.Combine(filesDir, "sub", "nested.pdf");
    string hidden = Path.Combine(filesDir, ".hidden.pdf");
    File.WriteAllText(pdfNew, "pdf");
    File.WriteAllText(pdfOld, "pdf");
    File.WriteAllText(txt, "hello world");
    File.WriteAllText(png, "png");
    File.WriteAllText(lnk, "lnk");
    File.WriteAllBytes(big, new byte[5000]);
    File.WriteAllText(subPdf, "pdf");
    File.WriteAllText(hidden, "pdf");
    DateTime now = DateTime.UtcNow;
    File.SetLastWriteTimeUtc(pdfOld, now.AddDays(-30));

    Check(RuleEngine.Matches(pdfNew,
        new SmartRule { Extensions = new List<string> { "pdf" } }, now), "rule ext matches");
    Check(RuleEngine.Matches(pdfNew,
        new SmartRule { Extensions = new List<string> { ".PDF" } }, now),
        "rule ext ignores dot and case");
    Check(!RuleEngine.Matches(txt,
        new SmartRule { Extensions = new List<string> { "pdf" } }, now), "rule ext rejects");
    Check(RuleEngine.Matches(png,
        new SmartRule { Kinds = new List<string> { "image" } }, now), "rule kind image");
    Check(RuleEngine.Matches(lnk,
        new SmartRule { Kinds = new List<string> { "shortcut" } }, now), "rule kind shortcut");
    Check(RuleEngine.Matches(Path.Combine(filesDir, "sub"),
        new SmartRule { Kinds = new List<string> { "folder" } }, now), "rule kind folder");
    Check(RuleEngine.Matches(pdfNew,
        new SmartRule { Kinds = new List<string> { "file" } }, now),
        "rule kind file is umbrella");
    Check(!RuleEngine.Matches(Path.Combine(filesDir, "sub"),
        new SmartRule { Kinds = new List<string> { "file" } }, now),
        "rule kind file excludes folders");
    Check(RuleEngine.Matches(pdfNew,
        new SmartRule { Wildcard = "rep*.pdf" }, now), "rule wildcard matches");
    Check(!RuleEngine.Matches(pdfNew,
        new SmartRule { Wildcard = "*.docx" }, now), "rule wildcard rejects");
    Check(RuleEngine.Matches(pdfNew,
        new SmartRule { NameContains = "PORT" }, now), "rule nameContains case-insensitive");
    Check(RuleEngine.Matches(big,
        new SmartRule { MinSizeBytes = 1000 }, now), "rule min size matches");
    Check(!RuleEngine.Matches(txt,
        new SmartRule { MinSizeBytes = 1000 }, now), "rule min size rejects");
    Check(RuleEngine.Matches(txt,
        new SmartRule { MaxSizeBytes = 1000 }, now), "rule max size matches");
    Check(!RuleEngine.Matches(big,
        new SmartRule { MaxSizeBytes = 1000 }, now), "rule max size rejects");
    Check(RuleEngine.Matches(pdfNew,
        new SmartRule { ModifiedWithinDays = 7 }, now), "rule date recent matches");
    Check(!RuleEngine.Matches(pdfOld,
        new SmartRule { ModifiedWithinDays = 7 }, now), "rule date old rejects");
    CheckEqual("document", RuleEngine.KindOf(pdfNew), "KindOf pdf is document");
    CheckEqual("archive", RuleEngine.KindOf("x.zip"), "KindOf zip is archive");
    CheckEqual("program", RuleEngine.KindOf("x.exe"), "KindOf exe is program");

    // ---------- smart / folder / files evaluate ----------
    Fence smart = new Fence
    {
        Title = "PDFs",
        Kind = FenceKinds.Smart,
        Roots = new List<string> { filesDir },
        Rule = new SmartRule
        {
            Extensions = new List<string> { "pdf" },
            Recursive = true,
            MaxResults = 200
        }
    };
    List<string> smartHits = RuleEngine.Evaluate(smart);
    Check(smartHits.Contains(pdfNew), "smart evaluate finds top-level pdf");
    Check(smartHits.Contains(subPdf), "smart evaluate recurses");
    Check(!smartHits.Contains(hidden), "smart evaluate skips hidden");
    Check(!smartHits.Contains(txt), "smart evaluate filters by rule");

    smart.Rule.Recursive = false;
    Check(!RuleEngine.Evaluate(smart).Contains(subPdf), "smart non-recursive stays top-level");

    smart.Rule.Recursive = true;
    smart.Rule.ModifiedWithinDays = 7;
    List<string> recent = RuleEngine.Evaluate(smart);
    Check(recent.Contains(pdfNew) && !recent.Contains(pdfOld),
        "smart evaluate applies date rule");

    smart.Rule.ModifiedWithinDays = null;
    smart.Rule.MaxResults = 1;
    CheckEqual(1, RuleEngine.Evaluate(smart).Count, "smart evaluate respects maxResults");

    Fence folder = new Fence
    {
        Title = "Files",
        Kind = FenceKinds.Folder,
        FolderPath = filesDir
    };
    List<string> folderHits = RuleEngine.Evaluate(folder);
    Check(folderHits.Contains(txt) && folderHits.Contains(Path.Combine(filesDir, "sub")),
        "folder fence lists entries");
    CheckEqual(Path.Combine(filesDir, "sub"), folderHits[0], "folder fence sorts folders first");
    Check(!folderHits.Contains(hidden), "folder fence skips hidden");

    Fence files = new Fence
    {
        Title = "Pinned",
        Kind = FenceKinds.Files,
        Items = new List<string> { txt, Path.Combine(filesDir, "gone.txt"), txt }
    };
    List<string> fileHits = RuleEngine.Evaluate(files);
    CheckEqual(1, fileHits.Count, "files fence drops missing and duplicates");

    // ---------- search fences ----------
    AppConfig searchCfg = new AppConfig();
    Panel panel = new Panel();
    panel.Tabs.Add(new Fence
    {
        Title = "Docs",
        Kind = FenceKinds.Files,
        Items = new List<string> { pdfNew, txt }
    });
    searchCfg.Panels.Add(panel);
    List<SearchHit> hits = SearchService.SearchFences(searchCfg, "report", 10);
    CheckEqual(1, hits.Count, "search fences finds by name");
    CheckEqual("Docs", hits[0].FenceTitle, "search hit carries fence title");
    CheckEqual(panel.Id, hits[0].PanelId, "search hit carries panel id");
    CheckEqual(0, SearchService.SearchFences(searchCfg, "zzzz", 10).Count,
        "search fences no match");
    CheckEqual(0, SearchService.SearchFences(searchCfg, "", 10).Count,
        "search fences empty query");
    List<string> folderSearch = SearchService.SearchFolders(
        new List<string> { filesDir }, "nested", 10);
    Check(folderSearch.Contains(subPdf), "search folders recurses");
    CheckEqual(0, SearchService.SearchEverything("", "report", 5).Count >= 0 ? 0 : 1,
        "search everything without es.exe does not throw");

    // ---------- localizer fallback ----------
    CheckEqual("Settings", Localizer.Load("en").T("settings"), "localizer english");
    CheckEqual("Settings", Localizer.Load("xx").T("settings"),
        "localizer unknown language falls back to english");
    CheckEqual("en", Localizer.Load("xx").Language, "localizer unknown language code -> en");
    CheckEqual("fr", Localizer.NormalizeLanguage("fr-FR"), "localizer strips region");
    CheckEqual("no.such.key", Localizer.Load("en").T("no.such.key"),
        "localizer unknown key returns key");
    Check(Localizer.Load("ar").IsRtl, "localizer arabic is RTL");
    Check(Localizer.AvailableLanguages.Length >= 9, "localizer lists languages");

    // ---------- CLI end to end ----------
    string cliConfig = Path.Combine(root, "cli", "config.json");

    (int code, JsonDocument doc) RunCli(params string[] args)
    {
        List<string> full = new List<string>(args);
        full.Add("--config");
        full.Add(cliConfig);
        StringWriter stdout = new StringWriter();
        StringWriter stderr = new StringWriter();
        int exit = CliRunner.Run(full.ToArray(), stdout, stderr);
        return (exit, JsonDocument.Parse(stdout.ToString()));
    }

    var describe = RunCli("describe");
    CheckEqual(0, describe.code, "cli describe exit 0");
    Check(describe.doc.RootElement.GetProperty("ok").GetBoolean(), "cli describe ok");
    JsonElement commands = describe.doc.RootElement.GetProperty("data").GetProperty("commands");
    Check(commands.GetArrayLength() >= 15, "cli describe catalogs commands");
    bool hasSmartCreate = false;
    foreach (JsonElement cmd in commands.EnumerateArray())
        if (cmd.GetProperty("command").GetString() == "smart create") hasSmartCreate = true;
    Check(hasSmartCreate, "cli describe includes smart create");
    Check(describe.doc.RootElement.GetProperty("data")
        .TryGetProperty("configSchema", out JsonElement _), "cli describe includes schema");

    var noArgs = RunCli();
    Check(noArgs.doc.RootElement.GetProperty("ok").GetBoolean(), "cli no args shows describe");

    var unknown = RunCli("frobnicate");
    CheckEqual(2, unknown.code, "cli unknown command exit 2");
    Check(!unknown.doc.RootElement.GetProperty("ok").GetBoolean(), "cli unknown not ok");
    Check(unknown.doc.RootElement.GetProperty("hint").GetString().Contains("describe"),
        "cli unknown hint points at describe");

    var doctor = RunCli("doctor");
    Check(doctor.doc.RootElement.GetProperty("data")
        .GetProperty("configPath").GetString() == cliConfig, "cli doctor reports config path");
    CheckEqual(4, doctor.doc.RootElement.GetProperty("data")
        .GetProperty("panelCount").GetInt32(), "cli doctor panel count");

    var setOpacity = RunCli("settings", "set", "opacity", "0.5");
    Check(setOpacity.doc.RootElement.GetProperty("ok").GetBoolean(), "cli settings set opacity");
    CheckEqual(0.5, setOpacity.doc.RootElement.GetProperty("data")
        .GetProperty("value").GetDouble(), "cli settings set returns typed value");
    Check(File.Exists(cliConfig + ".bak"), "cli mutation backed up config");

    var badOpacity = RunCli("settings", "set", "opacity", "2");
    CheckEqual(1, badOpacity.code, "cli settings set rejects opacity > 1");
    var badTheme = RunCli("settings", "set", "theme", "purple");
    Check(!badTheme.doc.RootElement.GetProperty("ok").GetBoolean(),
        "cli settings set rejects bad theme");
    var kebab = RunCli("settings", "set", "icon-size", "48");
    Check(kebab.doc.RootElement.GetProperty("ok").GetBoolean(),
        "cli settings accepts kebab-case key");
    var getIcon = RunCli("settings", "get", "iconSize");
    CheckEqual(48, getIcon.doc.RootElement.GetProperty("data")
        .GetProperty("value").GetInt32(), "cli settings get iconSize");

    var panelCreate = RunCli("panel", "create", "--title", "Work", "--kind", "files");
    Check(panelCreate.doc.RootElement.GetProperty("ok").GetBoolean(), "cli panel create");
    string workId = panelCreate.doc.RootElement.GetProperty("data")
        .GetProperty("created").GetProperty("id").GetString();
    Check(!string.IsNullOrEmpty(workId), "cli panel create returns id");

    var itemAdd = RunCli("item", "add", "Work", pdfNew);
    Check(itemAdd.doc.RootElement.GetProperty("data")
        .GetProperty("added").GetBoolean(), "cli item add by panel title");

    var tabAdd = RunCli("tab", "add", "Work", "--title", "Ideas", "--kind", "notes");
    Check(tabAdd.doc.RootElement.GetProperty("ok").GetBoolean(), "cli tab add");

    var panelSet = RunCli("panel", "set", "Work", "--opacity", "0.4", "--color", "#223344");
    Check(panelSet.doc.RootElement.GetProperty("ok").GetBoolean(), "cli panel set");

    var smartCreate = RunCli("smart", "create", "--title", "PDFs",
        "--root", filesDir, "--ext", "pdf");
    Check(smartCreate.doc.RootElement.GetProperty("ok").GetBoolean(), "cli smart create");
    Check(smartCreate.doc.RootElement.GetProperty("data")
        .GetProperty("matchCount").GetInt32() >= 2, "cli smart create reports matches");

    var preview = RunCli("smart", "preview", "PDFs");
    Check(preview.doc.RootElement.GetProperty("ok").GetBoolean(), "cli smart preview");
    bool previewHasPdf = false;
    foreach (JsonElement p in preview.doc.RootElement.GetProperty("data")
                 .GetProperty("paths").EnumerateArray())
        if (p.GetString() == pdfNew) previewHasPdf = true;
    Check(previewHasPdf, "cli smart preview lists matching pdf");

    var search = RunCli("search", "report");
    Check(search.doc.RootElement.GetProperty("data")
        .GetProperty("count").GetInt32() >= 1, "cli search finds fence item");

    // Snapshot save / mutate / restore.
    var snapSave = RunCli("snapshot", "save", "before-cleanup");
    Check(snapSave.doc.RootElement.GetProperty("ok").GetBoolean(), "cli snapshot save");
    var snapList = RunCli("snapshot", "list");
    Check(snapList.doc.RootElement.GetProperty("data")
        .GetProperty("count").GetInt32() == 1, "cli snapshot list");
    RunCli("settings", "set", "theme", "dark");
    var snapRestore = RunCli("snapshot", "restore", "before-cleanup");
    Check(snapRestore.doc.RootElement.GetProperty("ok").GetBoolean(), "cli snapshot restore");
    var themeAfter = RunCli("settings", "get", "theme");
    CheckEqual("system", themeAfter.doc.RootElement.GetProperty("data")
        .GetProperty("value").GetString(), "snapshot restore reverts theme");
    var snapDelete = RunCli("snapshot", "delete", "before-cleanup");
    Check(snapDelete.doc.RootElement.GetProperty("ok").GetBoolean(), "cli snapshot delete");
    var snapMissing = RunCli("snapshot", "restore", "nope");
    Check(!snapMissing.doc.RootElement.GetProperty("ok").GetBoolean(),
        "cli snapshot restore missing fails cleanly");

    // Export / mutate / import.
    string exportPath = Path.Combine(root, "exported.json");
    var export = RunCli("config", "export", exportPath);
    Check(export.doc.RootElement.GetProperty("ok").GetBoolean() && File.Exists(exportPath),
        "cli config export");
    RunCli("settings", "set", "theme", "dark");
    var import = RunCli("config", "import", exportPath);
    Check(import.doc.RootElement.GetProperty("ok").GetBoolean(), "cli config import");
    var themeImported = RunCli("settings", "get", "theme");
    CheckEqual("system", themeImported.doc.RootElement.GetProperty("data")
        .GetProperty("value").GetString(), "config import restores exported theme");

    string badImport = Path.Combine(root, "bad.json");
    File.WriteAllText(badImport, "{broken");
    var importBad = RunCli("config", "import", badImport);
    Check(!importBad.doc.RootElement.GetProperty("ok").GetBoolean(),
        "cli config import rejects invalid JSON");
    var themeStill = RunCli("settings", "get", "theme");
    CheckEqual("system", themeStill.doc.RootElement.GetProperty("data")
        .GetProperty("value").GetString(), "failed import leaves config unchanged");

    // Pretty printing still parses.
    StringWriter prettyOut = new StringWriter();
    int prettyCode = CliRunner.Run(
        new[] { "doctor", "--config", cliConfig, "--pretty" },
        prettyOut, new StringWriter());
    CheckEqual(0, prettyCode, "cli --pretty exit 0");
    Check(prettyOut.ToString().Contains("\n  "), "cli --pretty indents");
    using (JsonDocument parsed = JsonDocument.Parse(prettyOut.ToString()))
        Check(parsed.RootElement.GetProperty("ok").GetBoolean(), "cli --pretty valid JSON");

    // ---------- v0.2: calendar model ----------
    // Dec 2026: Dec 1 is a Tuesday, 31 days.
    var decWeeks = CalendarModel.BuildMonth(2026, 12, new DateTime(2026, 12, 24), DayOfWeek.Monday);
    CheckEqual(5, decWeeks.Count, "calendar Dec 2026 has 5 weeks (Mon start)");
    CheckEqual(new DateTime(2026, 11, 30), decWeeks[0][0].Date, "calendar pads with Nov 30");
    Check(!decWeeks[0][0].InMonth, "calendar pad day not in month");
    CheckEqual(new DateTime(2026, 12, 1), decWeeks[0][1].Date, "calendar Dec 1 on Tuesday");
    int todayCells = 0, inMonthCells = 0;
    foreach (var week in decWeeks)
    {
        CheckEqual(7, week.Count, "calendar week has 7 days");
        foreach (var day in week)
        {
            if (day.IsToday) { todayCells++; CheckEqual(24, day.Date.Day, "calendar today is the 24th"); }
            if (day.InMonth) inMonthCells++;
        }
    }
    CheckEqual(1, todayCells, "calendar exactly one today cell");
    CheckEqual(31, inMonthCells, "calendar Dec has 31 in-month cells");
    var febWeeks = CalendarModel.BuildMonth(2024, 2, new DateTime(2024, 2, 29), DayOfWeek.Sunday);
    int febDays = 0;
    foreach (var week in febWeeks) foreach (var day in week) if (day.InMonth) febDays++;
    CheckEqual(29, febDays, "calendar leap Feb has 29 days");
    int ny, nm;
    CalendarModel.AddMonths(2026, 12, 1, out ny, out nm);
    Check(ny == 2027 && nm == 1, "calendar AddMonths Dec+1 = Jan next year");
    CalendarModel.AddMonths(2026, 1, -1, out ny, out nm);
    Check(ny == 2025 && nm == 12, "calendar AddMonths Jan-1 = Dec prev year");
    CalendarModel.AddMonths(2026, 6, 14, out ny, out nm);
    Check(ny == 2027 && nm == 8, "calendar AddMonths +14 months");

    // ---------- v0.2: virtual-desktop filter ----------
    string deskA = Guid.NewGuid().ToString();
    string deskB = Guid.NewGuid().ToString();
    Check(DesktopFilter.IsVisibleOn(null, deskA), "desktop unassigned shows everywhere");
    Check(DesktopFilter.IsVisibleOn("all", deskA), "desktop 'all' shows everywhere");
    Check(DesktopFilter.IsVisibleOn("", deskB), "desktop empty shows everywhere");
    Check(DesktopFilter.IsVisibleOn(deskA, deskA), "desktop assigned shows on its desktop");
    Check(!DesktopFilter.IsVisibleOn(deskA, deskB), "desktop assigned hidden on other desktop");
    Check(DesktopFilter.IsVisibleOn(deskA, null), "desktop unknown current shows all (fallback)");
    Check(DesktopFilter.IsVisibleOn("{" + deskA.ToUpperInvariant() + "}", deskA),
        "desktop GUID braces/case normalized");
    CheckEqual(null, DesktopFilter.Normalize("clear"), "desktop clear normalizes to null");
    CheckEqual(deskA, DesktopFilter.Normalize(deskA), "desktop GUID roundtrips");

    // ---------- v0.2: search ranking ----------
    CheckEqual(0, SearchService.Score("budget", "C:\\x\\budget", "budget"), "rank exact name");
    CheckEqual(1, SearchService.Score("budget.pdf", "C:\\x\\budget.pdf", "budget"), "rank exact stem");
    CheckEqual(2, SearchService.Score("budget-2026.pdf", "C:\\x\\budget-2026.pdf", "budget"), "rank prefix");
    CheckEqual(3, SearchService.Score("my-budget.pdf", "C:\\x\\my-budget.pdf", "budget"), "rank word prefix");
    CheckEqual(4, SearchService.Score("rebudgeted.pdf", "C:\\x\\rebudgeted.pdf", "budget"), "rank substring");
    CheckEqual(5, SearchService.Score("report.pdf", "C:\\budget\\report.pdf", "budget"), "rank path only");
    CheckEqual(-1, SearchService.Score("report.pdf", "C:\\x\\report.pdf", "budget"), "rank no match");
    CheckEqual(1, SearchService.Score("Résumé.pdf", "C:\\x\\Résumé.pdf", "resume"), "rank accent-insensitive prefix");
    Check(SearchService.Score("budget.pdf", "p", "budget") <
          SearchService.Score("my-budget.pdf", "p", "budget"), "rank exact stem beats word prefix");

    // Calendar kind is valid and excluded from fence search.
    Check(FenceKinds.IsValid("calendar"), "calendar kind valid");
    CheckEqual("calendar", FenceKinds.Normalize("Calendar"), "calendar kind normalizes");

    // CLI: calendar tab, desktop assignment, new settings.
    var calTab = RunCli("tab", "add", "Programs", "--title", "Calendar", "--kind", "calendar");
    Check(calTab.doc.RootElement.GetProperty("ok").GetBoolean(), "cli tab add calendar");
    var setDesktop = RunCli("panel", "set", "Programs", "--desktop", deskA);
    Check(setDesktop.doc.RootElement.GetProperty("ok").GetBoolean(), "cli panel set --desktop");
    CheckEqual(deskA, setDesktop.doc.RootElement.GetProperty("data")
        .GetProperty("panel").GetProperty("desktop").GetString(), "cli desktop stored");
    var clearDesktop = RunCli("panel", "set", "Programs", "--desktop", "all");
    Check(clearDesktop.doc.RootElement.GetProperty("data").GetProperty("panel")
        .GetProperty("desktop").ValueKind == JsonValueKind.Null, "cli desktop all clears");
    var dbl = RunCli("settings", "set", "doubleClickDesktop", "false");
    Check(dbl.doc.RootElement.GetProperty("ok").GetBoolean(), "cli settings doubleClickDesktop");
    var eco = RunCli("settings", "set", "ecoMode", "true");
    Check(eco.doc.RootElement.GetProperty("ok").GetBoolean(), "cli settings ecoMode");

    // Snapshot name sanitization cannot escape the snapshots folder.
    CheckEqual("etc-passwd", SnapshotStore.SanitizeName("../../etc/passwd"),
        "snapshot name sanitized");
}
finally
{
    try { Directory.Delete(root, true); } catch { }
}

Console.WriteLine("----");
Console.WriteLine(passed + " passed, " + failed + " failed");
return failed == 0 ? 0 : 1;
