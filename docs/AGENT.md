# Configuring GlassDeck as an AI agent

You have `glassdeck-cli`: it can read and reshape a user's whole desktop
layout as JSON. That is a lot of power over someone's daily workspace. This
guide is how to use it well.

## The short version

**Read first. Back up. Change small things. Verify. Tell the user how to
undo it. Never move their files.**

## Step by step

1. **Discover the interface.**
   ```powershell
   glassdeck-cli describe
   ```
   The catalog and config schema in this output are the source of truth for
   the installed build — trust it over this document if they differ.

2. **Look at the current setup before proposing anything.**
   ```powershell
   glassdeck-cli doctor
   glassdeck-cli panel list
   glassdeck-cli settings get
   ```
   Note existing panel titles, the theme, language, and opacity. Build on
   what is there; do not flatten a setup the user already likes.

3. **Agree the plan in the user's words.** "PDFs from Downloads in their own
   panel, dark theme, more transparent" is a plan. If the request is vague
   ("tidy my desktop"), show a concrete proposal first — panel names, what
   goes where, which rules — and get a yes before mutating.

4. **Back up before the first change. Always.**
   ```powershell
   glassdeck-cli config export "$env:USERPROFILE\glassdeck-before.json"
   glassdeck-cli snapshot save before-agent-changes
   ```

5. **Prefer rules over lists.** A smart fence
   (`smart create --root ... --ext pdf --modified-within-days 30`) keeps
   itself up to date; a hand-built item list rots. Use `item add` only for
   genuinely curated sets.

6. **Verify every change.**
   ```powershell
   glassdeck-cli smart preview "Recent PDFs"   # does it match what you promised?
   glassdeck-cli search invoice --limit 10     # can the user find things now?
   glassdeck-cli panel list                    # layout as expected?
   ```
   Check `ok:true` on every mutation and read the reported change. If a
   command fails, read `error`/`hint` and adapt — do not retry blindly.

7. **Report and hand over the undo.** Summarize what you created/changed in
   plain language, and name the exact rollback:
   `glassdeck-cli snapshot restore before-agent-changes`.

## Hard rules

- **Never move, rename, or delete the user's files** to make a layout work.
  GlassDeck rules and item references only control what panels *show*; that
  is the point. If organizing would require moving files, ask first — and
  prefer not to.
- **Do not delete panels or tabs the user made** without explicit
  confirmation naming them. Creating is cheap; destroying their arrangement
  is not.
- **One snapshot per session minimum**, taken *before* mutations, with a
  name the user will recognize.
- **Respect their settings.** Do not change language, hotkey, startup, or
  desktop-icon visibility unless asked. Appearance changes (theme, opacity,
  accent) only as requested.
- **Keep panels on-screen and sensibly sized.** Reuse existing positions
  where possible; avoid stacking new panels exactly on top of old ones.
- **No network, no telemetry.** GlassDeck has neither; do not add any via
  scripts. Whole-PC search, if enabled, uses the local Everything index.
- **If the config looks hand-edited or unusual, stop and ask** rather than
  "fixing" it. `config import` validates and backs up, but a valid file can
  still be someone's deliberate setup.

## Example session

User: *"Put my desktop PDFs in a Docs panel, keep new PDFs there, dark mode,
more transparent."*

```powershell
glassdeck-cli describe
glassdeck-cli doctor
glassdeck-cli panel list
glassdeck-cli config export "$env:USERPROFILE\glassdeck-before.json"
glassdeck-cli snapshot save before-docs-panel
glassdeck-cli smart create --title Docs --root "$env:USERPROFILE\Desktop" --ext pdf
glassdeck-cli settings set theme dark
glassdeck-cli settings set opacity 0.55
glassdeck-cli smart preview Docs
```

Then tell the user: the Docs panel shows desktop PDFs and will pick up new
ones automatically, nothing was moved, and
`glassdeck-cli snapshot restore before-docs-panel` undoes the whole session.
