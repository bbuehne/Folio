# 0866. The user can change the shortcut of a command

- **Status:** Accepted (revisit)
- **Date:** 2026-12-22

## Context

Owner decision q21 asked for an editable shortcuts page as its own task (folio-cb6); folio-lxc asked for overrides in the settings
file. ADR 0025 and 0064 planned both, but everything read `FolioCommand.DefaultGesture`: menus, tooltips, WPF key bindings, the keys
of the HTML and PDF views, the palette, and the table a page got once in `bridge.hello`. The host also accepts `command.invoke`
only for commands in that table, which was fixed for the life of the process.

## Decision

**One table in effect.** `ShortcutResolver` (pure) turns the defaults and the overrides into one gesture per command and a list of
problems. `CommandRegistry.ApplyShortcuts` stores the result in `FolioCommand.Shortcut` and raises `ShortcutsChanged` once. Everything
reads `Shortcut`; `DefaultGesture` only says what Folio ships.

**Stored as differences.** `keyboard.shortcuts` in `settings.json` is an object: command id to gesture, or `"none"` for a removed
shortcut. A command at its default has no entry, so a later change of a default reaches everyone who did not touch it. Entries for
unknown commands, and values that are not text, stay in the file and do nothing.

**A bad file is resolved, not refused.** An entry that cannot be used leaves the command at its default. If two entries name one
gesture, the command whose id sorts first gets it and the other has none. An entry wins over another command's default. Each case is
listed on the page and logged with the command id only, because the value is the user's text.

**Conflicts are asked about.** A key that belongs to another command names that command; "Move it here" gives the key to the new
command and stores `"none"` for the old one, "Cancel" changes nothing. Reset asks the same way when the default is in use elsewhere.

**Refused keys** (`ShortcutPolicy`), each with a reason:

- without Ctrl or Alt: everything except function keys;
- Escape, combinations with the Windows key, and those Windows owns (Alt+F4, Alt+Tab, Alt+Space, Ctrl+Alt+Delete, F10, Shift+F10);
- Ctrl (also with Shift) with an arrow, Home, End, Backspace, Delete or Insert, which every text box uses;
- the fixed keys of the registry (`ScopedGesture`: the Edit menu, F2 and Delete in the tree, F8) and of the pages and panels (Alt+Shift+O, Alt+Enter,
  Alt+Shift+Enter, Ctrl+Enter).

**Allowed after a warning:** keys that Monaco or the Markdown helpers use (Ctrl+B, Ctrl+I, Ctrl+K, Alt+Up and others), the menu letters
(Alt+F and others), F5 and Ctrl+R, and Ctrl+Alt with a key that types a character on the current keyboard layout (AltGr; the shell asks
Windows).

**Fixed keys are listed read-only** with the place they work in. They are handled by the control that has the focus (a text box, the
tree, the editor), not by the key bindings, so changing them needs a different mechanism in each place.

**Open pages** get the new event `shortcuts.changed` with the whole table; `bridge.hello` stays as it was. An entry with an empty
command id says "this key is the editor's now": the page has zoom keys of its own, which must go quiet when their command moves.
`PageMayInvoke` reads the table in effect, so a command that lost its shortcut is refused at once and a new one is accepted. Origin
rules are unchanged.

- *A page sends the old key just after a change:* refused if the command has no shortcut any more; run if it only moved, which is what
  the user pressed.
- *A page loads during a change:* the session remembers the table it last gave the page and sends the current one before `doc.open` if
  it differs. In the page a table that arrived as an event is never replaced by the older one of `hello`.
- *The spare page* prepared for the next tab is thrown away and made again.

**The page** (Settings > Keyboard) lists all commands with search by name or key, and Change, Remove, Reset and Reset all (asks first).
While it records, the window hands every key to the page before anything else sees it; Escape cancels. Text for screen readers goes
through `LiveAnnounce` (ADR 0860). The button on "Updates and about" that opens the palette stays: it is the quick read-only list.

**`settings.json` is written with relaxed escaping.** The default JSON encoder wrote `Ctrl\u002BS`. Now `+`, `&`, `<`, quotes and
non-English letters are written as they are, for every setting. The file is never put into a web page as text. Both forms are read.

## Consequences

- A new command needs nothing extra: give it a `DefaultGesture` or none. Text that names an editable key must read `Shortcut`.
- `ShortcutPolicy`'s lists are kept by hand. A test compares the menu letters with the real menu; nothing compares the Monaco list with
  Monaco, so an update of Monaco can make a warning stale.
- The guides name the keys Folio ships with, and say so.
- The shell matches the key Windows reports, a page the key's position (ADR 0123). On a layout other than US the same shortcut can sit
  on different keys in the two. This was so before; now a user can choose such a key.
- Keys on the number pad cannot be chosen. If "next region" leaves F6, WebView2's own use of F6 may show; not tested.

## Platforms

- **Logic:** Core (the stored overrides), ViewModels (resolver, rules, page model). The shell draws, binds and translates key presses.
- **Platform services:** "which character does this key type" is a function the shell passes in (Windows: `ToUnicodeEx`).
- **macOS:** the stored strings stay the canonical names (`Ctrl+Alt+K`). A port reads `Ctrl` as Command when it binds and shows a gesture, and
  `Alt` as Option, and writes them back the same way, so a file works on both. `ShortcutPolicy` needs the Mac's own list of system keys
  (Command+Q, Command+H, Command+Space), and Option with a letter types a character on every layout, so it takes the AltGr path.
- **iOS companion:** desktop only. An iPad with a keyboard could use the same table.
- **Data and protocol:** command ids and gesture strings are OS-neutral. The bridge event is additive.
- **Web layer:** only `KeyboardEvent.code` and modifiers. A Mac page has to compare `metaKey` where it compares `ctrlKey` now.
- **Linux (later):** same as Windows; the keys the desktop owns differ.

## Alternatives considered

- **Store the whole table:** a changed default would never reach anyone who changed one key.
- **Refuse a file with two commands on one key:** the user would lose the other settings of the file over a typo.
- **Let the last change win without asking:** the other command would lose its key and nobody would know.
- **Send only the changed entries to a page:** a lost or late message would leave a page wrong for good; the table is small.
- **Reload open pages with a new `hello`:** loses the undo history and the scroll position.

## References

- SPEC 5.10, 3.2; ARCHITECTURE 6.6
- ADR 0025, 0064, 0072, 0123, 0165, 0808, 0815, 0821, 0834, 0851, 0860
- Beads folio-cb6, folio-lxc
- `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`: https://learn.microsoft.com/dotnet/api/system.text.encodings.web.javascriptencoder.unsaferelaxedjsonescaping
- `ToUnicodeEx`: https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-tounicodeex

## Amendment 2026-12-23 (folio-kgc.4)

The Mac has its table and rules: ADR 0871. Its Control key is `Win` in a stored gesture.
