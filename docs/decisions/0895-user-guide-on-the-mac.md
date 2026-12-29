# 0895. A user guide of its own for Folio for Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28
- **Task:** folio-kgc.35

## Context

- `docs/USER_GUIDE.md` describes Folio for Windows: its keys, its pictures, and much that the Mac app does not have (Find in Files, review
  comments, Activity, the preview pane, updates).
- The Mac's Help menu therefore had no guide (ADR 0888).

## Decision

- **`docs/USER_GUIDE_MAC.md` is a guide of its own,** in the words of the Mac. It names only what the Mac app has. It has no pictures yet.
- **It is in the app** as `docs/USER_GUIDE.md`, the name `HelpDocuments` looks for, and opens as on Windows: a read-only copy in the cache
  folder, in a normal tab.
- **Help > User Guide** (Shift+Command+/, ADR 0871). It also works while the Settings window is in front: the document window comes forward.
- **A test keeps the guide true** (`MacUserGuideTests`): each menu item it names is a command of that name, each key is the one the command
  has on a Mac, the settings pages are the Mac's, the jumps go to a heading, and words for what only Windows has do not occur.
- **Getting Started is not offered on the Mac.** It is about Setup and Windows integration. (Changed: see the addendum.)
- When the guide cannot be shown, the message no longer names `Folio.exe` on a Mac. On Windows it is unchanged.

## Consequences

- A change to a menu item or a key of the Mac fails the test until the guide is changed. A new feature does not: the guide has to be
  extended by hand, and a change that both systems get has to go into both guides.
- The test compares names and keys. Whether a sentence is true, it cannot tell, and it does not check that a command is in the Mac's menus:
  that list is in the Mac project, which the portable tests do not build.
- Tested by hand on macOS with a test copy: the menu item, the guide in the rendered view, Page Down, opening it a second time (one tab, the
  place is kept), and opening it from the Settings window.
- **Not tested:** Shift+Command+/ as a real key (macOS uses the same keys for the search box of the Help menu, so one of the two may
  win), a jump from the contents with a real mouse, VoiceOver.

## Platforms

- **Logic:** `HelpDocuments` and `HelpViewer` unchanged; one message in `AppViewModel` depends on the platform.
- **Platform services:** none new.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** would need a guide of its own.
- **Data and protocol:** nothing new.
- **Web layer:** unchanged.
- **Linux (later):** a guide of its own in the same way.

## Alternatives considered

- **One guide with both systems' keys:** every sentence would name two keys, and much of it would be about features one reader does not have.
- **The Windows guide with the keys replaced while it is shown:** the keys would be right, the features still wrong.

## Addendum (2026-12-29, folio-kgc.49): Getting Started

- **`docs/GETTING_STARTED_MAC.md` is a page of its own,** for the same reason as the guide: the page for Windows names the keys and menus of
  Windows, Setup, the PATH and Windows integration. It follows that page section by section, with what the Mac has.
- It is in the app as `docs/GETTING_STARTED.md`, and **Help > Getting Started** opens it like the guide. `MacUserGuideTests` checks its menu
  items, keys and words too. The page for Windows is unchanged.
- **It does not open by itself.** On Windows it does after Setup, which the Mac does not have. Whether a first start on the Mac should show it
  belongs to the installer.
- Tried by hand: Help > Getting Started, with the Settings window open: the page opens in the document window, rendered and read-only.

## References

- ADR 0731 (help documents), 0871 (shortcuts on a Mac), 0888 (menus), 0891 (settings), 0893 (Keyboard Shortcuts)
