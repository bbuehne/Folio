# 0906. Git status and changes since the last commit on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-29
- **Task:** folio-kgc.47

## Context

- Folio reads a repository's files itself (ADR 0873). That code is shared and its tests run on every system, but the Mac app did not switch it on: no mark, no word in the bottom line, no menu item, no setting.
- `/usr/bin/git` on a Mac without the developer tools only offers to install them. Folio's own reader starts no program, so it does not matter whether git is there.

## Decision

- **The Mac app attaches the shared Git status** after the change monitor and before the session comes back. The rules of ADR 0873 hold unchanged: nothing is run, written or fetched.
- **Sidebar:** the letter of ADR 0873 follows the name, bold and in the colour of the text. A name that does not fit gets shorter in the middle, so the mark is always seen. The row's tooltip and its name
  for VoiceOver say it in words.
- **Bottom line:** the words are the last part, after how the file is watched ("Git: modified"). The Mac's line is one text, so its tooltip is the whole sentence about Git.
- **Changes > Show Changes Since Last Commit,** without a shortcut, as on Windows. It is also in the command palette and on the Keyboard page.
- **Settings > Files > Show Git status** is on by default. Off, the marks and the words go at once.

## Consequences

- The bottom line is longer. How it looks in a narrow window was not tried.
- What ADR 0873 does not show, it does not show here either: a repository on a network drive, or in a format Folio does not know.

## Tested

- **By hand on macOS 27.2.1,** in a copy with its own data folder and a throwaway repository: modified, staged, untracked, ignored, conflict, a folder with changes, a name too long for the sidebar, light and
  dark. After staging, changing and committing with git outside Folio, the marks and the words were right within three seconds. The comparison opened with both changes; after the commit the line said that there are none.
  Turned off in Settings, all marks went. The files in `.git` were the same before and after.
- **Folio's own repository, opened as a linked worktree:** "no changes", no process started, the index untouched, no processor time once it was read.
- **Not tried:** VoiceOver, the tooltips with a real mouse, taking back a change from this comparison on the Mac, a submodule, a repository on a network drive, a narrow window.
- **Automated:** the shared tests of ADR 0873, `MacGitRulesTests` (the order at the start), `MacUserGuideTests` (every mark is explained), `MacSettingsTests` (the setting and its words).

## Platforms

- **Logic:** shared and unchanged. The catalogue of the settings gets the Mac's words for one row.
- **Platform services:** none new.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** has no repositories (ADR 0873).
- **Linux (later):** the same three places in its shell.

## Alternatives considered

- **Colours instead of letters:** a colour alone does not say what it means, and is lost to people who cannot tell it apart.
- **The mark at the right edge of the sidebar:** easier to scan in a wide sidebar, but far from a short name.
