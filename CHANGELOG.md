# Changelog

## v0.1.2 — 2026-12-24

- Lower idle RAM: GC conserve-memory mode. Measured v0.1.1 on Windows runner: CPU 0s per 10s idle, private RAM 134 MB.

## v0.1.1 — 2026-12-23

- **Eco mode** (on by default): when another app is in front, GlassDeck pauses the Acrylic glass backdrop and clock timers and trims its RAM; glass returns instantly back on the desktop. Toggle with `glassdeck-cli settings set ecoMode false`.
- Eco mode also pauses folder watchers, lowers process priority in background, caps the icon cache, and ticks the clock once per second.
- CI now reports idle RAM/CPU usage on Windows.

## v0.1.0 — 2026-12-23

- First release: glass panels, project tabs, smart/folder/notes/clock fences, Peek search, agent CLI, snapshots, 9 languages, portable ZIP.
