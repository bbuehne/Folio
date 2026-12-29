# Folio user guide

This guide explains how to use Folio. For what Folio is and how to install it, see the [README](../README.md).

Contents: [Open files](#open-files) · [Views](#views) · [Live reload and change banners](#live-reload-and-change-banners) · [Diff view](#diff-view) · [Edit menu](#edit-menu) · [Folders, Quick Open, Find in Files and outline](#folders-quick-open-find-in-files-and-outline) · [Export, print and copy](#export-print-and-copy) · [Settings](#settings) · [File Explorer preview pane](#file-explorer-preview-pane) · [Make Folio the default app](#make-folio-the-default-app) · [Accessibility](#accessibility) · [Where Folio keeps its files](#where-folio-keeps-its-files)

A note on words: a **tab** is one open file. A **workspace** is a folder you opened, shown as a tree on the left. The **Command Palette** (Ctrl+Shift+P) lists every command and its shortcut, so you can find anything by typing part of its name.

The menus are File, Edit, View, **Changes** (watching files that other programs change), Tools, Window and Help. **Help > User Guide** (F1) opens this guide in Folio, Help > Getting Started a short introduction, and Help > Keyboard Shortcuts the Command Palette with only the commands that have a shortcut. This guide names the shortcuts Folio comes with; you can change them (see [Settings](#settings)).

## Open files

- File > Open File (Ctrl+O), or File > Open Folder.
- In Windows: double-click a file if Folio is the default app (see below), or right-click it and choose Open with Folio.
- From a terminal: `folio notes.md`, `folio --line 40 notes.md`. See the README for all options.
- If Folio is already running, the file opens as a new tab in the most recent window. Opening a file that is already open selects its tab.
- Folio opens text, Markdown, HTML, CSV, TSV, logs, notebooks, images, and code and data files. For any other binary file it says so and offers to open it with the default app.
- Recent files are in the File menu and the Windows jump list.

Each tab shows a dot when it has unsaved changes. Drag a tab out to make a new window, or drag it into another window. The commands Move Tab to New Window and Merge All Windows (Command Palette) do the same without the mouse. Closing a tab or window with unsaved changes asks whether to save. If the editor of a tab has stopped answering, Folio waits about a second and then asks whether to close anyway, because the last characters you typed may be missing.

When you start Folio again it reopens your windows, tabs, views and scroll positions. Unsaved edits come back too (see "Hot exit" in the README).

If Folio cannot read its copy of some unsaved text, it says so, names the file and keeps it for about 30 days in `%LOCALAPPDATA%\Folio\HotExit\Unreadable`. A text editor shows the text after a short header.

When you sign out, restart or shut down Windows, Folio writes your unsaved text first and closes without asking. The next start brings it back. If you turned off Restore unsaved changes, Folio holds the shutdown while documents have unsaved changes: Windows shows its name and the reason. Choose Cancel there to go back and save. If you choose to shut down anyway, the unsaved text is lost.

While you work, Folio writes its copy of unsaved text about a second after you type. If that keeps failing (a full disk, for example), a bar under the menu names the tabs whose text is not protected. Save those documents. Folio keeps trying, and the bar goes away when it works again.

## Views

Each tab has three views. Switch with the three icon buttons at the right end of the tab row (braces for Raw, an eye for Rendered, two panes for Split; hover one for its name and shortcut; the filled, underlined one is the view you are in), the View menu, Ctrl+1, Ctrl+2 and Ctrl+3, or cycle with Ctrl+Shift+V.

- **Raw** is a text editor (Monaco). It has find and replace with regular expressions, multiple cursors, word wrap, line numbers and a minimap. Change those in Settings > Editor.
- **Rendered** shows the finished page: Markdown with diagrams, math, charts and maps; HTML as a browser would show it; CSV and TSV as a sortable table; logs as rows you can filter; Jupyter notebooks as cells; images as pictures; LaTeX as its compiled PDF (see LaTeX below).
- **Split** shows both. Scrolling in one follows the other. The preview updates as you type. Drag the divider to give one side more
  room, or press Tab until it has the focus and use the arrow keys; Enter puts it back in the middle.

If a Markdown document takes far too long to show (half a minute for a small one, longer for a big one), Folio stops the preview and says so. Your text is not affected: switch to Raw to read and edit it. The preview tries again after the text changes. If that keeps failing, Folio waits longer between tries; switch to Raw and back to try at once.

![Rendered Markdown with a Mermaid diagram](screenshots/guide/markdown-mermaid-light.png)

![A sortable CSV table](screenshots/guide/csv-table-light.png)

A big table shows its first 2,000 rows and 1,000 columns, and fewer rows when it has more than 100 columns. The lines above and below the table say how much is shown, with buttons for more. Sorting always uses all rows.

![An HTML file in Split view: the source on the left, the page with its scripts run on the right](screenshots/guide/html-split-scripted-light.png)

Markdown, HTML, LaTeX, CSV, TSV, log, notebook and SVG files open in Rendered by default. Image files have no other view. Text, code and very large files open in Raw. Change the default in Settings > Files > Open files in.

In a Markdown file you can click a task-list checkbox in the rendered view. That edits the source text. Other rendered content is read-only: if you type there, a note at the foot of the page says so, and its **Go to Raw** button shows the text with the keyboard in it. Escape hides the note. HTML pages and PDFs do not show it.

Markdown editing helpers: Ctrl+B for bold, Ctrl+I for italic, Ctrl+K for a link, pasting a URL over selected text makes a link, pasting an image from the clipboard saves it in an `assets` folder next to the document and inserts the link, and the command Format Markdown Table tidies a table.

Zoom a tab with Ctrl+Plus, Ctrl+Minus or Ctrl+mouse wheel. Ctrl+0 returns to the zoom set in Settings. The zoom applies to every view of that tab.

Status bar: line and column, the view, the language, a word count, the encoding and the line ending. Use File > Reopen with Encoding, Tools > Encoding and Line Endings, or the Command Palette to reopen or save with a different one. Folio never changes them unless you ask.

## LaTeX

A `.tex` file's Rendered view is its compiled PDF. Folio compiles it with Tectonic when you open the view, when you save, and when
the file or a file it reads (an `\input`, `\include` or `.bib`) changes on disk, for example when an agent edits it. A project with
several files compiles from its main document (the one with `\documentclass`, or the one a `% !TEX root = main.tex` comment names).
Nothing is ever written next to your files: the PDF is kept in Folio's cache.

- **The first time**, Folio asks before downloading anything: "LaTeX needs the Tectonic engine (21 MB, downloaded once from GitHub)",
  with Download and Not now. The download shows its progress and can be cancelled. Not now keeps the document in Raw; the status
  bar says it is not compiled, and choosing Rendered or Split asks again. The first compile also downloads the TeX packages the
  document uses; the bar above the PDF counts them.
- **When the document changes**, the new PDF replaces the old one where you were reading: the same page, the same place on it (the
  last page if the document got shorter).
- **When a compile fails**, the last good PDF stays on screen, marked "Stale PDF", and the problems are listed below it: errors
  first, then warnings, each with its file and line. Press Enter on one, or click it, to go to that line in the source; a problem
  in another file of the project opens that file. Problems inside a LaTeX package are listed but cannot be opened.
- **Build** (or F5 in the PDF) compiles now. Ctrl+F finds text in the PDF; Ctrl+Plus, Ctrl+Minus and Ctrl+mouse wheel zoom it.
  The area around the pages follows Folio's light or dark theme; the pages look as the PDF was written.
- **File > Export > PDF** saves the compiled PDF exactly as it was made, and **File > Print** (Ctrl+Alt+P) prints it through
  the Windows print dialog, with the PDF's own pages (no added margins or headers). Both need an up-to-date PDF: if the
  document has not compiled yet, is compiling, or its last compile failed (the PDF shown is stale), Folio says so and does
  nothing. Show the document in Rendered or Split at least once so it compiles. If you have unsaved changes, Folio asks first:
  the PDF is made from the saved file, so save and let it compile to include them.
- **Jump between the source and the PDF** (SyncTeX). In the editor, **View > Jump to PDF** (Ctrl+Shift+J, also in the command
  palette) scrolls the PDF to the line the caret is on and marks it for a moment; a tab in Raw switches to Split first. In the
  PDF, **double-click** a word to move the editor to its line; a line in an \input or \include file opens that file in a tab.
  Only the project's own files are opened, never LaTeX's packages. If the source changed since the last compile (unsaved edits,
  a file changed on disk, or the last compile failed), the place is still shown, and the bar above the PDF says SyncTeX is out
  of date: the place may be a little off until the next compile.
- Links in the PDF to web pages open in your browser after you click them. Documents that need shell escape (for example the
  `minted` package) do not compile in Folio.

## Live reload and change banners

Folio watches every open file. When another program (often an AI agent) changes one, a banner appears under the tab bar. The banner never takes the keyboard focus. A tab in the background gets a marker, and its banner appears when you select it.

**If you have no unsaved edits**, by default Folio reloads the file by itself, keeps your place, and briefly highlights the changed lines in both views. A **What changed** button opens a diff of the previous text. In a Monitored tab (see Watch mode below), the banner says "Changed on disk" and offers Reload and Show changes instead.

**If you have unsaved edits**, Folio never reloads on its own. The banner offers:
- **Show changes**: a diff of the file on disk against your text.
- **Reload**: take the disk version and discard your edits. Folio asks you to confirm.
- **Keep mine**: keep your text. The tab then says it differs from disk, and saving asks before it overwrites.

**If the file is deleted or renamed**, the banner offers to keep the tab open as unsaved text or to close it. A file that disappears and comes back within a few seconds (a common way to save) counts as a change, not a deletion.

**Before every save Folio looks at the file on disk.** If another program changed it since you opened or last saved it, or the file cannot be read, Folio asks before it overwrites. Autosave never asks: it leaves the file alone and marks the tab, until you reload or save yourself. If another program writes the file at the very moment you save, your version is the one on disk, and a message tells you where the other version was kept: in Local History, or as a file in Folio's data folder (see [Where Folio keeps its files](#where-folio-keeps-its-files)).

**Undo can go back past an automatic reload.** Ctrl+Z then shows the text from before the other program's change. Saving that text would replace the other version, so Folio asks first, and autosave waits. Ctrl+Y (Redo) brings the newer text back.

When an agent writes many changes in a row, Folio reloads at most a few times a second and always ends on the final content.

![The banner when a file changed on disk and automatic reload is off](screenshots/guide/changed-banner-light.png)

After an automatic reload, the changed lines are tinted for a moment and a **What changed** bar appears at the top of the rendered page:

![Split view just after an agent rewrote three lines](screenshots/guide/agent-reload-highlight-light.png)

### Watch mode: Live, Monitored or Static

Each tab has its own watch mode:

- **Live**: changes on disk show up by themselves (the behaviour described above). This is the default.
- **Monitored**: Folio checks the file and tells you a newer version is on disk, but loads it only when you choose Reload. The banner appears as usual, and the tab also gets a small accent-coloured dot, which you can see while another tab is selected.
- **Static**: Folio does not check the file at all, so nothing is read, reported or reloaded. The tab can show text that is out of date. Saving still compares the file on disk first, as in every mode, and in a Static tab it also asks before it recreates a file that was deleted.

Charts in a Markdown document that read a data file next to it (`"data": {"url": "sales.csv"}`) follow that file in the same way. In a Live tab, only the charts that use the file are drawn again, and your place on the page stays. While the file is half written or being replaced, the old chart stays; if the data still cannot be read after about three seconds, the chart shows what is wrong, and it comes back when the file does. In a Monitored tab, or while you hold updates, the charts stay as they are, and the tooltip of the mode in the status bar says which data file changed. In a Static tab data files are not watched. Data from the web is loaded when the chart is drawn and not watched.

To set a tab's mode, right-click the tab and choose **Watch for changes**; or click the mode in the status bar (bottom right); or use **Changes > Watch This File**; or run "Watch for Changes: Live", "Monitored" or "Static" from the Command Palette. The change takes effect at once: going from Static to Monitored or Live checks the file immediately. Settings > Files > **New tabs watch files** sets the mode that new tabs start in, and the mode of each tab is restored after a restart.

A tab shows a small icon (a pause sign for Static, an eye for Monitored) when its mode is not the default for new tabs. The mode is also in the tab's accessible description and in the status bar item's name. The Activity panel shows the mode of the tab a changed file is open in.

If Folio cannot watch for changes, the status bar says **Not watching** instead of the mode, and its tooltip says why, for example that the network drive of this file does not answer. Folio keeps trying and shows what changed once it works again. When this concerns every file, a notice under the menu says so too.

### Hold updates while you read

When an agent keeps rewriting the file you are reading, choose **Changes > Hold Updates** (also in the Command Palette). The tab keeps the text it shows, and a bar below the page says whether a newer version is waiting. It also says how often the file changed, for example "at least 3 times": Folio joins writes that follow each other quickly, so there may have been more.

- **Resume updates** (or Hold Updates again) shows the newest version, with the usual change marks, and the tab follows the file again. If you have unsaved edits, your text stays and the bar offers the usual choices.
- **Reload** shows the newest version once; the hold goes on.
- **Show changes** compares the waiting version with the text you are reading.

While a tab is on hold, it has a pause sign and the status bar says **On hold**. Saving works as always: if the file changed, Folio asks before it overwrites, and autosave waits. Every version that Folio sees meanwhile goes into [local history](#local-history) if history is on. A LaTeX tab keeps its PDF, and an HTML page keeps the files it loaded. While you look at a tab on hold, Follow Changes does not switch to other files.

Hold Updates is for tabs in the Live mode; Monitored and Static tabs never change by themselves. Choosing a watch mode ends the hold, and it is not remembered after a restart.

### Growing log files and Follow End

When a file in a Live tab only grows (a log that a program keeps writing to), Folio adds just the new text at the end instead of reloading the whole file, and marks the new lines. Folio first checks that the earlier part of the file is byte for byte what the tab shows; if the file was rewritten, cut short or replaced (for example by log rotation), it is reloaded as usual. A tab with unsaved edits still gets the "changed on disk" notice, and a Monitored tab still waits for Reload.

**Changes > Follow End** keeps the end of the file in view while new lines arrive. It is on by default for `.log`, `.jsonl` and `.ndjson` files and off for other files; the choice is per tab and is not remembered after Folio restarts. Following stops while you scroll up to read earlier lines, and starts again when you scroll back to the end. A log opens scrolled to its end.

### Reading a log

`.log`, `.jsonl` and `.ndjson` files open as rows, one for each line, with the line number and the level (Error, Warning, Info, Debug, Trace) when Folio recognises one. New lines appear as the program writes them. When you scroll up, following pauses; **Following paused. Go to end** in the bar takes you back. Switch to Raw (Ctrl+1) to see or edit the text itself: the rows never change the file.

The bar at the top filters the rows. It says how many lines are shown ("12 of 3,400 lines"), and new lines that match keep coming in.

- **Filter lines** finds text anywhere in a line, in capitals or not. Ctrl+F goes there; F3 and Shift+F3 move through the matches.
- **All levels** narrows the rows to a level. A line without a level that follows an entry, such as a stack trace, belongs to that entry (it has an arrow). Other lines without a level are left out, and the bar says how many; choose **No level** to see them. Folio guesses levels from the start of each line, so it can be wrong.
- **Field** and **Value**, for `.jsonl` and `.ndjson` only, find lines by a field, such as `tool.name` and `read_file`. Leave Value empty to find every line that has the field.

In `.jsonl` files a row shows the time, the level and the message, or the whole line when it has no message. Click the triangle, or press Enter, to see all of the line's JSON laid out. Numbers and repeated fields are shown exactly as they are in the file. A line that is not valid JSON, such as one that is still being written, is shown as it is.

Long lines are cut in the row; the triangle opens them. Colour codes for terminals are left out. When a file has more than 500,000 lines, the rows show the last ones; the filter searches them all. A log larger than the preview limit (5 MB unless changed in Settings) opens in Raw.

Local history keeps at most one version every 5 minutes of a file that only grows (every earlier version is part of the later one, so no text is lost); the newest version is kept before the file is rewritten, cut or replaced, and when you close the tab.

### Reading a Jupyter notebook

An `.ipynb` file opens as its cells: text with formulas and diagrams, code in colour with its number, and the outputs below it. The view is read-only; Raw (Ctrl+1) shows the JSON of the file and lets you edit it.

- Folio runs nothing. Outputs that are scripts or widgets are left out, and the page says so where they were. Pictures from the internet follow the same rules as in Markdown.
- A long output shows its first 200 lines. **Show more** shows up to 2,000 more; the rest is in Raw.
- When a program writes the notebook, only the cells that changed are drawn again, and you keep your place. While the file is half written, the last good view stays, with a notice above it.
- The outline, export, print and comments do not work from this view.

### Looking at images

`.png`, `.jpg`, `.jpeg`, `.gif` and `.webp` files open as a picture. The bar shows the size in pixels, the format and the file size.

- **Fit** makes a large picture fit the pane; a small one stays at its own size. **Actual size** shows one pixel of the picture for each pixel of the page. Zoom with the buttons, Ctrl+Plus, Ctrl+Minus or Ctrl+mouse wheel; Ctrl+0 goes back. The arrow keys scroll.
- Grey squares show where the picture is transparent.
- When the file is written again, the new picture appears and your zoom and place stay. While the file is half written, the last whole picture stays, and a line says so.
- Folio never changes an image file. Save, Find, encodings, comments, local history and comparing are for text and are not available.
- Pictures above 100 million pixels or 64 MB are not shown, because they can use up the computer's memory. The page tells you the size.

An `.svg` file is text: Raw shows the source, Rendered the drawing, Split both, and the drawing follows while you type. Scripts in it never run and nothing it links to is loaded, so a drawing that needs other files or web fonts looks different here than in a browser.

### Change marks

After an automatic reload the places that changed stay marked, so you can see what an agent did even if you looked away. The mark is a light tint with a bar in the margin (an outline in Windows high contrast). A place where text was deleted shows a thin dashed line in the rendered view. It works in the raw and rendered views of Markdown and in CSV and TSV tables.

Choose how long marks stay in Settings > Files > Change marks:
- **Next change** (the default). Marks stay until the next outside change replaces them.
- **Until cleared.** Marks add up from one outside change to the next, and move with the text as you and agents edit around them, until you clear them.
- **Flash only.** A brief flash and nothing else: no marks stay, no count, nothing to step through.

Press **F8** to go to the next marked place and **Shift+F8** for the previous one. At the last place the next press wraps to the first. In the rendered view the marked block takes the keyboard focus, and a screen reader says "Changed outside Folio"; where text was deleted it says "Content removed here". **Esc** clears the marks (when nothing else in the view uses Esc first, for example a search bar). The **Changes** menu has the same commands: **Next Change**, **Previous Change** and **Clear Change Marks**; they are also in the Command Palette. To see the text from before the change, or put a part of it back, choose **Show What Changed** (see [Diff view](#diff-view)). F8 and Shift+F8 work while the document has the keyboard; with the menu or palette you can step from anywhere.

The status bar shows how many places are marked ("2 changes"), for the tab you are looking at. It is hidden when there are none, and in the flash-only mode. Typing in a marked place, undo, redo, Revert and closing the file remove marks; in the raw view any typing removes them all, while the rendered view keeps the marks you did not touch. In a diff or a Local History view F8 keeps its own meaning (the next difference). Marks are not saved: they are gone when you close the tab or Folio.

When you have unsaved edits and the file changes too, the banner is yellow and offers Reload, Show diff and Keep mine:

![The banner for a file that changed on disk while you have unsaved edits](screenshots/guide/diverged-banner-light.png)

When the file is deleted, the banner is red:

![The banner for a deleted file](screenshots/guide/deleted-banner-light.png)

## Diff view

**Show changes** opens a side-by-side diff (Monaco's diff editor): the disk version against your text. You can take a single change, or all of them. Each is an edit you can undo. Close the diff to go back to the document.

**Undo one change an agent made and keep the rest:** choose **Changes > Show What Changed** (also in the Command Palette). It compares the version before the last change from outside Folio (left) with your text (right), whether that change was a minute or a week ago, as long as [local history](#local-history) still has it.

1. Press **F8** or **Next change** to go to the change you do not want.
2. Choose **Revert change** (Alt+Enter) to put the earlier text back in that place, or **Revert all** (Alt+Shift+Enter) for every place.
3. Save when you are happy with it. Until then the file is not touched, and Ctrl+Z brings the agent's text back.

When there is nothing to show, the status bar says why, for example that no change from outside Folio is in the file's history yet. The command has no shortcut; you can give it one in Settings > Keyboard.

Sometimes the comparison is read-only and says so: when the tab cannot be edited, or when Folio is not certain how to read the earlier text (another or an unknown encoding). Text that you put back gets the line ending most lines of your document have; all other lines keep theirs.

**See everything since the last Git commit:** choose **Changes > Show Changes Since Last Commit**. It compares the file in the last commit (left) with your text (right) in the same view, with the same buttons. When there is nothing to show, the status bar says why. If only line endings differ, it says so instead of marking every line.

![The diff view: the file on disk on the left, your text on the right](screenshots/guide/diff-view-light.png)

## Local history

Folio keeps earlier versions of the files you have open, so you can see what an agent changed and put an earlier version back. It keeps a version:

- when a file is opened (only if it changed since the last version),
- each time another program, such as an agent, changes it, and
- each time you save it.

Versions are kept on this computer only, in Folio's data folder (see [Where Folio keeps its files](#where-folio-keeps-its-files)). History covers what Folio saw while it was running: a change made while Folio was closed, or one that was overwritten before Folio noticed it, is not in it.

**Open the History panel** with View > Local History (Ctrl+Alt+H), or "Local History" in the Command Palette. The panel opens to the right of the document and lists its versions, newest first. Each row says what happened ("Changed outside Folio" for another program, "Saved by you", "Opened", "Restored", "Deleted"), when (hover for the exact time), the size and how much it grew or shrank.

- **Select one version** to see it in place of the editor, read-only. Markdown, CSV and TSV versions are rendered; other files, HTML included, are shown as text.
- **Select two versions** (Ctrl+click, or Shift+arrow) to compare them side by side, the older on the left. F8 and Shift+F8 move between the changes; Esc closes the comparison. When two versions differ only in line endings or encoding, the panel says so.
- **Compare with current** compares the selected version with the text in the tab, saved or not. You can put single changes back with **Revert change**, as in the [diff view](#diff-view). **Compare with previous** compares it with the version before it. Enter in the list also compares with current.
- **Restore** puts the selected version into the tab as an unsaved change. Ctrl+Z undoes it, and the file changes only when you save. The text is the one you see in the preview. If the version has another encoding than the tab, Folio says how it was read. It asks first when it cannot tell which encoding is right, and when the tab's encoding cannot hold the text; then it offers to change the tab's encoding too. That save is listed as "Restored".
- **Clear this file's history** removes every version of this file, after asking. The file itself is not changed.

![Compare with current: the version from when the file was opened on the left, your text on the right](screenshots/m9/history-compare-light.png)

When local history is off, or a change was too large to keep (over 512 MB), the panel says so above the list.

**Settings > Files > Local history** turns history on or off and sets how long versions are kept (30 days), how many per file (200) and how much space all of them may use (1 GiB); the oldest go first. The same group shows the space used and the folder, and has **Clear history**, which removes all versions of all files after asking. Uninstalling Folio does not remove history; Clear history, or deleting the folder, does.

## Review comments

Say what should change in a document, right at the passage, and let an agent read it and answer. A comment is not part of the document: the file is never changed by it.

**Add a comment.** Select the passage and choose **Edit > Add Comment** (Ctrl+Shift+Y), or Add Comment in the right-click menu of the editor or of a rendered Markdown page. The Comments panel opens with the passage and a text box. Write the comment and press Ctrl+Enter or **Save comment**. In the editor the comment is about exactly what you selected; without a selection, about the line the caret is in. In the rendered view it is about the whole source lines you selected.

**The Comments panel** (View > Comments) lists the comments of the document in front, in the order of the text. Open ones come first; resolved ones are in a part of their own that you can open. Commented passages also have a small speech bubble beside them: click it, or press Enter on it in the rendered view, to see the comment in the panel.

![The Comments panel: three open comments, one with an agent's reply, and one whose passage changed](screenshots/m9/comments-panel-light.png)

Folio finds the passage again when the text around it moves. Each comment says where it is:

- **Line 12**: the passage is there.
- **Text changed**: the passage is not there any more, but the text around it is. This is normal after an agent did what you asked. The comment still shows the old passage.
- **Place not certain**: the passage occurs more than once, or much around it has changed. Check it before you rely on it.
- **Passage not found**: the comment stays in the list with its passage and has no Go to. If the text comes back, Folio finds it again.

What you can do with a comment: **Go to** shows the passage in the source. **Reply** adds to it (Ctrl+Enter saves). **Resolve** marks it as done, and **Reopen** takes that back. **Delete** removes it with its replies, after asking. The Up and Down keys go from comment to comment, Tab goes to its buttons, and Escape closes the panel. What you are writing stays when you switch tabs or close the panel, but not when you close the tab or Folio.

**An agent reads and answers them** through `folio mcp` (see [AI agents](#ai-agents-mcp)): it can list your comments, reply, and mark one as resolved. It cannot write, change, delete or reopen comments. Its reply appears in the panel, and the status bar says so, without taking your keyboard. The name in "Agent (name)" is what the agent's program calls itself; Folio cannot check it. **For an agent without `folio mcp`**, Edit > **Copy Open Comments** puts the open comments on the clipboard as text, with the file, the lines, the passage and the replies.

Good to know:

- Comments belong to the file's path. **Save As, renaming and moving do not carry them along**: they stay with the old path.
- A document needs a file first: save an untitled document before you comment on it. Files that usually hold secrets, such as `.env`, and files you left out of local history take no comments, because a comment keeps a copy of its passage.
- Comments are kept on this computer only, in `%LOCALAPPDATA%\Folio\Comments`, until you delete them. Any program that runs under your Windows account can read them there. **Settings > Files > Comments** has **Delete all comments**, which asks first and removes the comments of every file, resolved ones and replies included.

## Issue ids

Documents that agents write are full of issue ids such as `folio-d64.6`. Folio can say what they are. Choose a source under **Settings > Files > Issues**: the issue file in the repository, or [Eponine](#issue-lists-from-eponine). It is off to begin with.

Ids that Folio knows then have a dotted line in rendered Markdown and in notebooks. Point at one to see its title, its state and how old the list is; Escape closes the card. With the keyboard, press Tab in the page until the first id has a frame, then use the arrow keys, Home and End.

- **Issue file in the repository:** the list is the file `.beads/issues.jsonl` that the issue tracker [Beads](https://github.com/gastownhall/beads) keeps in a repository. Folio takes the nearest one in the folders above the document, up to the repository's own folder. It is as new as the last time Beads wrote it.
- Folio only reads that file. For it Folio starts no program and uses no network, and it does not read lists on network drives.
- The lines are never part of the document, a copy, a print or an export. Raw view does not show them yet.
- An id counts only as a word of its own, in upper and lower case exactly as in the list. Folio marks up to 2,000 places and 500 different ids in one document.

### Issue lists from Eponine

If you run an [Eponine](https://github.com/bbuehne/eponine) server that your issue tracker sends its lists to, Folio can read them from there. That also works for documents outside a repository.

1. Choose **Settings > Files > Issues > Eponine**.
2. Type your server's address and choose **Connect**. The address must start with `https://`.
3. Choose **Open page**, type the code that Folio shows and approve it on the server's page. Keep the Settings window open until it says **Connected**.

- **What Folio sends:** its key and the id of the project whose list it wants. It never sends your documents, their names, or which issues you look at. The server sees your IP address, like any web server.
- **The key** can only read issue lists. Windows encrypts it for your account, and it is not in `settings.json`.
- **Which list:** the one of the project the document is in, by the project id that Beads keeps in `.beads/metadata.json`. For documents in no such project, choose one under **List for documents without a project**.
- **How new:** Folio asks when it shows a document that needs a list, then every 10 minutes while one is shown. The card says how old the list is, and "Not updated since" when that is more than two hours.
- **Offline** the copy on this computer is used, for up to 30 days after the last successful check.
- **To stop:** choose another source, which deletes the copies and keeps the connection, or **Disconnect**, which also deletes the key from this computer. To end the key itself, delete it on your server's page of keys.

## Activity and Follow

When an agent writes several files in a folder, **View > Activity** (Ctrl+Shift+A) shows which ones, in what order. The Activity panel opens to the right of the document and lists every file under the open folder that changed since you opened it, newest first. A row has the file's name, its folder, what happened last (Created, Changed, Deleted, or Renamed from the old path), how many changes, when ("just now", "12 s ago"; the exact time is in the tooltip), its size and a mark when the file is open in a tab. A burst of writes to one file is one row whose count goes up. Folio reads no file for this list, and the list lasts for the session: closing the folder or Folio clears it (local history is what Folio keeps).

![The Activity panel after an agent created three files and rewrote the open one](screenshots/m9/activity-panel-light.png)

- **Open** opens the file, or **Go to tab** if it is already open. With a row selected, press Enter. Double-clicking the row does the same.
- **Show changes** (open files only; Ctrl+Enter on the row) shows the version before the newest outside write against the text in the tab, where you can put single changes back (see [Diff view](#diff-view)). A file that is not open says "Not open: open it to see its changes from the next write on", because Folio only keeps versions of files that are open. The panel's status line says when no outside write is in history yet.
- **Filter by name** narrows the list by file name or folder. Down arrow moves from the filter to the list; Escape clears the filter, and Escape again closes the panel. F6 includes the panel; it comes after the History and Comments panels.
- Files the folder tree hides (hidden files, ignored files while the tree leaves them out, `node_modules`, `.git`, build folders) are not listed. The panel keeps at most 1,000 files, dropping the oldest activity first. With no folder open it lists only changes to the files open in this window's tabs.

**Follow changes** (a switch in the panel and Changes > Follow Changes; off by default, one per window) shows the file an agent writes. While it is on, a write to a file under the folder selects that file's tab, or opens the file in a new tab when it is not open, and goes to the first changed place of the write (see [Change marks](#change-marks)). Follow never brings Folio to the front and never takes the keyboard from another program: it only changes which tab is shown in the window. It also waits for you:

- at most one switch every 2 seconds;
- no switch for 3 seconds after you scroll, type or change tabs in that window (a switch that was held back happens afterwards, to the newest file written meanwhile);
- a file open in another window is not switched to, and only files Folio knows how to open are opened (so build output does not open tabs). Logs, images and SVG drawings are not opened either; notebooks are.

Turning Follow off stops it at once. When Follow switches, the panel says "Following: opened a.md" or "Following: switched to a.md", and a screen reader is told once, politely. Opening a file this way also starts its local history, so its next change can be compared.

![Follow changes on: a file written by an agent opened in a new tab](screenshots/m9/activity-follow-light.png)

Both commands are in the Command Palette ("Activity", "Follow Changes"). Follow has no shortcut.

## Broken links and backlinks

**View > Problems and Backlinks** (Ctrl+Shift+M, or "Problems" in the Command Palette) checks the links between the Markdown and HTML files of the open folder. The panel opens right of the document area (after the Activity panel) and has two tabs.

**Problems** lists, by file and line:

- **Broken link**: a relative link to a file or folder that does not exist (`[guide](docs/guide.md)`, `<a href="../a.html">`).
- **Missing image**: an image that does not exist (`![logo](img/logo.png)`, `<img src>`, a video poster).
- **Missing anchor**: a `#fragment` that names no heading or id in the target, or in the same file (`[setup](guide.md#setup)`, `[top](#intro)`). Markdown headings get the same ids as in the rendered view (GitHub style: `## Café Über` is `#café-über`; a second `## Intro` is `#intro-1`); `#Setup` also finds a `setup` heading, and ids written in HTML (`<a id="x">`) count. In HTML files the id must match exactly.
- **Note** (letter case): the link works on Windows, but the file's name differs in upper and lower case (`readme.md` for `README.md`), so it would break on a case-sensitive system such as Linux or most web servers.

Enter or a double click on a row opens the file at the link (a file shown only rendered switches to Split, so you see the line). The list updates by itself as you or an agent save, create, rename or delete files; only the files that changed are read again. The row you selected stays selected, also when its line moves; if its problem is fixed, the next one is selected.

**Backlinks** lists the places in other files of the folder that link to the file in the active tab, with the line and its text; Enter opens one. It follows the tab you switch to. "Backlinks" in the Command Palette opens the panel on this tab.

What is checked and what is not:

- Links Folio would open itself: relative paths, with `../`, spaces written as `%20` or in `<angle brackets>`, and reference links (`[text][ref]`). Web addresses (`https:`, `http:`), `mailto:` and other schemes are never checked and never opened: Folio does not connect to the network for this. Links that start at a drive or root (`/docs/a.md`, `C:\a.md`) are not checked, and neither are the relative links of an HTML file that has a `<base>` element.
- The folder is read the way the tree shows it: `node_modules`, `.git`, `bin`, `obj` and anything your `.gitignore` excludes are not read, but a link to a file in them is fine when the file exists.
- The check reads files as saved on disk, not unsaved text in a tab. Nothing is read until you first open the panel; it reads each file with a short shared read, never keeping it open.
- Limits, said in the panel when reached: at most 100,000 files listed, 5,000 Markdown and HTML files checked, files up to 1 MB, 5,000 links per file (fewer when links are nested or repeated far beyond what people write), 5,000 problems shown.

Escape closes the panel. F6 includes it after the Activity panel.

## Edit menu

The Edit menu starts with **Undo**, **Redo**, **Cut**, **Copy**, **Paste** and **Select All**. They act where you are working:

- In a text box (the Command Palette, a find bar, Settings, Find in Files) they act on that box, as in any Windows program.
- In the source editor (Raw view, the left side of Split, the diff view) they act on the document. Paste inserts the text on the clipboard, with the document's line endings, and one Undo takes it back. With several cursors and as many lines on the clipboard, each cursor gets one line. Copy with nothing selected copies the whole line.
- In the rendered view of Markdown, Copy is Copy as Rich Text, and Select All selects the page. In the rendered view of CSV, TSV and logs, Copy copies the selected text. Undo, Redo, Cut and Paste are not available there: change the source instead.
- In the rendered view of an HTML document, Copy and Select All work on the page; the others are not available.
- In the PDF view of a LaTeX document they are not available yet.

Cut, Paste, Undo and Redo are not available for a read-only document, such as this guide. Undo and Redo are greyed out when there is nothing to undo or redo. The shortcuts (Ctrl+Z, Ctrl+Y, Ctrl+X, Ctrl+C, Ctrl+V, Ctrl+A) work as before in the editor, the views and text boxes; the menu shows them so you can find them. Edit > Paste pastes text only: to paste a picture into a Markdown document, use Ctrl+V in the editor.

## Find and Replace

**Find** (Ctrl+F, or Edit > Find) searches the open document in the view you are in.

- In the source editor (Raw view, the left side of Split, the diff view) it opens the editor's find widget.
- In the rendered view of Markdown, CSV and TSV it opens a find bar at the top right. It counts the matches ("3 of 12") and highlights them all. Enter and Shift+Enter move to the next and previous match; at the end they wrap to the start. **Match case** and **Whole word** narrow the search. Esc closes the bar and removes the highlights. When the file changes while the bar is open, the bar keeps your text and counts again.
- In the rendered view of a log it goes to the filter, which shows only the lines that match.
- In the rendered view of an HTML document it opens a find bar above the page, with the same buttons. It uses the browser's own search, so the page is not changed.

**Find Next** (F3) and **Find Previous** (Shift+F3) move through the matches. In Split view, Find acts on the side you last worked in.

**Replace** (Ctrl+H, or Edit > Replace) replaces in the source, in the editor's find widget. From the rendered view it switches to Split view first, and starts with the text in the find bar. Ctrl+Z undoes a replace; the file changes only when you save. Replace is not available for a read-only document; the menu item says why.

The rendered view's find bar does not search diagrams, the bodies of closed sections (`<details>`), or CSV rows and columns that are not shown yet. It counts at most 10,000 matches.

## Folders, Quick Open, Find in Files and outline

**Open a folder** with File > Open Folder, or `folio C:\path\to\folder`. A tree appears on the left. You can create files and folders, rename, move to the Recycle Bin, reveal in File Explorer, and filter to supported file types. The tree updates when files are created or deleted outside Folio. View > Sidebar hides it, and View > Folder Tree chooses which files the tree lists.

![The workspace tree](screenshots/guide/workspace-tree-light.png)

**Git status.** When a file is in a Git repository on this computer, the status bar says how the file on disk stands: **Git: modified**, **staged**, **untracked**, **ignored**, **conflict** or **no changes**. Its tooltip says more. The tree shows the same with a mark after the name:

| Mark | Meaning |
|---|---|
| M | Changed since the last commit, not staged |
| S | Staged: in the next commit |
| U | Untracked: Git does not know the file |
| D | Deleted |
| ! | Conflict |
| • | A folder with changes in it |

Folio only reads: it never writes to a repository, starts no program and downloads nothing, and Git need not be installed. Nothing is shown for a repository on a network drive, for one in a format Folio does not know, or for a file whose state only a filter program could tell. The tree has marks only when the folder you opened is in a repository. To turn it off, clear **Settings > Files > Git > Show Git status**; Show Changes Since Last Commit then does not read the repository either.

**Quick Open** (Ctrl+P) finds a file in the workspace by typing part of its name.

![Quick Open](screenshots/guide/quick-open-light.png)

**Find in Files** (Ctrl+Shift+F, or Edit > Find in Files) searches the text of every file in the folder. It supports plain text and regular expressions, include and exclude patterns, and groups results by file. Click a result to open the file at that line. It skips `node_modules`, `.git`, `bin` and `obj` (and the same for Quick Open), and follows `.gitignore`. Change the skipped folder names in **Settings > Files > Search**; a change applies to the next search and to Quick Open's file list a moment later, when it refreshes. Esc cancels a search, then closes the panel.

![Find in Files](screenshots/guide/find-in-files-light.png)

**Replace in Files** (Ctrl+Shift+H, or Edit > Replace in Files) adds a Replace box under the search box. Search first; the replace works on the results you see.

1. Type the replacement and choose **Replace...** (or press Enter in the Replace box). Folio shows every replacement: the old text struck through, the new text highlighted, and a check box for each file and each match, all ticked. "12 replacements in 4 files" counts what is ticked. Nothing is written yet. Space ticks or unticks the selected row; Enter on a match opens the file there.
2. Choose **Replace** to write the ticked replacements, or **Cancel** (Esc) to go back to the results.

Only the matched text changes. The file keeps its encoding, byte order mark, line endings and final newline exactly. A file that is open in a tab is changed in the tab, not on disk: the tab shows unsaved changes, and one Ctrl+Z in the tab undoes the whole replace. With a regular expression, `$1` or `${name}` put in what a group matched, and `$$` a dollar sign.

A file in the folder can be a link to a file somewhere else. Folio then shows where that file is and leaves it unticked. Tick it if you want to change it there.

Folio leaves a file alone, and says why, when it changed since the search (an agent may have rewritten it: search again), is read-only, cannot be saved exactly as it was read, looks binary, or is too large. If one file cannot be written, the others still are. The summary lists every file as changed, skipped or failed; Enter or a double click opens it.

**Undo Replace in Files** in the summary puts back the files the replace wrote, as they were byte for byte, as long as they have not changed again since; a file that changed is named and left as it is. It undoes the last replace only, and only until Folio closes. It does not change open tabs: use Ctrl+Z in each tab. So after a replace that changed only open tabs there is no such button. If a replace changed nothing, because every file was skipped for example, the one before it can still be undone, and the button says **Undo previous Replace in Files**.

![Replace in Files: the preview](screenshots/m8/replace-in-files-preview-light.png)

**Outline** (View > Outline) lists the headings of the active Markdown or HTML document, or the sections of a LaTeX document (`\part` down to `\subparagraph`, starred forms included; a `\section[short]{long}` shows the long title). Click one to move both views there. While the document changes, the list keeps your place and the keyboard. For LaTeX, a click moves the source editor; the PDF view does not follow yet.

![The outline of a Markdown document](screenshots/guide/outline-markdown-light.png)

## Tab colors

Right-click a tab and choose **Tab Color...**, or run "Tab Color..." from the Command Palette (Ctrl+Shift+P) for the active tab.

- **Apply to** shows the file's path, one button per level. It starts on the root of the git repository that holds the file (or the file's folder when there is none). Pick a folder to color every file inside it, or the file name to color that file only. "..." shows the folders above the repository, so a folder that holds several repositories can be colored too.
- A deeper level wins: a color on a folder inside the repository overrides the repository's color for the files in that folder, and a color on a file overrides both. Setting a color on a child never removes the parent's color. Levels that already have a color show it under their name.
- **Color** has None and eight colors. Hold **Alt**, or use the **1 | 2** button, for a second set of eight. None removes the color of the selected level only.
- **Apply** (Enter) saves the color; Escape closes the dialog. Left and Right move along the levels or the colors.

The color shows as a stripe under the tab, in every window. The tab's tooltip names the color and where it comes from, and screen readers hear the same. In Windows high contrast the stripe uses your highlight color, and the name tells colors apart. An untitled tab keeps its color until it is saved; it then becomes the new file's color. Renaming a file or folder in Folio's folder tree keeps its colors.

**Color tabs by repository automatically** (Settings > Appearance > Tabs, off by default) gives each git repository with open tabs its own color while Folio runs. These colors are not saved, so each start assigns them afresh; colors you set yourself always win. In the Tab Color dialog the repository shows its automatic color marked "automatic"; Apply there keeps it.

![The Tab Color dialog](screenshots/m8/tab-color-dialog-light.png)

![Tabs colored by repository](screenshots/m8/tab-colors-automatic-light.png)

## Export, print and copy

- **File > Export > PDF**: choose paper size, orientation and margins in Settings > Print and PDF. A print style sheet applies.
- **File > Export > HTML**: one self-contained file. Styles, fonts, images, math, diagrams and charts are inside it, so it opens anywhere without a network.
- **File > Print** (Ctrl+Alt+P) opens the Windows print dialog.
- **Copy as Rich Text** (Edit menu) copies the selected part of a rendered Markdown page so it pastes with its formatting into email or Word. Formulas, diagrams, charts and maps do not copy as pictures yet.
- In a rendered **HTML** document, Ctrl+C, Copy in the right-click menu and Copy as Rich Text all make the same clean copy: headings, lists, tables, links and pictures from the document's folder are kept; scripts, styles, frames, forms and anything from the internet are left out (a picture from the internet stays a link only when you allowed remote content for the document). Text you select in a box of the page is copied as plain text. Password boxes are never copied.

Print and PDF use a light theme by default, even when the document is shown dark. Change this in Settings > Print and PDF > Colours. An HTML page whose scripts run prints as the rendered view shows it; with scripts off, or from the Raw view, it prints without what its scripts draw. A LaTeX document exports and prints its compiled PDF as it is (see LaTeX above); the Print and PDF settings do not apply to it.

## Settings

Open Settings with Ctrl+Comma or Tools > Settings. Pages are on the left. The search box (Ctrl+F or Ctrl+E) finds a setting by name or description and shows matches from every page. Each changed setting has a mark and a reset button. "Changed only" lists settings that differ from the default. "Reset this page" restores a whole page after it shows you what will change. Esc clears the search, then closes the window. Settings apply at once. Folio stores them in `settings.json`; the link "Open settings.json" opens it. Edits you make to that file apply while Folio runs.

There are ten pages. This is the Appearance page:

![The Appearance page of the Settings window](screenshots/m8/settings-appearance-light.png)

| Page | What is on it |
|---|---|
| **Appearance** | Colour theme (System, Light or Dark; System follows Windows, including high contrast). Document zoom. Interface size. Follow the Windows text size. |
| **Files** | How new tabs watch their file (Live, Monitored or Static; see Watch mode). Save automatically (off by default) and its delay. Restore unsaved changes (hot exit). Open files in Raw, Rendered or Split. The large file limit above which live preview is off. Folders searches skip: the folder names Find in Files and Quick Open leave out (node_modules, .git, bin and obj to begin with); add, change or remove names, or reset to the four. Local history and its limits. Delete all comments. Show Git status. Explain issue ids, from the repository or from your Eponine server (off by default). |
| **Editor** | Word wrap, line numbers, font size, minimap. |
| **Preview** | Use my own preview stylesheet (see below). A pointer to the privacy settings. |
| **Privacy and security** | Markdown: load remote images and content. HTML: run scripts; let pages load remote content; the sites whose links open without asking. |
| **Print and PDF** | Paper size, orientation, margins, colours, background colours, header and footer. These apply to Export to PDF. Print uses the print dialog. |
| **Windows integration** | Offer Folio for Markdown, HTML, LaTeX, and text and config files in Open with, make Folio the default for Markdown, remind me when Folio is not the default, add `folio` to my PATH, and the File Explorer preview pane. Only in an installed copy. |
| **Connections** | Claude Code sessions, notifications from the Inbox, and whether other programs may ask to open files (off by default). |
| **Keyboard** | Every command with its shortcut (see below). |
| **Updates and about** | The version, Check for updates now, What's new in this version (the release notes in a read-only tab), check for updates when Folio starts, the settings file, and the keyboard shortcuts button (opens the Command Palette). |

When an update is offered, Release Notes opens what changed in a read-only tab and Release Page opens the GitHub release in your browser. After you choose Restart and Update or Install When Folio Closes, a bar under the menu shows the download's progress. Cancel download stops it: nothing is installed, and you can check again later. If the download fails, the bar and a message say so. After an update, Folio shows "What's new" once in a bar under the menu; the same notes are under Settings > Updates and about.

The search box finds settings from every page. "Changed only" lists what differs from the default:

![Searching the Settings window](screenshots/m8/settings-search-light.png)

![Settings, changed only](screenshots/m8/settings-changed-only-light.png)

In a narrow window the page list becomes a drop-down:

![The Settings window when it is narrow](screenshots/m8/settings-narrow-light.png)

**Change a keyboard shortcut.** Settings > Keyboard lists every command with its shortcut. Type part of a name, or a key such as Ctrl+S, to find one.

![The Keyboard page of the Settings window](screenshots/m9/settings-keyboard-light.png)

- **Change** (also Enter or a double click in the list) waits for the new keys. Press them, or Escape to cancel. If another command has them, Folio says which one; **Move it here** takes them from it.
- **Remove** (also Delete in the list) leaves the command without a shortcut. It stays in the menus and the Command Palette.
- **Reset** brings back the shortcut Folio comes with. **Reset all** does so for every command, after a question.

A shortcut needs Ctrl or Alt, or a function key. Folio refuses keys that Windows or text boxes need, and says so when a key does something in the editor that you would lose. Commands marked "Fixed", such as Copy and Paste, cannot be changed. The changes are in `settings.json` under `keyboard.shortcuts`; `"none"` means removed.

**Your own preview stylesheet.** Put CSS in a file named `preview.css` in `%APPDATA%\Folio`, then turn on Settings > Preview > Use my preview stylesheet. It applies to rendered Markdown.

**Links in HTML documents and LaTeX PDFs.** A link to a web site in a rendered HTML document or in the PDF of a LaTeX document does not open at once. Folio shows the site and the full address first, and you decide.

- **Open** opens it this time.
- **Always open links to** *site* also adds that exact site to a list, and later links to it open without a question. `http` and `https`, other ports and subdomains count as different sites. Only add sites you trust.
- **Cancel** (also Enter and Escape) opens nothing. Folio then ignores that document's links for 30 seconds, so a page cannot keep asking. If you click a link in that time, a line above the page says so.

Email links are asked about every time. The question names the recipients and says whether the link also fills in a subject or a message. See and change the list in Settings > Privacy and security > Links that open without asking. Links in Markdown documents open directly, as before.

**Remote content.** Markdown and HTML pages do not load images or other content from the web unless you allow it. If you do not allow it globally, a bar on the page lets you allow it for that one document. HTML scripts run by default, and a document can turn them off. That choice is not remembered after you close the tab.

## AI agents (MCP)

`folio mcp` lets an agent such as Claude Code show files in Folio, report rendering problems and, with your permission, see a tab. Add it with `claude mcp add folio -- folio mcp`. The agent can never edit or save a file through Folio, and Folio never takes your keyboard focus for it. It can also read your [review comments](#review-comments), answer them and mark them as resolved, also when Folio is not running.

**Screenshots ask you first.** The first time an agent session asks for a screenshot, a bar appears in your most recently active Folio window: "Claude session *name* asks to see screenshots of Folio's pages". Choose **Allow screenshots for this session** or **Deny**. The taskbar button flashes and the Inbox badge counts the question; the window does not come to the front. Your answer holds for that session only, until it disconnects; a new session asks again. **Allow** covers every file shown in Folio during that time, including files the session opens itself later. Without an answer within 60 seconds the screenshot is refused. The picture shows only the page of one tab, as it is on screen (at most 1568 pixels wide or high), and goes to the agent, which usually sends it to its model service. Folio does not restore a minimized window for a screenshot. Details: [docs/MCP.md](MCP.md).

**Answer Claude's questions in the Inbox.** With the folio-link mod, questions and tasks that Claude Code sessions queue in CC-Docket appear in Folio's Inbox, and your answers go back to the session. The mod is installed from a copy of Folio's repository, and Settings > Connections > Claude sessions lets it connect without asking each time. How to set it up: [connectors/folio-link](../connectors/folio-link/README.md).

**Open links and copy text from the Inbox.** Under an item's text the Inbox lists the web addresses that the text names, and the text that Claude put in backticks or in a code block to be pasted. An address is shown whole; click it, or press Enter or Space on it, to open it in your browser. Folio opens nothing until you do, and it does not ask first, because you can already read the whole address. **Copy** next to an address or a piece of text puts exactly what is shown on the clipboard and says "Copied". An address that looks wrong is left as plain text: one with a name before an `@` (`https://a.example@evil.example`), one that was cut short, one with letters that only look alike, and one that is longer than 2,048 characters. Text that holds characters you cannot see gets no Copy button. If an item has more than 20, the item says so and you can select the text above to copy the rest. Links and Copy also work for an item of an ended session or one Claude went ahead on, and never change your answer.

## Let another program open project files

A program you use, such as a project tracker, can ask Folio to open a file of a project. This is off by default. Turn it on in Settings > Connections > **Programs may ask to open files**. The program must support it.

The first time a program asks, a bar under the menu shows the name the program gives itself, the folder and the file. Folio cannot check that name. Look at the folder and the file, and choose:

- **No** (also Escape) opens nothing. Folio takes no further request for 30 seconds. No answer within 2 minutes counts as No.
- **Open only this file** opens it this time. The next request asks again.
- **Allow for this folder** opens it, and later files of that folder open without a question, whichever program asks. The folder is then on the list **Allowed folders** in Settings > Connections, where you can remove it.

The two opening buttons work a moment after the bar appears, so that a click meant for something else does not answer it. Folio does not come to the front; its taskbar button may flash. If you are working in Folio, the new tab opens behind the one you are in, and a line under the menu names it.

Only files of a project on this computer open this way: the folder must hold a `.git` or `.beads` entry. Files that usually hold secrets, such as `.env`, do not open. If a request is for something else, Folio says so in the bar. The program is never told what you chose or whether a file exists. An HTML document opened this way starts with its scripts off, and a LaTeX document opens as source and is not compiled until you choose Split or Rendered.

## File Explorer preview pane

Folio can show rendered Markdown in File Explorer's preview pane. It is off by default. Turn it on in Settings > Windows integration > Preview Markdown in the preview pane. In File Explorer press Alt+P to show the pane, then select an `.md` file. The preview is read-only. It follows Windows' light or dark mode (not Folio's theme), does not load remote content, and shows a message for very large or binary files. The preview runs in its own process. A pane that is already on screen does not change colour when Windows changes mode. Select another file to refresh it.

![The Explorer preview pane](screenshots/m7/explorer-preview-light.png)

## Make Folio the default app

Folio never changes your default apps without you asking.

1. Open Settings > Windows integration (Tools > Settings). On the first start after Setup, the notice under the menu has a **Windows integration** button that opens this page.
2. Turn on Markdown files, HTML files, LaTeX files (.tex), Text and config files (.txt, .log, .json, .yaml, .yml, .toml, .ini, .xml), or any mix. This registers Folio so Windows lists it. It also adds an Open with Folio entry to the right-click menu for files. On Windows 11 the entry is under "Show more options".
   Scripts and other files Windows runs (.bat, .cmd, .ps1, .vbs, .js, .reg), .rtf, .url, .svg, .env and key files are never registered; Folio still opens them from File > Open, drag and drop, or the command line.
3. Windows decides the default. Press the "Default app" button. Windows Settings opens on Folio's page, where you choose Folio for each file type.

Folders work the same way: turn on **Folders** and File Explorer offers "Open with Folio" when you right-click a folder, or the empty space inside a folder. The folder opens as the window's folder, with the folder tree and Find in Files. If a window already shows that folder, Folio brings that window forward instead of opening another. If the window in front already shows a different folder, the new folder opens in a new window.

Folio can remind you, once per start, when Markdown files open in another app. Turn that off with "Remind me when Folio is not the default". Uninstalling removes Folio's registrations.

![The Windows integration page of Settings](screenshots/m8/settings-integration-light.png)

## Accessibility

Folio has these controls for people who need larger text or other settings:

- **Interface size** (Settings > Appearance, 100% to 200%) scales menus, tabs, the sidebar and Folio's own windows.
- **Follow the Windows text size** (on by default) multiplies the interface size by the text size set in Windows Settings > Accessibility.
- **Document zoom** (also under Appearance) sets the size of documents in every view. Ctrl+Plus and Ctrl+Minus change one tab. Ctrl+0 resets it.
- **High contrast.** Folio follows Windows contrast themes, whatever its own theme setting is. Documents show white on black, or black on white when the contrast theme is a light one.
- **Reduced motion.** The highlight after a reload fades out. If Windows has animation turned off, the highlight appears without the fade.
- **Keyboard.** Every common command has a shortcut, and the Command Palette finds the rest. Controls have UI Automation names, and the change banners and status messages (search counts, progress, errors) are sent to screen readers without taking focus, and a folder that cannot be listed says so in its name in the folder tree. This has not been tried with a real screen reader yet.
- **Move between parts of the window: F6.** F6 moves the keyboard to the next part of the window, and Shift+F6 to the previous one. The order is: a notice at the top of the window, the folder tree (or Find in Files while it is open), the tab bar, the "changed on disk" banner, the What changed bar, the editor, the preview, the outline, the History panel, the Comments panel, and the Activity panel. Only the parts you can see count, and after the last part F6 starts again at the first. F6 works in the editor, the preview and the HTML view too. Both commands are also in the Window menu (Focus Next Region, Focus Previous Region).
- **Leave the editor with Tab: Ctrl+M first.** In the editor, Tab types a tab character. Press Ctrl+M to make Tab and Shift+Tab move the keyboard out of the editor instead (press Ctrl+M again to switch back). F6 always leaves the editor, whatever Ctrl+M is set to.

![The interface at 175%](screenshots/guide/interface-size-175-light.png)

What has not been checked: no one has run Folio with a real screen reader, under a real Windows high contrast theme, or tabbed through every screen with a keyboard only. An automated test of F6 and the Tab order with real keyboard focus runs only on the build server. Automated tests cover the structure (names, roles, high contrast colours in the rendered page). If you find a barrier, please report it.

## Where Folio keeps its files

| What | Where |
|---|---|
| Program (installed copy) | `%LOCALAPPDATA%\FolioApp` |
| Settings and `preview.css` | `%APPDATA%\Folio` |
| Session, recent files, tab colors, unsaved edits, logs, crash reports | `%LOCALAPPDATA%\Folio` |
| Local history (earlier versions of open files; kept when Folio is uninstalled) | `%LOCALAPPDATA%\Folio\History` |
| Review comments, each with a copy of its passage (kept when Folio is uninstalled) | `%LOCALAPPDATA%\Folio\Comments` |
| Versions another program wrote while Folio was saving the same file, when Local History does not have them (at most 100 files, 512 MB) | `%LOCALAPPDATA%\Folio\KeptVersions` |
| Web view cache | `%LOCALAPPDATA%\Folio\Cache` |
| Tectonic, its TeX packages and compiled PDFs (only after you agree to download it) | `%LOCALAPPDATA%\Folio\Cache\Tectonic` |

Folio writes your documents only when you save. If it crashes, a notice at the next start explains what was recovered. The notice can open the crash report or the log.

If only the page of a tab crashes, Folio loads it again and keeps your text. After three times within five minutes it stops, says so in place of the page and offers **Try again**. Save, Save As and Close still work there. For an HTML page, Reload and Disable scripts also start it again.

![The recovery notice after a crash](screenshots/m8/crash-recovery-notice-light.png)
