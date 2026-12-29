# 0900. Review comments on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28
- **Task:** folio-kgc.40

## Context

- The comments, their store and their marks in the page are shared code (ADR 0869). The Mac app had no view for them, so the commands were in
  no menu.
- The panel is not a list of lines like the others: each comment has text to select, buttons, and a box to write in.

## Decision

- **Edit > Add Comment (Control+Command+Y), Edit > Copy Open Comments and View > Comments.** The key is from the Mac's list of shortcuts
  (ADR 0871); the other two have none.
- **The panel is made of native views,** at the right of the document between the history and the problems. `SidePanelLayoutPlanner` shares the
  width (ADR 0899), and F6 includes it (ADR 0898).
- **The new comment stays at the top** while the comments scroll below it.
- **A comment keeps its view as long as it exists.** An agent's reply, or a comment that is resolved, takes neither the keyboard nor the cursor
  from a reply that is being written.
- **When another program resolves the comment that has the keyboard,** the keyboard goes to the next visible one, or to the panel. In the first version it
  stayed on the hidden comment, and no frame showed where it was (corrected with ADR 0901).
- **Up, Down, Home and End** go between comments, **Return** goes to the passage, **Tab** goes through the comment, its boxes and buttons and at the end to
  the text, **Command+Return** saves, **Escape** closes the panel and keeps what is being written.
- **In a box, Return is a new line.** macOS also asks the views around a box for their keys, so these have keys only while they have the
  keyboard themselves.
- **The boxes change nothing that is typed:** no curly quotes, no long dashes, no correction. Edit > Undo works in them.
- **A panel that takes the keyboard by itself does not make its window the one in use,** unless macOS says that this window has the keyboard.
  In the first version, Delete All Comments in Settings made the panel of the window behind take the keyboard, and Command+W then closed
  the tabs of that window instead of Settings. UIKit has a key window in every scene, so AppKit is asked. This holds for all panels.
- **Settings > Files has Delete All Comments,** with a text for the Mac.
- The guide says how to hand comments to an agent with Copy Open Comments. The connection for agents (`folio mcp`) is not part of the Mac app.

## Consequences

- Go to from Rendered opens Split at the line, but does not always scroll there: folio-t17i, fixed apart from this record.
- After Delete All Comments the panel can still show its last message, such as "Comment added." This is the same on Windows (shared code).
- Tried by hand on macOS with test copies, in light and dark: adding from the menu, by key and from both right-click menus; writing, undo, saving by key
  and button; replying, resolving, reopening, deleting with yes and no; the marks; Go to from Split and Rendered; Tab, the arrow
  keys, Home, End, Escape and F6; a draft kept over Escape, and a reply kept too; another tab; an agent's reply, a damaged file and 17 comments
  written to the disk while the panel was open; a passage that changed; copying a part of a comment and all open ones; an untitled document and `.env`; no tab
  open; the history, the comments and the problems opened after each other, with the comments making room; Delete All Comments with the panel open behind Settings.
- **Not tried:** a person's own keyboard and mouse (keys and clicks were sent by a program), a second document window, Go to from Raw, the limit of 200 comments,
  a store that cannot be written, VoiceOver.
- The tests of `CommentsPanelViewModel` and `CommentStore` cover the shared logic, `MacListRulesTests` the two keyboard rules by reading the source,
  `MacUserGuideTests` the guide. No automated test covers the Mac views.

## Platforms

- **Logic:** unchanged. One text for the Mac in `SettingsCatalog.Mac.cs`.
- **Platform services:** none new.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** the same views fit; on an iPhone as a screen of its own.
- **Linux (later):** its shell draws the panel its own way.

## Alternatives considered

- **A table view as in the other panels:** its rows are made again on a refresh, which takes the cursor out of a box.
- **Draw the comments in a web page:** the box would bring the keyboard rules of another web view, and an agent's text would be in a page.
