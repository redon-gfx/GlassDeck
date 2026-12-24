# Changelog

All notable changes to GlassDeck are documented here, per release: what was added and what was fixed.

## v0.2.0 — 2026-12-24

### Added
- **App icon**: the GlassDeck icon now ships in the exe and the tray (no more default .NET icon).
- **Virtual-desktop fence sets**: a panel can be pinned to one Windows virtual desktop (right-click panel → "Show on this desktop only", or `glassdeck-cli panel set <panel> --desktop <GUID|all>`). Unassigned panels show on every desktop; if the current desktop cannot be detected, everything shows.
- **Double-click desktop** toggles fences show/hide (empty desktop only, not on icons; on by default, `settings set doubleClickDesktop false` to disable, also in Settings).
- **Calendar fence**: real month grid with today highlighted, previous/next month and a Today button, localized weekday names (`tab add --kind calendar`).
- **Peek search ranking**: exact and prefix matches first, then word-prefix, substring and path matches; the matched text is highlighted in results. Arrow keys + Enter already worked and still do.
- Settings checkboxes for Eco mode and double-click desktop; new strings in all 9 languages.

### Fixed
- `glassdeck-cli settings set ecoMode ...` now works (the key was missing from the CLI settings list).
- Whole-PC folder search results are relevance-ranked instead of plain alphabetical.

## v0.1.2 — 2026-12-24

### Added
- GC conserve-memory mode to keep idle RAM low.
- CI resource report (RAM / CPU / exe size) in the step summary.

### Fixed
- Nothing functional; measured idle usage on the Windows runner: CPU 0s per 10s idle, private RAM ~134 MB, exe 68.4 MB.

## v0.1.1 — 2026-12-23

### Added
- **Eco mode** (on by default, `glassdeck-cli settings set ecoMode false` to disable): when another app is in front, GlassDeck pauses the Acrylic glass backdrop, clock timers and folder watchers, lowers its process priority and trims RAM. Back on the desktop, glass and timers return instantly.
- Icon cache cap (256 entries) so memory cannot grow without bound.
- Clock now ticks once per second instead of twice.

### Fixed
- Background resource use: glass/clock/watchers no longer run while another app covers the desktop.

## v0.1.0 — 2026-12-23

### Added
- First release: translucent glass panels (Acrylic on Windows 11 22H2+, fallback on Windows 10) grouping desktop files without moving them.
- Project tabs per panel; folder, smart (rule-based), notes/to-do and clock fences.
- Peek (`Ctrl+Alt+Space`): panels above any app with search; whole-PC search via Everything `es.exe` when available.
- Agent/script CLI (`glassdeck-cli`) with JSON output: panels, tabs, items, smart rules, search, settings, snapshots, config export/import.
- First-run desktop classification (Programs / Folders / Documents / Media + Downloads smart fence).
- 9 languages including Arabic with RTL layout.
- Portable self-contained ZIP, tray icon, settings window, live config reload.
- README with animated demo GIF and screenshot; demo icons by Icons8.

### Fixed
- Initial release, no fixes yet.
