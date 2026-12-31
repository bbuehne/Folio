# 0887. The page holds what is typed behind a shortcut that takes the keyboard away

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- A shortcut pressed in the editor page is sent to the shell as `command.invoke` (ADR 0025). Until the shell has run the command and moved
  the keyboard, the page still has it. What is typed in that time went into the document the user was leaving, and changed it.
- Measured with real keys on the CI runner (run 52319626749): one letter behind Ctrl+N at about 25 keys a second, and all of a text whose keys
  are sent at once.
- After Enter in Go to File the window that had the page in front becomes active again, and its page got the keyboard back until the
  chosen file was read and its tab shown: three letters in the same run.
- The shell cannot take the keyboard any earlier: moving the focus from inside the browser's key handler can deadlock (ADR 0135).

## Decision

- The host marks a forwarded shortcut with `holdTyping` when its command always takes the keyboard to another tab or window: New File, Go
  to File and the command palette. Behind such a shortcut the page enters nothing. It sends each typed key as `command.typedAhead`:
  characters, Enter, Tab and Backspace. A dead key and Delete do nothing. Other shortcuts and the arrow keys work as always.
- This ends when the page has the keyboard again, and after one second in any case. Not when it loses the keyboard: a key pressed just
  before can still arrive after that.
- The shell puts the text into the new tab's box for early keys (ADR 0885), or the search box of Go to File or the palette, in front of
  what was typed there directly. In a new tab whose page is already open, the page enters it as typing.
- The page takes the keyboard straight from the box. The box keeps it until the page reports that it has it, and what still got into the box
  is entered after that. Before, the page's frame element got the focus first, and a key pressed in those 15 ms was lost (run 52331664669).
  The page first puts its own focus into the editor and says so: a key that came before that was lost too (run 52333391814, second try).
  If the page does not take it within a second, the frame element is used after all.
- A page whose tab is hidden never keeps the keyboard: when a late request gives it that, the shell takes it back.
- When a file is chosen in Go to File, a box of the window has the keyboard until that file is shown, and its text goes into that file. So after
  a choice in Go to File the keyboard is in the file, also when it was in the folder tree before.
- Text never goes back into the document that was left. It is dropped when there is no place for it: the file could not be opened, it was open
  in another window, or it opened in the rendered view alone, where nobody types.
- The page holds nothing unless the host asks for it (`EditorHostContext`, `holdTyping`), because a host that ignores the event would lose text.

## Consequences

- A fast typist can press Ctrl+N or Ctrl+P and type on.
- **Not covered:** Next Tab, Previous Tab, Close and Open File. With a single tab, or after a question to the user, the keyboard stays or goes
  elsewhere, and the page cannot know. A letter typed at once behind them can still go into the tab that is left.
- **Measured** on the CI runner (run 52341063841): all 9 texts typed at about 25 keys a second were whole; of 7 texts whose keys were sent at once,
  3 lost one letter. No text went into the document that was left. This record first said that a person could lose a letter only by hitting the
  few milliseconds in which the browser gives up the keyboard. That was wrong: on a busy computer a whole run of letters could go, for a
  different reason (ADR 0904, folio-1eob).
- **About the earlier measurements:** the runs named above, up to 52339795165, wrote their trace from two threads into one file. A collision threw
  in the middle of the shell's key handling and could itself lose a letter, so a single lost letter in them proves nothing. The order they led
  to (the page's editor first, then the keyboard straight from the box) stays: on the way to the new page it leaves no moment in which nobody has the keyboard.
- When the command fails, what was typed in that second is lost.
- An input method (Chinese, Japanese) that starts to compose in that moment still composes in the old page.

## Addendum 2026-12-31: the second counts from the key press (folio-id3t)

- On a very busy computer the page stood still for 18 s behind Ctrl+P. It then got to four keys that had been pressed within the second,
  found the second over, and entered them in the document being left (runs 52942922427 and 52948212034).
- The page now compares the times at which the shortcut and the key were pressed (`KeyboardEvent.timeStamp`).

## Platforms

- **Logic:** which commands hold typing is in `EditorShortcuts`; the check of the event in `BridgeSession.TypedAhead`.
- **Platform services:** the boxes and the focus, in `WindowEditorHost`, `HeldTyping` and the two search windows (WPF).
- **macOS:** off. `Folio.App.Maui` can switch it on once it takes `BridgeSession.TypedAhead` (its own box is `EarlyKeys`, ADR 0850).
- **iOS companion (iPhone, iPad):** no tabs; not applicable.
- **Data and protocol:** optional field `holdTyping` in the shortcut table, new event `command.typedAhead`. Page and host ship together.
- **Web layer:** key events only; works in WKWebView.
- **Linux (later):** the same as Windows, with the shell's own boxes.

## Alternatives considered

- **Take the focus in the shell before the command runs:** needs a synchronous answer in the browser's key handler (ADR 0135).
- **Hold the keys in the page and let the shell fetch them once:** keys pressed between the answer and the loss of the focus would need the
  same path again.
- **Hold behind every shortcut:** most commands leave the keyboard where it is, and typing would then take a detour or get lost.

## References

- SPEC 5.1, ADR 0025, 0135, 0850, 0885, folio-uli7
