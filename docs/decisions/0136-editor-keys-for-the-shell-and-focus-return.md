# 0136. Editor page keys for the shell (Alt access keys, menu mode) and focus return to the editor

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

Owner check with a real keyboard, 2026-12-10, on main after ADR 0135 (folio-72m.36):

- **FAIL 1:** with the caret in Monaco, Alt+F (and Alt, then F) does not open the File menu. It works only after a click
  on the menu bar.
- **FAIL 2:** Ctrl+Shift+P opens the command palette and Esc closes it, but the keyboard does not return to the
  editor. Typing goes nowhere.
- PASS (must stay): typing, Enter, Backspace, Tab/Shift+Tab indent, clicking a tab header and back into the text,
  Ctrl+W save prompt, Alt+F4, hot exit.

ADR 0135 replaced the WPF `WebView2` control with `WebViewHostWindow`, a plain `HwndHost`, and moved the controllers
to the WebView2 thread. Decompiling the SDK's WPF control (`Microsoft.Web.WebView2.Wpf.dll` 1.0.4370.26, ilspycmd)
shows what it did and we no longer do:

- `WebView2Base.CoreWebView2Controller_AcceleratorKeyPressed` re-raised every accelerator key as a WPF
  `PreviewKeyDown`/`KeyDown` (or `KeyUp`) on the control, and set `Handled` from the WPF result.
- `WebView2.WndProc` handled `WM_SETFOCUS` on its own window with `MoveFocus(Programmatic)`. Its comment: the control
  can get keyboard focus without `GotKeyboardFocus`, "when our parent window is deactivated while we have focus,
  then reactivated".
- `GotFocus`/`LostFocus` of the controller were raised as WPF routed events.

## Findings

**FAIL 1.** The browser's windows have Win32 focus while the user types, so WPF never sees the key messages. The only
host-side hook for them is `CoreWebView2Controller.AcceleratorKeyPressed` (raised for keys pressed with Ctrl or Alt,
keys that map to no character, and Esc). ADR 0135 did not subscribe to it (its Consequences say so). Nothing told
WPF about Alt+F, so no menu opened.

**FAIL 2.** Not observed directly: that needs a real window activation, which tests must not do (ADR 0072, 0114).
Two mechanisms fit the report, and both are fixed:

1. WPF never learns that the page has the keyboard. On reactivation it restores focus to the element it last knew,
   for example the tab header. With the editor's host element already focused in WPF, no `GotKeyboardFocus` fires.
   The old control's `WM_SETFOCUS` handler covered the second case; the plain host window had none.
2. Win32 focus is restored onto the host window itself (a `Static` window that ignores keys).

Measured in a test window that was never activated: `SendMessage(WM_SETFOCUS)` to the host window, with and without
the new handler. `document.hasFocus()` went from false to true in both runs, through WPF's own `HwndHost` focus
path. So a plain `WM_SETFOCUS` is already recovered when WPF focus is not on the host. That is why mechanism 1, the
activation restore below, is the main fix.

Facts checked while building the tests:

- CDP `Input.dispatchKeyEvent` reaches the page but does **not** raise `AcceleratorKeyPressed`.
- A `WM_SYSKEYDOWN` posted to `Chrome_RenderWidgetHostHWND` also reaches the page without raising it.
- So no automated test can drive the event; only real keys can.
- The browser's child windows (`Chrome_WidgetWin_1`, `Chrome_RenderWidgetHostHWND`) do not have
  `WS_EX_NOPARENTNOTIFY`. Mouse presses over them should therefore reach the host window as `WM_PARENTNOTIFY`. This
  is not verified with a real click.

**Docs (Microsoft Learn, SDK 1.0.4370.26).**

- In windowed mode `AcceleratorKeyPressed` is synchronous: the browser process is blocked until the handler returns.
- `Handled = true` stops the page and the browser's default handling.
- Event kinds: `KeyDown`, `KeyUp`, `SystemKeyDown`, `SystemKeyUp`.
- `PhysicalKeyStatus` carries `WasKeyDown` (auto-repeat) and `IsMenuKeyDown` (Alt, the context-code bit).
- `IsBrowserAcceleratorKeyEnabled` and `AllowedAcceleratorKeys` concern the browser's own shortcuts. They are already
  off for app pages (`AppPageLockdown`) and are not needed here.

## Decision

1. **Routing on the WebView2 thread, never waiting.**
   - `EditorWebView` subscribes to `AcceleratorKeyPressed` on the controller.
   - `EditorKeyRouter.Route` decides synchronously. It is a pure function of the event, the modifier state, and the
     window's immutable `ShellKeyMap` (the top-level access keys, and whether F10 is bound).
   - `Handled` is set in the handler.
   - The shell action is posted to the UI thread with `UiThreadMailbox`. That is the ADR 0134 pattern: a lock-free
     queue plus `PostMessage` to a message-only window, never `Dispatcher.BeginInvoke` from the WebView2 thread. The
     handler never waits for the UI thread, which could deadlock against the blocked browser process.
   - `MoveFocusRequested` (Tab out of the page) now uses the same mailbox.

2. **Precedence: the page keeps every key except those in the table.** Monaco keeps its Alt bindings, and the page
   keeps forwarding host chords through the bridge (ADR 0123). The bridge-forwarded chords are all routed to the page,
   so a shell command never runs twice.

   | Key (while the page has focus) | Goes to | Why |
   |---|---|---|
   | Alt+X, X a top-level access key (F, V, W), no Ctrl/Shift/Win | **Shell**: open that menu, select its first item | Windows/WPF behaviour; Monaco binds no Alt+letter by default |
   | its auto-repeat and its key-up | **Swallowed** | the menu has the keyboard now |
   | Alt+X bound to a command (`Alt+X` gesture) | Page, forwarded through the bridge | the command wins; the menu must not open as well |
   | Alt pressed and released alone (no other key, no mouse press, no Ctrl/Shift/Win) | **Shell**: menu mode (focus the first top-level item) | as Alt does in WPF/Win32 menus |
   | F10 alone (not bound to a command) | **Shell**: menu mode; its repeat and key-up swallowed | Windows convention |
   | Shift+F10, Ctrl+F10 | Page | context menu |
   | Alt+Shift+X (Monaco: format, block comment, cursors), Alt+arrows (move/copy line), Alt+F3..., Alt+click | Page | Monaco bindings |
   | anything with Ctrl, so AltGr (reported as Ctrl+Alt) and every Ctrl+Alt chord | Page | typing on international layouts; bridge-forwarded chords such as Ctrl+Alt+S |
   | Alt+F4, Alt+Space | Page (not handled) | browser default; Alt+F4 passed the owner check and is untouched |
   | Win+anything, IME (VK_PROCESSKEY), Esc, Tab, Enter, plain keys | Page | |

   - The Alt state is the event's `IsMenuKeyDown`.
   - Ctrl, Shift and Win are read with `GetKeyState` **or** `GetAsyncKeyState`. Either one being down counts, so a
     stale queue state cannot let AltGr reach the shell.
   - A lone Alt is cancelled by a mouse press during the hold, so Monaco's Alt+click (add cursor) does not activate
     the menu. The press is counted from `WM_PARENTNOTIFY` button-down messages on the host window.

3. **UI thread (`EditorKeyboard`, one per window, owned by `WindowEditorHost`, configured by `MainWindow` with its
   `MainMenu` and the command gestures).**
   - Alt+X does what WPF's `MenuItem.OnAccessKey` does for a top-level header: `Focus()` (menu mode),
     `IsSubmenuOpen = true`, then focus the first enabled child. A top-level command item is clicked through its
     automation peer.
   - `AccessKeyManager.ProcessKey` is not used. A test showed that it returns false for these items, and the
     page-to-shell post may run after Alt is released.
   - Menu mode focuses the first enabled top-level item.
   - Keyboard cues (underlines) are not forced on; only real keys can show whether WPF draws them.

4. **Focus return (`EditorKeyboard`).** It remembers whether the page or a WPF element had the keyboard last:
   - the page, when the controller raises `GotFocus` (posted to the UI thread as `EditorWebView.PageGotFocus`), or when
     WPF focus lands on a `WebViewHostWindow`;
   - a WPF element, when WPF focus lands on any other element of the window. Focus inside the menu bar and its
     submenus is ignored, because it is transient.

   It restores focus in these cases:
   - On `Deactivated` it takes a snapshot. On the next `Activated`, if the page had the keyboard, it posts (at Input
     priority, after WPF's own restore) `RestorePageFocus`. This covers the palette, Settings, the save prompt and
     other dialogs, and Alt+Tab.
   - When the menu bar loses keyboard focus after being entered while the page had it (Esc, a command, a click
     elsewhere), the same restore runs.
   - **Amendment (owner keyboard check, 2026-12-09):** WPF's first Esc in an open submenu only closes the submenu.
     The header keeps the keyboard in menu mode, so the menu bar never lost focus, the restore above never ran, and
     the next key reopened the menu. `EditorKeyboard` therefore handles Esc itself (`PreviewKeyDown` on the menu
     bar) when the menu was entered from the page and the page can take the keyboard: one Esc closes every submenu
     and gives the active editor the keyboard (`LeaveMenuToPage`). A menu entered from a WPF element keeps WPF's
     two-step Esc. Tests: `EditorKeyboardTests.One_Esc_in_a_menu_entered_from_the_page_*` and `Esc_in_a_menu_entered_from_a_wpf_element_*`.
   - `RestorePageFocus` does nothing unless the window is active and enabled and no modal dialog runs. A command that
     opens a window therefore keeps its focus.
   - `RestorePageFocus` calls `EditorWebView.FocusPage()`: WPF focus to the host, then `MoveFocus(Programmatic)`
     posted to the WebView2 thread. It targets the **active tab's** editor (`WindowEditorHost.ActiveView`).

5. **`WebViewHostWindow` handles `WM_SETFOCUS`** like the SDK control: it raises `FocusEntered`, which posts
   `MoveFocus(Programmatic)`. This happens even when WPF focus is already on the host.
   Tab and Shift+Tab into the page are the exception: they enter at its first and last element (`MoveFocus` Next and
   Previous; ADR 0821 amendment 3, folio-hi5). Everything else keeps restoring the last focused element.

## Consequences

- The ADR 0135 thread design is unchanged. The UI thread only receives posts; the WebView2 thread decides key routing
  without waiting.
- Keys are not re-raised as WPF key events, unlike the WPF control. A WPF `KeyBinding` therefore does not see keys
  typed in the page. Shell shortcuts reach the shell only through the bridge (ADR 0123) or the table above. That is
  deliberate: re-raising them as well would run a forwarded command twice.
- New code:
  - `src/Folio.App.Wpf/WebHost/`: `EditorKeyRouter.cs` (`ShellKeyMap`, `KeyDecision`, `EditorKeyRouter`),
    `EditorKeyboard.cs`, `UiThreadMailbox.cs`, `KeyState.cs`;
  - changes in `EditorWebView.cs`, `WebViewHostWindow.cs`, `WindowEditorHost.cs`, `MainWindow.xaml(.cs)`.
- Test seams (internal):
  - `EditorKeyboard.CanTakeFocus` replaces the active-window check;
  - `OnWpfFocusChanged`, `OnMenuFocusWithin`, `OnPageGotFocus`, `ResolveAccessKey` and `MenuModeTarget` are called
    by tests directly, because a never-activated window cannot hold WPF keyboard focus (`Focus()` returns false
    there).

## Tests

- `EditorKeyRouterTests` (pure). The routing table above: access keys; repeat and key-up swallowing; Alt+Shift,
  Alt+arrows, Alt+F4 and Alt+Space to the page; AltGr/Ctrl+Alt to the page; lone Alt, Alt+click, Shift+Alt and
  AltGr alone; F10, Shift+F10 and bound F10; forwarded chords; IME; the empty map; `ShellKeyMap` building; header
  parsing.
- `EditorKeyboardTests` (a real WPF window, never activated, with an uninitialized `EditorWebView`):
  - the map built from the menu and gestures, attach and detach;
  - access-key resolution, and a command item clicked through WPF;
  - the menu-mode target;
  - focus tracking;
  - restore on reactivation (raised through `OnActivated`/`OnDeactivated`), and no restore after a WPF element had
    focus, while the window cannot take focus, or without a visible editor;
  - restore when leaving the menu bar, and none when the menu was entered from a WPF element.
- `EditorFocusTests` (real WebView2):
  - `WM_SETFOCUS` on the host window gives the page focus (`document.hasFocus()`), and `PageGotFocus` arrives on the
    UI thread;
  - `FocusPage()` gives the page focus;
  - `WM_PARENTNOTIFY` button-downs are counted (and other notifications are not);
  - every test asserts that the foreground was not taken.
- `UiThreadMailboxTests`: order and thread of posts.

## Not verified (only real keys can show it)

**Owner check with real keys, 2026-12-10 (after the Esc amendment):** everything in this list passed except AltGr and IME, which were not checked (no such layout or input method installed). Alt+Up/Down moves one logical line; a wrapped paragraph moves as a whole, as in Monaco.

- That WebView2 raises `AcceleratorKeyPressed` for the Alt key's own press and release. If it does not, a lone Alt
  will not activate the menu, while Alt+F still works.
- The kind and modifier state that WebView2 reports for Alt+F, F10 and AltGr.
- That AltGr characters still type.
- That `WM_PARENTNOTIFY` arrives for a real click in the page.
- That the menu opens visibly with the first item selected, and whether access-key underlines show.
- Which element WPF restores on reactivation, and that typing works after the palette closes.
- Esc out of the menu bar back into the editor.
- IME.

## References

- ADR 0123 (forwarded chords), 0134 (lock-free posts), 0135 (dedicated thread), 0064 (gestures), 0165 (palette),
  0072, 0114 (no foreground in tests).
- WebView2: `CoreWebView2Controller.AcceleratorKeyPressed`, `CoreWebView2AcceleratorKeyPressedEventArgs`
  (learn.microsoft.com, SDK 1.0.4370.26); `Microsoft.Web.WebView2.Wpf` 1.0.4370.26 (`WebView2Base`, `WebView2`),
  decompiled with ilspycmd.
- Beads folio-72m.36.
