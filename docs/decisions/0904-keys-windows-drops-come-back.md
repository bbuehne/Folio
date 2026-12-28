# 0904. Keys that Windows drops while the UI thread waits for a lock come back

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- Behind New File the keyboard is in a box of the shell until the new page can take it (ADR 0885, 0887). On a busy computer some letters
  typed in that time were lost, also at a person's pace (CI run 52387290429: 1 of 28).
- Measured on the CI runner with twice as many busy threads as processors and a key about every 10 ms: without a change, 1 to 3 of 60 texts per
  run lost one unbroken run of about 8 to 23 letters (runs 52398919994, 52401383907).
- The box had the keyboard all the time. In every loss with a trace of the waits (runs with the letter D or W) the UI thread was waiting for a
  .NET lock, mostly the lock of WPF's dispatcher, which another thread held without getting the processor (ADR 0134).
- .NET waits on a UI thread through COM (`CoWaitForMultipleHandles`), which goes on looking at window messages. The keys that arrive meanwhile are
  removed from the queue and forgotten. Microsoft's pages say so only in part (they name dropped keys for one answer of a message filter).
- What did not help: another order of hiding the old page and moving the keyboard; a COM message filter that only answers "leave the
  message"; a wait of our own through `SynchronizationContext.Wait`, because WPF puts its own context in place for every window message; a
  `WH_GETMESSAGE` hook, which does not see these removals (run 52404201968).

## Decision

- While an `EarlyKeysBox` has the keyboard, `DroppedKeys` is the UI thread's COM message filter. COM asks it about a waiting key before it
  removes the key. The filter takes the keys out of the queue itself and lets the wait go on as usual.
- When WPF's message loop runs again, the saved keys go back into the queue, in front of a key pressed after them.
- When the box loses the keyboard first, their text goes straight into the box, which gives it to the page (ADR 0887). Put back in the queue, it
  would go to whatever has the keyboard by then.
- The filter that was there before is kept as it is and put back. It may be anybody's.
- A key that types something comes back as its character, taken at the moment it was saved: Shift may be up by now. Enter, Backspace, Tab
  and the arrows come back as keys. A shortcut does not come back.
- WPF ignores a character behind a key that did something, until the next key. So a key that no keyboard has stands in between.
- Nowhere else. Windows' own loops (a file dialog, the window menu) take keys from the queue too, and those must not come back.

## Consequences

- Letters typed behind New File and after a choice in Go to File stay whole on a busy computer. Same load, runs 52406423706 and
  52410553720: about 780 texts, no run of letters lost; in the second run saved keys came back 4 to 11 times in each part that finished. Without
  the change 2 of 60 texts lost a run of letters.
- **Known:** 2 of those 780 texts lost one single letter, pressed in the moment the keyboard moved between the page and the box. That also happens
  without this change and has another cause (folio-6220).
- In the first of these runs the first word in a new window was lost. That came from the measurement: a second message filter was there, and
  `DroppedKeys` failed on its type. Now it does not matter whose filter is there, and a test covers it.
- **Not covered:** the other text boxes of the shell (search, settings) can still lose keys in such a moment, as in any WPF app. A dead key
  (an accent typed before its letter) that is dropped comes back as a key and may combine differently.
- If Windows refuses the filter, everything is as before.
- The unit tests take the keys away themselves; only `KeyboardFollowsTabTests` on the CI runner types real ones.

## Platforms

- **Logic:** none outside the shell.
- **Platform services:** `DroppedKeys` in `Folio.App.Wpf`, Windows only.
- **macOS:** not needed: AppKit does not wait through COM. (Keys lost there while a page closes are a different matter, folio-kgc.45.)
- **iOS companion (iPhone, iPad):** not applicable.
- **Data and protocol:** none.
- **Web layer:** none.
- **Linux (later):** not applicable.

## Alternatives considered

- **No contended lock:** Folio's own posts to the UI thread could avoid the dispatcher (ADR 0134), but WPF and every `await` use it as well.
- **A native window on a thread of its own for early keys:** input methods, accents and paste would have to be built again.
- **Bringing keys back in every WPF text box:** needs a safe way to tell Windows' own loops apart. Later, if somebody meets it.

## References

- SPEC 5.1, ADR 0134, 0135, 0885, 0887, folio-1eob, folio-uli7
- https://learn.microsoft.com/windows/win32/api/objidl/nf-objidl-imessagefilter-messagepending
- https://learn.microsoft.com/windows/win32/api/combaseapi/nf-combaseapi-cowaitformultiplehandles
- WPF `HwndSource.OnPreprocessMessage` (dotnet/wpf, tag v10.0.0)
