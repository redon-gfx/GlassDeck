# GlassDeck

**A tidy desktop, in glass panels.** GlassDeck is a free, open-source desktop
organizer for Windows 10 and 11. It groups your files into translucent panels
that live on the desktop, keeps them sorted with rules you define, and brings
everything within one keystroke when you need a file — then gets out of the way.

[![CI](https://github.com/redon-gfx/GlassDeck/actions/workflows/build.yml/badge.svg)](https://github.com/redon-gfx/GlassDeck/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Windows 10 / 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)

> GlassDeck is a young project. Expect rough edges, and please report them.
> Release binaries are not code-signed yet, so Windows SmartScreen may warn on
> first launch — choose **More info → Run anyway** if you trust the download,
> or build from source yourself.

![GlassDeck demo](docs/glassdeck-demo.gif)

![GlassDeck panels on a Windows desktop](docs/screenshot.png)

*GlassDeck panels on a Windows 11 desktop: Programs, Projects, Downloads and
Notes, in translucent glass.*

## Why GlassDeck

- **Glass panels, not clutter.** Each panel is a rounded, translucent window
  (real acrylic backdrop on Windows 11 22H2+, a soft translucent fallback on
  Windows 10) with its own title, color, and opacity. Drag it, resize it, roll
  it up to its title bar, or lock the whole layout once it feels right.
- **Tabs for projects.** One panel can hold several tabs — *Project A*,
  *Ideas*, *Archive* — and you switch between them in a click instead of
  giving every group its own patch of screen.
- **Peek: your desktop over any app.** Press **Ctrl+Alt+Space** and every
  panel floats above the app you are in, with a search box ready. Type, hit
  **Enter** to open, or **Esc** to drop straight back into your work.
- **Smart panels that fill themselves.** Save a search as a panel: a folder
  (or several), plus rules for extension, name, kind, size, and age. New
  downloads show up on their own. Rules only decide what a panel *shows* —
  **your files are never moved, renamed, or deleted by a rule.**
- **Live folder panels.** Point a panel at a real folder and browse it in
  place, subfolders included, with live updates as files change.
- **Search everywhere.** Filter a single panel with **Ctrl+F**, search all
  panels from Peek, and optionally search the whole PC through the free
  [Everything](https://www.voidtools.com/) tool (`es.exe`) if you have it;
  without it, GlassDeck falls back to a bounded search of your user folders.
- **Little tools where you need them.** Notes panels with tickable to-dos
  (`[ ]` / `[x]` lines), a clean clock panel, and a calendar panel (month
  grid, today highlighted) sit next to your files.
- **Virtual-desktop sets.** Pin a panel to one Windows virtual desktop
  (right-click it) and it only appears there; unpinned panels show everywhere.
- **Double-click the desktop** to hide every fence, double-click again to
  bring them back.
- **Built for AI agents and scripts.** A bundled CLI, `glassdeck-cli`, reads
  and changes the whole setup as JSON, so an AI coding agent (or a PowerShell
  script) can organize your desktop for you — safely, with backups and
  snapshots before every change.
- **Light and portable.** Native .NET 8, no third-party packages, no
  installer required. The portable ZIP keeps its config beside the exe.
- **Nine languages.** English, Français, العربية (with right-to-left layout),
  Español, Deutsch, Português, Italiano, 日本語, and 简体中文.
- **Private by design.** No telemetry, no accounts, no network calls. The
  only thing that ever leaves your machine is… nothing.

## Install

### Portable ZIP (recommended)

1. Download `GlassDeck-portable.zip` from the
   [Releases](../../releases) page.
2. Extract the **whole** ZIP into a folder you like (for example
   `C:\Tools\GlassDeck`).
3. Run `GlassDeck.exe`. The `portable.txt` file in the folder tells
   GlassDeck to keep its config in a `config` folder right beside the exe,
   so you can carry the whole setup on a USB stick.

Requirements: Windows 10 (1809+) or Windows 11. The portable build is
self-contained, so you do **not** need to install .NET separately.

### Build from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
on Windows.

```powershell
git clone https://github.com/redon-gfx/GlassDeck.git
cd glassdeck
.\build.ps1            # builds, runs tests, publishes dist\GlassDeck-portable + ZIP
```

Or open `GlassDeck.sln` in Visual Studio 2022 and press F5.

## Quick start

On first launch GlassDeck looks at your Desktop (user + public) and sorts
what it finds into **Programs**, **Folders**, **Documents**, and **Media**
panels, plus a **Downloads (last 7 days)** smart panel. Nothing is moved —
the panels simply show your existing files grouped. From there:

- **Drag files** onto a panel to add them (this adds a reference only).
- **Double-click** an item to open it; right-click for *Open file location*
  or *Remove from panel* (removing never deletes the file).
- **Right-click a panel title** to add a tab, create a smart/folder/notes/
  clock/calendar panel, rename, recolor, change opacity, switch icon/list
  view, pin the panel to this virtual desktop, lock the layout, or open
  Settings.
- **Double-click empty desktop** to hide/show all fences.
- **Double-click a title bar** to roll the panel up or down.
- Use the **tray icon** for Peek, a new panel, settings, hide/show, a quick
  snapshot, or exit.

### Shortcuts

| Keys | Action |
|---|---|
| `Ctrl+Alt+Space` | Peek: panels above the current app + search (configurable) |
| `Esc` (in Peek) | Return to the app you were using |
| `Enter` (in Peek search) | Open the highlighted result |
| `Ctrl+F` (panel focused) | Filter items in the current panel as you type |
| `Enter` (item selected) | Open the item |
| `Delete` (item selected) | Remove the reference from the panel (file untouched) |
| Double-click title bar | Roll panel up / down |
| Double-click empty desktop | Hide / show all fences |

## Smart panels and rules

A smart panel is a saved search. You pick one or more root folders and any
combination of conditions:

- **Extensions** — e.g. `pdf,docx`
- **Name contains** or a **wildcard** — e.g. `invoice`, `*.png`
- **Kind** — file, folder, shortcut, image, document, audio, video, archive,
  program
- **Size** — minimum and/or maximum
- **Age** — modified within the last *N* days
- **Recursive** scanning and a **max results** cap keep it fast

Example: roots = `Downloads`, modified within 7 days → a panel that always
shows this week's downloads. Another: roots = your project folder, extension
`psd`, recursive → every design file in the project, wherever it lives.
Panels refresh automatically when files change on disk.

Create one from a panel's right-click menu, or from the CLI (below).

## Command line & AI agents

`glassdeck-cli.exe` ships next to the app. Every command prints one JSON
object to stdout — `{"ok":true,"data":...}` on success,
`{"ok":false,"error":"...","hint":"..."}` on failure — so agents and scripts
never have to parse prose. Changes apply live: the running app watches its
config file and reloads.

A safe agent session looks like this:

```powershell
# 1. Learn the command catalog and config schema
glassdeck-cli describe

# 2. Check the current setup
glassdeck-cli doctor
glassdeck-cli panel list

# 3. Back up before changing anything
glassdeck-cli config export "$env:USERPROFILE\glassdeck-backup.json"
glassdeck-cli snapshot save before-cleanup

# 4. Make changes: a smart panel for recent PDFs in Downloads
glassdeck-cli smart create --title "Recent PDFs" `
  --root "$env:USERPROFILE\Downloads" --ext pdf --modified-within-days 30

# 5. Tweak appearance and verify
glassdeck-cli settings set theme dark
glassdeck-cli settings set opacity 0.6
glassdeck-cli search invoice --limit 10
glassdeck-cli smart preview "Recent PDFs"
```

Snapshots capture the full layout and settings so you can roll back anytime:

```powershell
glassdeck-cli snapshot list
glassdeck-cli snapshot restore before-cleanup
```

Full reference: [docs/CLI.md](docs/CLI.md). If you are an AI agent asked to
configure someone's desktop, read [docs/AGENT.md](docs/AGENT.md) first.

## Configuration

Everything lives in one human-readable JSON file:

- **Portable mode** (`portable.txt` beside the exe, or `--portable`):
  `config\config.json` next to the exe.
- **Installed mode:** `%APPDATA%\GlassDeck\config.json`.
- Override anytime with `--config <path>` or the `GLASSDECK_CONFIG`
  environment variable (both the app and the CLI accept these).

Saves are atomic and keep a `config.json.bak`; snapshots live in a
`snapshots` folder beside the config. Export/import from Settings or the CLI
to move a setup between PCs.

## Languages

English, Français, العربية, Español, Deutsch, Português, Italiano, 日本語,
简体中文. Switch in Settings; Arabic switches the UI to right-to-left.
Translations are plain JSON in [`locales/`](locales/) — adding or fixing one
is a one-file pull request.

## Privacy

GlassDeck makes **no network calls** and collects **no telemetry**. Your
config, snapshots, and notes stay on your disk. The optional whole-PC search
uses your local Everything installation; nothing is sent anywhere. Rules
never move files, and removing an item from a panel never deletes it.

## Changelog

See [CHANGELOG.md](CHANGELOG.md) for what each release added and fixed.

## Roadmap

- Drag tabs between panels; merge panels by dropping one on another
- Per-virtual-desktop panel sets
- More panel tools (calendar, system monitor, script output)
- Code-signed releases and a winget package
- Thumbnail previews for images and documents

## Contributing

Issues and pull requests are welcome. The codebase is deliberately small:
`GlassDeck.Core` (models, rules, search, CLI logic — cross-platform and
unit-tested), `GlassDeck.App` (WPF UI, all in code, no XAML), and
`GlassDeck.Cli` (a thin wrapper). No third-party NuGet packages, please —
keeping the dependency count at zero is a feature. Run `.\build.ps1` (or the
tests project) before submitting.

## License

[MIT](LICENSE) — free to use, modify, and share.

GlassDeck is an independent project, not affiliated with or endorsed by
Stardock. "Fences" is a trademark of Stardock Corporation.

Demo icons by [Icons8](https://icons8.com).
