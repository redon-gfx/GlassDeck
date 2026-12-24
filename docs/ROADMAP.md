# GlassDeck roadmap (from PecoFence audit, 2026-12-24)

Core already present: glass panels, tabs, smart fences, Peek ranked search, CLI, virtual desktops, double-click hide, notes/clock/calendar, Arabic RTL, no telemetry/network.

## v0.2.1 — small wins
- Corner radius setting + title-less/dock mode
- Hover opacity + hover-expand rolled fence
- Hide-when-empty + fit-to-content/auto-height
- Settings search (Ctrl+F)
- Daily config backup

## v0.3 — big value (in Rust)
- Undo Ctrl+Z (layout ops)
- Snapping + alignment guides
- Multi-select + copy/paste + Explorer shell context menu
- Marquee create/select fences
- Tab drag-out / drag-to-merge
- Weather / PC-status fences (no plugin store)
- Dialog Jump (niche)
- Installer + code signing (SignPath) to remove SmartScreen

## Not planned
- Plugin store, free-placement desktop icons

## v0.3 — Rust rewrite (user direction 2026-12-24)
Rewrite in Rust so the app is light (target PecoFence-class RAM, single-digit MB at rest vs ~134 MB WPF). Keep feature parity: glass panels, tabs, smart fences, Peek search, CLI/JSON, virtual desktops, double-click hide, notes/clock/calendar, Eco behavior, 9 languages incl. Arabic RTL, portable config/snapshots. Plan migration: keep config JSON compatible so users keep layouts.
