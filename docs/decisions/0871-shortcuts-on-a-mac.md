# 0871. Shortcuts on a Mac: Command for Ctrl, and a table of what differs

- **Status:** Accepted
- **Date:** 2026-12-23

## Context

ADR 0866 fixed how a shortcut is stored and left the Mac to its port: `Ctrl` in a stored gesture is read as Command, `Alt` as Option, and
the rules need the Mac's own list of system keys. Putting Command in the place of Ctrl everywhere does not work: Command+H hides the
app, Option+Command+H hides the others, Command+Tab switches apps, and macOS offers Shift+Command+A, M and Y to its services (the
manual pages in Terminal, Stickies; read from their `Info.plist` on macOS 27.2.1). Option+Shift+O types Ø.

The page ignored every chord with the Meta key, so no Command key reached a command.

The owner approved the list of keys on 2026-12-23, and that Command+P stays Go to File, as on Windows, not Print.

## Decision

**The shell says whose keyboard it is.** `AppViewModel` takes a `ShortcutPlatform` (Windows unless told otherwise); the registry gives it
to its commands. Nothing asks the operating system, so both tables are tested on every computer.

**`MacShortcuts` lists only what differs.** Every other command keeps its gesture, with Command for `Ctrl`.

| Command | Windows | Mac |
|---|---|---|
| Redo | Ctrl+Y | ⇧⌘Z |
| Find Next, Find Previous | F3, Shift+F3 | ⌘G, ⇧⌘G |
| Replace | Ctrl+H | ⌥⌘F |
| User Guide | F1 | ⌘? |
| Print | Ctrl+Alt+P | ⌃⌘P |
| Next Tab, Previous Tab | Ctrl+Tab, Ctrl+Shift+Tab | ⌃Tab, ⌃⇧Tab |
| Move Tab Left, Right | Ctrl+Shift+PageUp, PageDown | ⌃⌘←, ⌃⌘→ |
| Local History, Activity, Problems, Inbox, Add Comment | Ctrl+Alt+H, Ctrl+Shift+A, M, I, Y | ⌃⌘H, A, M, I, Y |
| Delete in the folder tree | Delete | ⌘Delete |
| Outline (the page's own key; on a Mac the command's since ADR 0897) | Alt+Shift+O | ⌃⌘O |

F2, F6 and F8 are the same on both.

**The Control key of a Mac is `Win`** in a stored gesture and in a chord: `Ctrl+Win+H` is ⌃⌘H. It is the fourth modifier the format
already had, and Windows refuses it, so a settings file from a Mac that uses it leaves Windows with the default and a line on the Keyboard
page. "Cmd" and "Option" are read on a Mac when somebody types them; "Control" stays another word for `Ctrl` there too, because one file
must not mean two things.

**Keys are shown as in the Mac's menus** (⌃⌥⇧⌘, then the key), in menus, the palette, the settings page, messages and the page's
tooltips. Return, Delete and Tab are words.

**`ShortcutPolicy` has rules of its own for a Mac.** Refused: the keys of macOS and of every Mac app (⌘Q, ⌘H, ⌥⌘H, ⌘M, ⌘\`, ⌃⌘F, ⌘Space,
screenshots and others), Option without Command or Control (it types a character on every layout), Command or Control with the arrows and
delete keys, and Control with the letters that edit text in every text box (⌃A, ⌃E, ⌃K and others). Allowed after a warning: what
Monaco's bindings for macOS use, the three keys of services, and ⌃⌥, which VoiceOver uses.

**The page decides by the user agent**, as Monaco does, so the page and the editor never disagree about which key is Command.

## Consequences

- A new command needs a line in `MacShortcuts` only if Command for Ctrl is wrong for it. A test holds the whole approved list, so a new
  shortcut has to be added there and thought about.
- The Windows shell passes nothing and shows and binds what it did before.
- The Mac shell has to pass `ShortcutPlatform.Mac`, bind Command, Option and Control as described, keep the standard menu items (⌘Q, ⌘H,
  ⌥⌘H, ⌘M, ⌘\`, ⌃⌘F), and bind ⌘R to reloading an HTML document and building a LaTeX document (F5 and Ctrl+R in the Windows shell).
- The browser tests press Command on macOS (`tests/e2e/keys.ts`), the same keys as before elsewhere.
- **Not verified:** a real Mac app does not exist yet. Whether a menu item wins over Spotlight's service on ⇧⌘F, whether WKWebView
  gives the page Command keys before the menu, and pinching (which arrives as Ctrl+wheel) have to be tried in one. The names of Windows
  keys in the User Guide are not changed.

## Platforms

- **Logic:** ViewModels (table, rules, names of keys) and the web layer (chords).
- **Platform services:** none.
- **macOS:** this decision.
- **iOS companion:** desktop only. An iPad with a keyboard could use the same table.
- **Data and protocol:** additive. `keyboard.shortcuts` keeps its format; a chord may have `Win+` before the key's code, sent only to a
  page on a Mac.
- **Web layer:** `KeyboardEvent.code` and modifiers only.
- **Linux (later):** the Windows table; the keys the desktop owns differ.

## Alternatives considered

- **Ask `OperatingSystem` in the registry:** a Mac Catalyst app is not `IsMacOS()`, and the tests of one table could run on one system only.
- **A new modifier name for Control:** an older Folio and Windows would call the value unreadable instead of refusing it with a reason,
  and every place that knows the four names would need a fifth.
- **Print on ⌘P:** what most Mac apps do. The owner kept Go to File.
- **Letters instead of F2, F6 and F8:** offered to the owner, not chosen. Most Mac keyboards need fn for them.

## References

- ADR 0025, 0064, 0123, 0530, 0866; ARCHITECTURE 6.6; Beads folio-kgc.4
- Monaco 0.58.0 key bindings: the `mac:` entries in `esm/vs/editor/contrib` of the npm package `monaco-editor`
- Mac keyboard shortcuts: https://support.apple.com/102650
