# 0910. Keys on their way when the page takes the keyboard are kept

- **Status:** Accepted (revisit)
- **Date:** 2026-12-31

## Context

- Behind New File, a box of the shell has the keyboard until the new page takes it (ADR 0885, 0887). A single letter could still get lost in
  that moment: 1 of about 780 texts under load (ADR 0904), and once at a normal typing pace (CI run 52933243986).
- A key reaches a window in two messages. The key itself comes first; its character is put in the queue when the key is handled. The browser
  takes the keyboard on a thread of its own, at any moment, also between the two.
- The second message still goes to the shell's window. Nothing in the window has the keyboard by then, and WPF drops it.
- Measured on the CI runner with real keys, twice as many busy threads as processors, a key about every 8 ms, and every key traced (run
  52945560732, about 1600 tabs opened): 14 losses. In 10 of them the character came 0 to 4 ms after the box had lost the keyboard, with nothing
  in the window focused. These are the ones this decision is about.
- An earlier run (52939833783) found none of these, because its slow capitals left hardly any key in that moment.

## Decision

- When an `EarlyKeysBox` loses the keyboard, `LateKeys` looks at the messages of the box's window for up to one second. The text of a key that
  arrives there goes into the box, and from there to the page at once (`GiveNow`). With the wait of `HandOverAsync` the next keys, which go to
  the page themselves, were entered first (seen: 21 and 75 ms).
- It ends as soon as something of the shell has the keyboard: such a key is meant for that. It ends too when the box is removed.
- Enter, Backspace and Tab count when the key is pressed. Their characters are left alone, because the box has acted on the key already.
- Shortcuts, arrows and the like are not taken.
- While somebody is typing, the keyboard moves right behind a key: then the next one is some time away, and hardly any key falls into the
  moment of the move. `HandOverBehindAKeyAsync` waits for a key (at most 300 ms), gives the page the text and waits for its answer. When the
  last key is more than 25 ms ago by then, it waits for another one, four times at most. Nobody waits when nothing was typed for 500 ms.
- Right before the move the box is looked at once more. A key that got in after the last answer goes to the page first.

## Consequences

- A letter whose character comes just behind the change of the keyboard reaches the document.
- **Known:** it can still arrive behind the next keys. With a key every 8 ms on an overloaded runner, 1 of 3 such letters did (run 52951064198).
  The window test compares the text now.
- Measured at a person's pace (a key every 40 ms or more, busy runner, run 52964142545). Without the move behind a key, 11 of 1162 tabs had a key
  in the critical moment: 10 were rescued, 1 was lost. With it there was none in 1086 tabs, and no letter was out of order.
- The page gets the keyboard a few keys later than before. The text goes to it all the time, so nobody sees that.
- **Rarer, but not covered:** 3 of the 14 letters got lost another way. No thread of Folio sees the key, and the page sees it go up but not
  down. It is probably dropped in the browser, between its window getting the system focus and its page getting it. Not proven.
- **Not covered (folio-zt17):** once, a run of 11 letters behind New File. That is a gap in ADR 0904.
- The unit tests post the messages themselves. Only `KeyboardFollowsTabTests` on the CI runner types real keys.

## Platforms

- **Logic:** none outside the shell.
- **Platform services:** `LateKeys` in `Folio.App.Wpf`, Windows only.
- **macOS:** not needed for this cause: a key is one event there, not two messages.
- **iOS companion (iPhone, iPad):** not applicable.
- **Data and protocol:** none.
- **Web layer:** none.
- **Linux (later):** not applicable.

## Alternatives considered

- **Taking the keyboard only when no key is waiting:** a key can be pressed right after the look at the queue, so it only makes the loss rarer.
- **Moving behind a key without waiting for the page's answer:** tried first (run 52957473958). About 50 of 1348 tabs had a letter in the wrong
  place: the page entered its own next key in front of text it had not got to yet.
- **Without the last look at the box:** 5 of 1707 tabs had two letters swapped (run 52961015383), with and without the move behind a key.
- **Sending the late message on to the browser's window:** it belongs to another process, and its input does not come through such messages alone.

## References

- SPEC 5.1, ADR 0885, 0887, 0904, folio-6220
- https://learn.microsoft.com/windows/win32/inputdev/about-keyboard-input
