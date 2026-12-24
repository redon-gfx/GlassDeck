# glassdeck-cli reference

`glassdeck-cli` is the command-line companion to GlassDeck. It reads and
changes the same JSON config the app uses; a running GlassDeck window picks
changes up live. It is designed for scripts and AI agents: **every command
prints exactly one JSON object to stdout** and nothing else.

```json
{"ok":true,"data":{ ... }}
{"ok":false,"error":"what went wrong","hint":"what to try next"}
```

Add `--pretty` for indented JSON when reading output yourself.

## Global flags

These may appear anywhere in the argument list:

| Flag | Meaning |
|---|---|
| `--config <path>` | Use this config file instead of the default location |
| `--portable` | Use `config/config.json` beside the exe |
| `--pretty` | Pretty-print the JSON output |

Config location priority: `--config` / `GLASSDECK_CONFIG` environment
variable → `portable.txt` beside the exe (or `--portable`) →
`./config/config.json` beside the exe → `%APPDATA%\GlassDeck\config.json`
(on non-Windows: `~/.config/glassdeck/config.json`).

Every mutating command backs the config up first (`config.json.bak` beside
it) and reports what changed in `data`. Saves are atomic.

## Exit codes

| Code | Meaning |
|---|---|
| `0` | Success (`ok:true`) |
| `2` | Unknown command / usage error — run `describe` for the catalog |
| non-zero (other) | Command failed; see `error` and `hint` in the JSON |

## Commands

### `describe`
Prints the machine-readable catalog of commands plus a summary of the config
schema. **Agents: always start here** — it is the source of truth for what
this build supports. Running with no arguments, `help`, or `--help` prints
the same output.

```powershell
glassdeck-cli describe --pretty
```

### `doctor`
Health check: config path, whether it exists, panel/fence counts, whether an
Everything `es.exe` was found, and the GlassDeck version.

```powershell
glassdeck-cli doctor
# {"ok":true,"data":{"configPath":"...","configExists":true,"panels":4,"fences":5,"everything":"C:\\...\\es.exe","version":"..."}}
```

### `config`
```powershell
glassdeck-cli config path                 # resolved config file path
glassdeck-cli config get                  # whole config as JSON in data
glassdeck-cli config export <file>        # copy config to <file>
glassdeck-cli config import <file>        # validate, back up current, then replace
```

### `settings`
```powershell
glassdeck-cli settings get                # all settings
glassdeck-cli settings get theme          # one setting
glassdeck-cli settings set theme dark     # values are type-checked and validated
glassdeck-cli settings set opacity 0.6
glassdeck-cli settings set iconSize 48
glassdeck-cli settings set searchWholePc true
```

Setting keys (camelCase, as in the config file): `theme`
(`system|dark|light`), `language` (`en|fr|ar|es|de|pt|it|ja|zh`),
`opacity` (0–1), `iconSize`, `accent` (`#RRGGBB`), `peekHotkey`
(e.g. `Ctrl+Alt+Space`), `everythingPath`, `searchWholePc`,
`startWithWindows`, `hideDesktopIcons`, `lockLayout`, `showClockSeconds`,
`ecoMode`, `doubleClickDesktop`.

### `panel`
A *panel* is one glass window on the desktop; it holds one or more *tabs*
(fences). Panels and tabs can be addressed by id (GUID) or by title.

```powershell
glassdeck-cli panel list
glassdeck-cli panel create --title Projects
glassdeck-cli panel create --title Downloads --kind smart --x 40 --y 40 --width 420 --height 320
glassdeck-cli panel create --title "Project folder" --kind folder --folder "C:\Work\Project"
glassdeck-cli panel set Projects --opacity 0.5 --color "#7C5CFF" --x 80 --y 60 --width 520 --height 380
glassdeck-cli panel set Projects --rolled-up true
glassdeck-cli panel set Projects --desktop <virtual-desktop-GUID>  # pin to one desktop
glassdeck-cli panel set Projects --desktop all                     # show on every desktop
glassdeck-cli panel delete Projects
```

`--kind` is one of `files` (manual list), `folder` (live folder view),
`smart` (saved search), `notes`, `clock`, `calendar`. Deleting a panel removes it from
the layout only — files on disk are never touched.

### `tab`
```powershell
glassdeck-cli tab add Projects --title Ideas
glassdeck-cli tab add Projects --title Archive --kind folder --folder "C:\Work\Archive"
glassdeck-cli tab add Projects --title Calendar --kind calendar
glassdeck-cli tab delete Projects Ideas
```

### `item`
Add or remove a file reference in a `files` fence. This never moves,
copies, or deletes the file itself.

```powershell
glassdeck-cli item add Projects "C:\Work\spec.pdf"
glassdeck-cli item add Projects "C:\Work\logo.png" --tab Ideas
glassdeck-cli item remove Projects "C:\Work\spec.pdf"
```

### `smart`
Create a smart fence (a saved search) and preview what it currently matches.

```powershell
glassdeck-cli smart create --title "Recent PDFs" `
  --root "$env:USERPROFILE\Downloads" --ext pdf --modified-within-days 30

glassdeck-cli smart create --title "Design files" `
  --root "C:\Work" --root "D:\Assets" --ext psd,ai --max-results 100

glassdeck-cli smart preview "Recent PDFs"   # evaluated file paths, no changes made
```

Options: `--title` (required), `--root <path>` (repeatable, at least one),
`--ext pdf,docx`, `--name-contains <text>`, `--wildcard <pattern>`
(e.g. `*.pdf`), `--kind <kind>` (`file|folder|shortcut|image|document|
audio|video|archive|program`), `--modified-within-days N`,
`--min-size-mb N`, `--max-size-mb N`, `--max-results N`.

Smart fences are live: the app watches the root folders and refreshes as
files appear or change. Matching files stay exactly where they are.

### `search`
```powershell
glassdeck-cli search invoice                 # search inside all fences
glassdeck-cli search invoice --whole-pc      # also search the whole PC
glassdeck-cli search report --limit 10
```

Fence hits include the file path, name, fence title, and panel id. Whole-PC
search uses Everything (`es.exe`) when available — set its path with
`settings set everythingPath ...` if it is not auto-detected — and otherwise
falls back to a bounded search of the usual user folders.

### `snapshot`
Snapshots capture the full config (layout, tabs, rules, settings) under a
name, stored in a `snapshots` folder beside the config file.

```powershell
glassdeck-cli snapshot save before-cleanup
glassdeck-cli snapshot list
glassdeck-cli snapshot restore before-cleanup
glassdeck-cli snapshot delete before-cleanup
```

## Recommended agent workflow

1. **Discover** — `glassdeck-cli describe`, then `glassdeck-cli doctor`.
2. **Read** — `config get` / `panel list` / `settings get` so you change the
   user's real setup, not an assumed one.
3. **Back up** — `config export <file>` and `snapshot save <name>` before
   the first mutation.
4. **Mutate** — prefer small, verifiable steps (`smart create`, `settings
   set`, `panel create`); check `ok` and the reported change each time.
5. **Verify** — `smart preview <title>` for new smart fences,
   `search <term>` to confirm files are findable, `panel list` for layout.
6. **Report** — tell the user what changed and how to undo it
   (`snapshot restore <name>`).

See [AGENT.md](AGENT.md) for the safety rules around configuring someone
else's desktop.
