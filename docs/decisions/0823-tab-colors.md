# 0823. Tab colors: rules by path, the Tab Color dialog, two swatch sets, automatic repository colors

- **Status:** Accepted (revisit)
- **Date:** 2026-12-13
- **Task:** folio-7s4
- **Builds on:** [ADR 0114](0114-no-activate-mode-for-automation-and-tests.md) (no-activate mode; windows shown without the keyboard),
  [ADR 0540](0540-quick-open-fuzzy-scoring.md) (modeless owned windows), [ADR 0734](0734-content-zoom-for-every-view-and-interface-size.md) (dialog scaling)

## Context

Owner request (2026-12-13): "Make it so that I can change the color of a tab with the option of having all tabs from that same
directory or project show the same color." A first build (context-menu submenu, per-tab session colors, folder and project
rules) was replaced the same day by the owner's design:

> "by default it sets by the git repository. However, I want to be able to click a folder in the path and designate it the filter
> that would override the repo filter. I also want the ability to click just the file in the path so that only the file selects for
> that color. [...] setting colors on children do not replace the filter, but simply override it."

Then, on the palette: "No color picker, but maybe a 2nd set of colors that can be toggled with alt or something. Keep real estate
simple, but provide options." And: "Maybe have a setting that creates tab colors automatically for repos, but the colors for the
repo aren't persistent through restarts?"

## Decision

### Model (Core, `Folio.Core.TabColors`)

- A rule is `(path, color)`; the path is a folder (every file inside it, any depth) or one file. Paths are normalized
  (`RecentPath.TryNormalize`) and compared without regard to case. One rule per path; rules on every level coexist.
- A tab's color is the rule with the deepest path that contains its file (`TabColorRules.Resolve`): a rule on the file itself beats
  every folder; a deeper folder beats a shallower one (the repository root, or a folder above it). Setting or removing a rule on a
  child never touches a parent's rule.
- Untitled tabs have no path: they keep a color of their own (`DocumentTabViewModel.OwnColor`), saved with the session (the session's
  optional per-tab `color` field; schema stays 1, the field is additive and bounded to 32 characters). When an untitled tab is first
  saved, its color becomes a rule on the new file. A file tab has no own color (`OwnColor` throws for a color; a session entry with a
  color on a file tab is ignored).
- Persistence: `TabColorStore`, `%LOCALAPPDATA%\Folio\State\tab-colors.json` (`AppPaths.TabColorsFile`), never in the user's
  folders. `{ "schemaVersion": 1, "rules": [ { "path": "...", "color": "blue" } ] }`. Atomic writes (temp then replace), coalesced
  background writes, a corrupt file loads as no rules and is backed up as `.corrupt` on the next change, a newer schema is read
  best-effort, bad entries are skipped with a diagnostic. The color is stored as a string id so a later build can store `#RRGGBB`
  beside the palette ids; this build reads palette ids only.
- When Folio itself renames or moves a file or folder (the tree's Rename, `AppViewModel.FollowMove`), the rules on it and inside it
  move along (`TabColorStore.MoveRules`), so a renamed file keeps its color. Changes made outside Folio are not followed: a rule on a
  path that no longer exists stays in the file, harmless.
- Repository root: `ProjectRoot.Find` walks up from the file's folder to the drive root and takes the nearest folder holding `.git`
  (a folder, or a file for worktrees and submodules). File system errors count as "no marker". It is one small replaceable function.

### Dialog (the only editing UI)

- Entry points: the tab's context menu "Tab _Color..." (for the right-clicked tab) and the Command Palette "Tab Color..."
  (`tab.color`, active tab, no default shortcut). Modeless, owned by the most recent window, shown through `ShellActivation`
  like Quick Open, so automation and the no-activate mode never take the keyboard.
- A breadcrumb of the file's path, one radio button per level (root, folders, file name last). Default level: the git repository
  root, or the file's folder when there is none. Levels above it sit behind a "..." button; clicking it, or Left from the first
  shown level, shows them, so a folder holding several repositories can be chosen. If a level above already has a rule, the
  dialog opens expanded so the inheritance is visible.
- Each level with a rule shows a colored mark under its name; the selected level shows the picked color. Apply sets or replaces the
  rule at the selected level only; None at a level removes that level's rule. A live summary line says what Apply does and what the
  tab will show ("Red for every file in Folio. This tab will be Indigo, from this file's own color, which is closer to the file.").
- Keyboard: Tab moves between the breadcrumb, the swatches, the set toggle and the buttons; Left and Right move along the levels or
  the swatches; Enter applies and closes; Escape closes. UI Automation names state the level, its kind, its place and its color
  ("Folder Folio, level 4 of 6, repository root, color Teal, selected, will be Teal"); swatches are named with their set
  ("Indigo, color set 2"); the summary is a polite live region. Picking works through `SelectionItem.Select` as well as the mouse
  (the view listens to `Checked`, not `Click`).
- The dialog's own buttons have no access keys (Enter and Escape cover them), so Alt is free for the set peek below.
  Considered: keeping `_Apply`; Alt+A while peeking would then apply, which is harmless but surprising, so no access keys.

### Palette: two swatch sets, no free picker

- Set 1: Red, Orange, Yellow, Green, Teal, Blue, Purple, Pink. Set 2: Brown, Olive, Lime, Cyan, Indigo, Magenta, Slate, Coral.
  Each has a light and a dark stripe value; ids are the lowercase names.
- The sets share the same row. Holding Alt shows set 2 while it is held (`BeginPeek`/`EndPeek`; the window marks Alt handled so it
  does not open the system menu); the "1 | 2" button switches for mouse and keyboard users. The dialog opens on the set that holds
  the color the tab shows. None is in both sets.
- Contrast: every stripe is held to 4:1 (WCAG 2.x relative luminance; WCAG 1.4.11 asks 3:1) against the real Fluent backgrounds a tab
  sits on, read from `PresentationFramework.Fluent` in a test: light window `#FAFAFA`, selected tab `#F3F3F3`, hover `#F1F1F1`; dark
  window and selected tab `#202020`, hover `#2D2D2D`. Measured (light: window / selected / hover; dark: window / hover):

  | Color | Light | Dark |
  |---|---|---|
  | Red `#C42B1C` / `#FF8A80` | 5.42 / 5.10 / 5.01 | 7.14 / 6.03 |
  | Orange `#B84800` / `#FFA45C` | 5.07 / 4.77 / 4.69 | 8.31 / 7.03 |
  | Yellow `#8A6A00` / `#F2D33D` | 4.86 / 4.57 / 4.49 | 10.99 / 9.29 |
  | Green `#107C10` / `#6CCB5F` | 5.14 / 4.84 / 4.75 | 8.03 / 6.78 |
  | Teal `#007A7A` / `#4CC9C0` | 4.95 / 4.66 / 4.57 | 8.09 / 6.84 |
  | Blue `#0063B1` / `#6CB8FF` | 5.88 / 5.53 / 5.44 | 7.71 / 6.52 |
  | Purple `#7A4FB8` / `#C3A6FF` | 5.53 / 5.20 / 5.11 | 7.93 / 6.70 |
  | Pink `#B4126E` / `#FF8AC4` | 6.19 / 5.82 / 5.72 | 7.51 / 6.35 |
  | Brown `#8B4513` / `#D9A273` | 6.80 / 6.40 / 6.28 | 7.27 / 6.14 |
  | Olive `#6B6F00` / `#C8CF5A` | 5.16 / 4.85 / 4.77 | 9.72 / 8.22 |
  | Lime `#4A7A00` / `#A6E05A` | 4.94 / 4.64 / 4.56 | 10.42 / 8.81 |
  | Cyan `#00728E` / `#5CD6F0` | 5.30 / 4.98 / 4.90 | 9.57 / 8.09 |
  | Indigo `#4B4BC8` / `#A8A8FF` | 6.41 / 6.03 / 5.92 | 7.53 / 6.37 |
  | Magenta `#A0189D` / `#F28CF0` | 6.46 / 6.08 / 5.97 | 7.59 / 6.42 |
  | Slate `#56606C` / `#AEB8C4` | 6.12 / 5.76 / 5.66 | 8.11 / 6.86 |
  | Coral `#B0402C` / `#FF9E85` | 5.56 / 5.23 / 5.14 | 8.13 / 6.87 |

  (Set 2's figures were computed with the same formula against the same colors; the App.Wpf test checks all 16 against the real
  brushes.)
- High contrast: the tab stripe uses `SystemColors.HighlightBrush` (the person's colors win), so color names carry the meaning: the
  tab's tooltip and UI Automation item status say "Color: Teal, from folder C:\...". The dialog's swatches keep their real colors in
  high contrast (they are what is being chosen) and are named.
- The stripe's light or dark value follows the luminance of the window's background, so each window (torn-off ones too) follows its
  theme live.
- A free custom-color picker is not built (owner, 2026-12-13). The stored color is a string, so one can be added without a schema
  change.

### Automatic repository colors (setting, per run, never saved)

- Setting `display.colorTabsByRepository`, Settings > Appearance > Tabs, "Color tabs by repository automatically", default off.
  Settings schema stays 1: the key is additive with a default, as earlier additions were; no migration step is needed.
- While on, each git repository that has open tabs gets a color the first time one of its tabs is resolved
  (`Folio.Core.TabColors.RepositoryColors`, one per app run, inside the app's `TabColorService`, so it is the same in every window).
  Order (`TabColorPalette.AutomaticOrder`): Blue, Green, Orange, Pink, Teal, Yellow, Purple, Red, then Lime, Magenta, Cyan, Brown,
  Indigo, Coral, Slate, Olive. Colors already given and colors open tabs show from saved rules or own colors are skipped; when every
  color is taken, the least used is reused (earliest in this order on a tie). A repository keeps its color for the rest of the run,
  also when its tabs close and reopen and when the setting is turned off and on again.
- Why this order (amended after the orchestrator's review, 2026-12-13): the first build gave colors in palette order, so the first
  two repositories got Red and Orange, which are hard to tell apart on a 3 px stripe (CIEDE2000 10.6 in light). The order is now
  greedy: start with Blue, then each next color is the one whose smallest CIEDE2000 difference to the colors already given in its
  set is largest, using the smaller of the light and dark values; set 2 is ordered the same way among itself, starting from the
  color farthest from Red; Slate was moved behind Coral so it does not follow Indigo (13.4 in dark). Neighbour differences
  (light / dark): Blue-Green 53.9 / 51.7, Green-Orange 54.8 / 45.7, Orange-Pink 35.5 / 38.0, Pink-Teal 50.9 / 53.3, Teal-Yellow
  36.1 / 38.2, Yellow-Purple 57.8 / 62.0, Purple-Red 39.4 / 32.5, Red-Lime 57.5 / 57.9, Lime-Magenta 79.1 / 78.2, Magenta-Cyan
  40.4 / 45.3, Cyan-Brown 42.4 / 40.5, Brown-Indigo 46.5 / 41.2, Indigo-Coral 41.5 / 36.6, Coral-Slate 31.8 / 29.0, Slate-Olive
  34.3 / 34.8. A Core test holds every neighbour pair to at least 25 in both themes. Known trade-off: Blue, the first color, is
  close to the default Windows accent used by the selected tab's top bar; the two sit on opposite edges of the tab, and the stripe
  is no thicker than the bar.
- Stripe thickness: 3 DIPs (3 solid pixels at 100 % scaling, asserted by an App.Wpf test rendering at 96 DPI; 4 to 5 at 150 %),
  the same as the selected tab's accent bar, so it reads on unselected tabs without outranking the selection.
- Never saved: nothing goes to the rule store or the session; the next start assigns afresh.
- Precedence: any saved rule (file, folder, the repository root, a folder above) beats the automatic color. Files outside every
  repository get none. Untitled tabs get none.
- Repository lookups for this run off the UI thread, one search per folder, cached for the run; a tab shows its automatic color
  when the search ends (the app re-resolves every tab on the UI thread). The dialog's own lookup waits at most 500 ms and then
  opens on the file's folder (slow or dead shares).
- The dialog shows an automatic color at the repository level with the word "automatic" beside it, and its UI Automation name says
  "(automatic, not saved)". The dialog preselects it there; Apply makes it a saved rule. The tab says "Color: Teal (automatic,
  repository Folio)".
- Turning the setting off removes the automatic colors at once.

## Consequences

- Layers: rules, precedence, repository roots, the store and the automatic assignment are Core (`TabColorRules`, `ProjectRoot`,
  `TabColorStore`, `RepositoryColors`); the dialog model, the service and the command are ViewModels; WPF draws the stripe
  (`TabColorBrushConverter`), the context menu item and the dialog.
- The session schema is unchanged in version; only untitled tabs write `color`.
- Not followed: renames and moves made outside Folio (the rule stays on the old path).

## Alternatives considered

- The first build's submenu with "Color All Tabs in This Folder / Project": replaced by the owner's breadcrumb design.
- Per-tab colors for file tabs saved in the session: dropped; a file's color is a rule on its path, so it survives closing the tab.
- A project root fallback to the window's workspace folder (when no repository): dropped with the submenu; the dialog starts on the
  file's folder instead and any level can be chosen.
- Alt as an access-key modifier in the dialog: see above; the set toggle covers people who do not use Alt.
- q33-style alternatives for the "project" (a marker file other than `.git`, the workspace folder): `ProjectRoot.Find` is one
  function to change if the owner decides differently.

## Addendum (2026-12-21, folio-yzu.2)

A rules file that cannot be read at start is read and merged before the first write, never replaced by fewer rules: see the addendum of
ADR 0060, which `TabColorStore` follows. Duplicate keys and other malformed content count as a corrupt file (ADR 0052 addendum).
