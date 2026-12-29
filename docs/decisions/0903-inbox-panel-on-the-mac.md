# 0903. The Inbox panel on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28
- **Task:** folio-kgc.44 (with ADR 0902; both reach main together)

## Context

- What an item is, how it is answered, the switch, the question before a session connects and the choice of what gets a notification are shared code (ADR 0840, 0842, 0844).
- With ADR 0902 a session can reach the Mac app. The Mac needs the views, and its own answers for the badge, notifications and the keyboard.

## Decision

- **View > Inbox (Control+Command+I)** opens the panel at the right edge, after the other panels, as on Windows. F6 includes it last (ADR 0898). The menu item, the panel's title
  and the Dock icon show how many items wait; the status line says it in words.
- **The cards share their keyboard with the Comments panel (ADR 0900).** `CardStack` and `PanelCard` hold what both need. Return in the box is a new line and Command+Return sends.
  A card that is higher than the panel is read to its end with the arrow keys before they go on.
- **Opening the panel gives the first waiting item the keyboard:** its box, or the card when the box and the question do not fit together. A question must be in sight before it is answered.
- **An item that its session takes back gives the keyboard to the panel, never to another item's box.** What the user types on would answer a question they have not read.
  When the labels of the options change, the keyboard goes from them to the card.
- **The question before a session connects is a bar over the window used last.** Name, folder and program have a line each, so a name cannot pass for a folder. It never takes the keyboard.
  Its buttons do nothing for 0.7 seconds after a question appears: a click meant for something else, or the second of a double click, is no answer.
- **Folio does not come to the front for a session.** The Dock icon bounces once for the question. Only a click on a notification brings Folio forward, with its item.
- **Notifications are those of macOS,** one for each high-priority item, once, without a sound and not while Folio is in front (`InboxNotifications`). Each is withdrawn when its item
  stops waiting, and all of them when Folio ends. macOS asks the user for permission when the first one is due. After a refusal nothing is shown and Settings says so.
- **Permission is asked for notifications and the badge together.** The number on the Dock icon shows without permission as long as an app has not asked for any. Once it has, macOS shows
  only what was asked for and granted. So a refusal can also take the number away; the panel, the menu and the status line keep it.
- **Session text stays plain text.** Addresses and texts to paste are listed whole below the item. An address opens through `MacExternalLauncher` (http and https), on a press only.
- **The switches are on a Settings page Connections,** with the state of the connection below the first. The one for notifications needs no installed copy, as it does on Windows.
- **A box takes a text that a program puts into it.** UIKit reports no change for that. The first trial showed the text in the box and sent the answer without it. The Comments panel has the same box.

## Consequences

- The bar has no keys of its own. Without a mouse, the switch in Settings is the way, or the Mac's own keyboard navigation (not tried).
- A press in the first 0.7 seconds is dropped without a word.
- The Mac this was built on shows no number for Folio's own identifier: macOS holds a notification record for it, without an answer to the permission question. What made the record is not
  known. None of the calls the app makes before it asks for permission made one for a small test app. The same build under another identifier shows the number.

## Tested

- **Automated:** the shared tests of ADR 0840 to 0844; `MacSettingsTests` and `MacUserGuideTests` for the page, the words and the guide; `MacInboxRulesTests` reads the source for the bar, the
  permission and the box; `MacListRulesTests` covers the keys of the cards. No automated test covers the Mac views.
- **By hand with two stand-in sessions** (a script that speaks the protocol through `bridge`): allow, always allow, deny, no early press; two questions waiting; the bar in a second window;
  Return and Space in the document with the bar in sight; single and several choice, typed answers of two lines, the confirm step and a second Send during it; that an answer reaches only its session;
  an item taken back while its box was typed in; an urgent item arriving above the one in use; a draft kept while the panel is closed; an item of 119 paragraphs; a report with marks of Markdown and HTML,
  shown as they are; ended sessions, Dismiss, the history and clearing it; the switch turned off with two sessions connected; quitting with sessions connected and one waiting; both themes; the Dock number.
- **The Comments panel again,** because its keyboard code moved: Tab, arrows, Return, Command+Return, resolving, the resolved ones, Escape.
- **Not tried:** a notification and the permission question of macOS (only a person may answer it), and so the click on one and its withdrawal; a real Claude session with `folio-link`; the double click on the
  bar with a real mouse; opening or copying an address; VoiceOver; the bounce of the Dock icon; a narrow window; more than 25 kept answers.

## Platforms

- **Logic:** shared and unchanged. The catalogue of the settings gets the Mac's words for two rows.
- **Platform services:** `MacNotifications` (`IInboxToastPresenter`) and `MacDockAttention` (`ITaskbarAttention`).
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** it answers items through the server (ADR 0842), not through this panel.
- **Linux (later):** its shell needs its own answers for the badge, notifications and the place of the keyboard.

## Alternatives considered

- **A dialog for the question:** it would take the keyboard, and a Return on its way to the document could let a session in.
- **Ask for permission when the switch is turned on:** simpler to follow, but it asks before there is a reason.
- **Draw the number into the Dock icon:** it would show without permission, and also against the choice of a user who turned badges off.
- **A panel of its own code:** the rules for Tab, arrows and Escape would be there twice and drift apart.
