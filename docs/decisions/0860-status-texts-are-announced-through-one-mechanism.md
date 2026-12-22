# 0860. Status texts are announced through one mechanism

- **Status:** Accepted (revisit)
- **Date:** 2026-12-22
- **Task:** folio-927.1, folio-927.2

## Context

Many status lines in the shell (search counts, replace progress, History and Activity outcomes, Problems counts, Quick Open and
Command Palette status, Settings errors, dialog input errors) carried `AutomationProperties.LiveSetting`. WPF does not raise
`AutomationEvents.LiveRegionChanged` when such a text changes, so a screen reader stays silent unless code raises the event. The
banners, the permission bars and `Region` already did it by hand, each with its own code-behind; the rest did not. Not verified
here: how Narrator or NVDA speak these events (folio-t6l is still open); this decision rests on the WPF and UI Automation
documentation, not on a reader.

## Decision

- `Controls/LiveAnnounce.cs`: an attached property `LiveAnnounce.Setting` (Polite, Assertive, Off) for a `TextBlock`. It sets
  `AutomationProperties.LiveSetting` and raises `LiveRegionChanged` when the text changes to something non-empty while the
  element is visible, and when a text that already has content becomes visible. Empty or hidden text announces nothing.
- The event is raised from the dispatcher at Background priority (after layout and binding, as `Region` does), and only if
  `AutomationPeer.ListenerExists` says a client listens. Changes before that runs are one announcement.
- After a polite announcement the same text stays quiet for 2 seconds, then reads its latest value. Progress ("Searching... 40
  files so far", the LaTeX package count) changes in separate dispatcher turns, so merging within a turn is not enough. An
  assertive text (an error) does not wait. The 2 seconds are a guess to check in folio-t6l.
- Text made of inline `Run`s: a bound `Run.Text` does not change `TextBlock.Text`, so the runs present at load are watched too.
- No leak: the text is watched through a one-way binding of an attached property to the element itself, and visibility through the
  element's own `IsVisibleChanged` with a static handler. No `DependencyPropertyDescriptor` and no static event holds a control.
  It works from a style (the Settings error style), a `DataTemplate` and a virtualized list.
- Test seam: `LiveAnnounce.TestObserver` (internal, null in the product). When set it receives the announcement and counts as a
  listening client; the production check is not changed.
- Used by Command Palette, Quick Open, Settings, the string list editor, Tab color dialog, Activity, Find in Files, History,
  Inbox, Problems, `ShellDialog`, the LaTeX error panel, the isolated find bar, and the LaTeX build bar's message texts. A test
  (`LiveTextGuardTests`) fails when a text in the XAML or C# marks a live setting without it, apart from a short list.
- Left by hand on purpose: the six banners and bars that are one pane announced once (DefaultApp, ExternalChange, Recovery,
  ScreenshotPermission, SessionPermission, UpdateDownload), and `Region.AnnounceWhen` (the Inbox correction question, the LaTeX
  download bar, whose progress text must not be read on every change; it is announced once when it appears).
- A live text has no fixed `AutomationProperties.Name`: the reader hears the name, which for a text is its text (tested).
- folio-927.2: a folder tree row's UI Automation name is the item's `AccessibleName` ("docs, <message> Showing the last
  listing."), the wording of the row's tooltip, so a folder that cannot be listed is heard when the row is read. Nothing is
  announced on its own.

## Consequences

- A new status text takes one attribute, not code-behind; the guard test names the ones that forget.
- Showing a panel or window announces its live texts that already have content (for example a Tab color summary on open), and a
  list row that scrolls into view with a status text announces it. Accepted for now; revisit after folio-t6l.
- Changed behaviour in the LaTeX build bar: every message text is a live text of the mechanism (consent, failed, declined, build
  status, SyncTeX status, link notice); a status text that changes while the state stays the same is now announced too.

## Platforms

- **Logic:** the shell only (`Folio.App.Wpf`); no business logic or stored data.
- **Platform services:** UI Automation live regions (Windows). Nothing behind an interface in Core.
- **macOS:** the same intent (a status text announced by VoiceOver) with the platform's own API.
- **iOS companion:** desktop only for these windows.
- **Data and protocol:** none stored or sent.
- **Web layer:** not applicable.
- **Linux (later):** the same intent with AT-SPI.

## Alternatives considered

- **`DependencyPropertyDescriptor.AddValueChanged` on `TextBlock.Text`:** keeps the element alive through a static table.
- **A style or behavior per panel with code-behind:** what existed; it was missed in a dozen places.
- **A `TextBlock` subclass:** every XAML use would change type, and styles keyed to `TextBlock` would stop applying.

## References

- SPEC accessibility; ADR 0072; folio-t6l (screen reader check).
- WPF: `AutomationProperties.LiveSetting`, `AutomationPeer.ListenerExists`, `AutomationEvents.LiveRegionChanged` on learn.microsoft.com.
