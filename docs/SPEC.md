# GlassDeck — design spec

Free, open-source (MIT) Windows 10/11 desktop organizer inspired by the *concept* of
Stardock Fences / PecoFence. Original code only; do not copy any existing project's code or text.

Stack: C# / .NET 8. Core + CLI are plain `net8.0` (cross-platform testable).
App is `net8.0-windows` WPF, **all UI in code, no XAML files** (so it can be
compile-checked with csc against ref packs and keeps the project simple).
Avoid C# features newer than 10. No third-party NuGet packages anywhere.

## Layout
- `src/GlassDeck.Core/` — models, config store, rule engine, search, snapshots, CLI runner, localizer
- `src/GlassDeck.Cli/` — thin console exe `glassdeck-cli` calling Core's CliRunner
- `src/GlassDeck.App/` — WPF exe `GlassDeck` (WinExe), tray, fence windows, Peek, settings
- `tests/GlassDeck.Tests/` — console assert-based tests, no test framework packages
- `locales/*.json` — flat key→string maps, copied to output as `locales/`

## Config schema (JSON, camelCase, indented)
```json
{
  "version": 1,
  "settings": {
    "theme": "system|dark|light", "language": "en", "opacity": 0.72,
    "iconSize": 40, "accent": "#7C5CFF", "peekHotkey": "Ctrl+Alt+Space",
    "everythingPath": "", "searchWholePc": false, "startWithWindows": false,
    "hideDesktopIcons": false, "lockLayout": false, "showClockSeconds": false
  },
  "panels": [{
    "id": "guid", "x": 40, "y": 40, "width": 420, "height": 320,
    "opacity": null, "color": null, "rolledUp": false, "activeTab": 0,
    "tabs": [{
      "id": "guid", "title": "Programs",
      "kind": "files|folder|smart|notes|clock|calendar",
      "items": ["C:\\path\\file.lnk"], "folderPath": "",
      "roots": ["C:\\Users\\me\\Downloads"],
      "rule": { "extensions": ["pdf"], "nameContains": "", "wildcard": "",
                "kinds": ["file|folder|shortcut|image|document|audio|video|archive|program"],
                "minSizeBytes": null, "maxSizeBytes": null,
                "modifiedWithinDays": null, "recursive": true, "maxResults": 200 },
      "noteText": "", "view": "icons|list"
    }]
  }]
}
```
Rules never move files; they only decide what a fence shows.

## Config location
Priority: `--config <path>` / env `GLASSDECK_CONFIG` → `portable.txt` beside exe
(or `--portable`) → `./config/config.json` beside exe → else
`%APPDATA%\GlassDeck\config.json` (on non-Windows: `~/.config/glassdeck/config.json`).
Snapshots live in `<configDir>/snapshots/<name>.json`. Saves are atomic
(write temp + replace) and keep `config.json.bak`.

## Core public API (namespace GlassDeck.Core)
Models: `AppConfig, AppSettings, Panel, Fence, SmartRule` with the fields above,
plus `FenceKinds` string constants. All properties get/set, parameterless ctor,
sane defaults, `Id` auto-guid.
- `ConfigStore`: `static string ResolvePath(string explicitPath, bool portable)`,
  `static AppConfig Load(string path)` (creates default if missing/corrupt→backup+default),
  `static void Save(string path, AppConfig cfg)`, `static AppConfig CreateDefault()`
  (4 panels/tabs: Programs, Folders, Documents, Downloads-smart last 7 days;
  roots use Environment.SpecialFolder, items empty — app fills desktop items on first run).
- `RuleEngine`: `static bool Matches(string path, SmartRule rule, DateTime nowUtc)`,
  `static List<string> Evaluate(Fence fence)` (smart: roots+rule bounded scan;
  folder: folderPath listing; files: existing items), `static string KindOf(string path)`.
  Bounded: maxResults, skip hidden/system, tolerate access errors, sort folders first then name.
- `SearchService`: `static List<SearchHit> SearchFences(AppConfig cfg, string query, int limit)`
  (SearchHit: Path, Name, FenceTitle, PanelId), `static List<string> SearchEverything(string esPath, string query, int limit)`
  (runs `es.exe -n <limit> <query>`, empty on failure), `static List<string> SearchFolders(IEnumerable<string> roots, string query, int limit)`
  (bounded recursive name search), `static string FindEverything()` (PATH + common install dirs, "" if none).
- `SnapshotStore`: `Save(configPath, name)`, `List(configPath) -> List<string>`,
  `Restore(configPath, name)`, `Delete(configPath, name)`; sanitize names.
- `Localizer`: `static Localizer Load(string language)` reads `locales/<lang>.json`
  beside the exe then cwd, falls back to built-in English; `string T(string key)`;
  `static string[] AvailableLanguages`.
- `CliRunner`: `static int Run(string[] args, TextWriter stdout, TextWriter stderr)`.
  Always JSON to stdout: `{"ok":true,"data":...}` or `{"ok":false,"error":"...","hint":"..."}`.
  Global flags anywhere: `--config <path>`, `--portable`, `--pretty`.
  Commands:
  - `describe` → catalog of commands + config schema summary (for AI agents)
  - `doctor` → config path, exists, panel/fence counts, everything found, version
  - `config path|get|export <file>|import <file>` (import validates + backs up first)
  - `settings get [key]` / `settings set <key> <value>` (typed parsing, validates)
  - `panel list` / `panel create --title T [--x --y --width --height] [--kind files|folder|smart|notes|clock|calendar] [--folder P]`
    / `panel delete <idOrTitle>` / `panel set <idOrTitle> --opacity 0.5 --color #RRGGBB --x --y --width --height --rolled-up true`
  - `tab add <panelIdOrTitle> --title T [--kind ...] [--folder P]` / `tab delete <panel> <tabIdOrTitle>`
  - `item add <panel> <path> [--tab T]` / `item remove <panel> <path>`
  - `smart create --title T --root P [--root P2] [--ext pdf,docx] [--name-contains s] [--wildcard *.pdf]
     [--kind document] [--modified-within-days 7] [--min-size-mb N] [--max-size-mb N] [--max-results N]`
    / `smart preview <panelIdOrTitle>` → evaluated paths
  - `search <query> [--whole-pc] [--limit N]`
  - `snapshot save|list|restore|delete <name>`
  Mutations auto-backup config first and report what changed in `data`.
  Unknown command → ok:false with hint pointing at `describe`, exit code 2.
  `help`/`--help`/no args → describe output.

## App behaviour
- Single instance (named mutex; second launch signals Peek via named event / just exits).
- One borderless WPF window per Panel: rounded corners, translucent glass
  (DWM acrylic backdrop on Win11 22H2+ via DwmSetWindowAttribute 38=3 + frame extension;
  graceful fallback to semi-transparent brush on Win10), title bar with tabs,
  drag to move, resize grip, double-click title = roll up/down, context menu
  (new tab/fence/smart/notes/clock, rename, color, opacity, view, lock, delete, settings, exit).
- Items: icon+name grid (or list), extracted shell icons cached, double-click/Enter opens,
  right-click Open / Open location / Remove from fence, drag-drop files in (adds reference,
  never moves), Delete key removes reference only. Ctrl+F filters current fence.
- Folder/smart fences: FileSystemWatcher on roots → debounced refresh; subfolder
  double-click navigates in place with back button in header.
- Peek: global hotkey (default Ctrl+Alt+Space, RegisterHotKey) → panels topmost +
  centered search overlay; typing searches fences (+ whole PC via Everything if enabled,
  else bounded user-folder search); Enter opens, Esc restores previous foreground window.
- Tray icon (WinForms NotifyIcon via UseWindowsForms) menu: Peek, New fence, Settings,
  Hide/Show fences, Snapshot, Exit. Double-click desktop hide is out of scope.
- Settings window: theme, language, opacity slider, icon size, accent, hotkey text,
  search whole PC + Everything path, start with Windows (HKCU Run), hide desktop icons
  (registry HideIcons + shell refresh, restored on exit if we hid them), lock layout,
  export/import config, snapshots save/restore. All labels via Localizer.
- Notes fence: editable TextBox, `[ ]`/`[x]` lines rendered as to-dos in a list toggle
  above the editor? Keep simple: TextBox + click-to-toggle via button "Toggle done on line".
  Simpler: lines starting `[ ]`/`[x]` get a checkbox list; other lines plain; edit mode toggle.
  Implement the simple version well.
- Clock fence: large time + date, 1s timer only while visible, optional seconds.
- Config file watcher: external edits (CLI) reload live (hash check to ignore own saves).
- First run: scan user+public Desktop, classify into Programs/Folders/Documents/Media
  tabs by kind; Downloads smart fence (last 7 days). Never move desktop files.
- Positions clamped to virtual screen on load. Save on move/resize (debounced).
- App accepts `--portable`, `--config <path>`, `--peek` (show peek then stay resident).

## Locales
en, fr, ar, es, de, pt, it, ja, zh — same keys everywhere. Keys used by App/Settings/tray.
RTL: ar sets FlowDirection RightToLeft on windows.

## Packaging
GitHub Actions (windows-latest): build, run tests, publish self-contained single-file
win-x64 App + CLI into `dist/`, zip as portable artifact; on tag `v*` create release.
`build.ps1` does the same locally on Windows. MIT LICENSE. README with screenshots
placeholder section, feature list, CLI examples for agents, privacy note (no telemetry, no network).
