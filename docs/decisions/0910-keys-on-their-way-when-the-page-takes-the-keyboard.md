# 0910. Keys on their way when the page takes the keyboard are kept

- **Status:** Accepted (revisit)
- **Date:** 2026-12-31

## Context

- Behind New File, a box of the shell has the keyboard until the new page takes it (ADR 0885, 0887). A single letter could still get lost in
  that moment: 1 of about 780 texts under load (ADR 0904), and once at a normal typing pace (CI run 52933243986).
- A key reaches a window in two messages. The key itself comes first; its character is put in the queue when the key is handled. The browser
  takes the keyboard on a thread of its own, at any moment, also between the two.
- The second message still goes to the shell's window. Nothing in the window has the keyboard by then, and WPF drops it.
- MEASURED

## Decision

- When an `EarlyKeysBox` loses the keyboard, `LateKeys` looks at the messages of the box's window for up to one second. The text of a key that
  arrives there goes into the box, which gives it to the page as before (`HandOverAsync`).
- It ends as soon as something of the shell has the keyboard: such a key is meant for that. It ends too when the box is removed.
- Enter, Backspace and Tab count when the key is pressed. Their characters are left alone, because the box has acted on the key already.
- Shortcuts, arrows and the like are not taken.

## Consequences

- A letter pressed while the new page takes the keyboard reaches the document, in its place.
- **Not covered:** a letter pressed while the page of the old tab is being hidden, which was seen once under load (ADR 0904). There neither the
  page nor the shell saw the key.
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
- **Sending the late message on to the browser's window:** it belongs to another process, and its input does not come through such messages alone.

## References

- SPEC 5.1, ADR 0885, 0887, 0904, folio-6220
- https://learn.microsoft.com/windows/win32/inputdev/about-keyboard-input
