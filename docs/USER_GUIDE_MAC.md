# Folio for Mac: user guide

This guide explains how to use Folio on a Mac.

Contents: [Open files](#open-files) · [Views](#views) · [Tab colours](#tab-colours) · [LaTeX](#latex) · [When another program changes a file](#when-another-program-changes-a-file) · [Activity and Follow](#activity-and-follow) · [Local history](#local-history) · [Folders](#folders) · [Find and replace](#find-and-replace) · [Broken links and backlinks](#broken-links-and-backlinks) · [Review comments](#review-comments) · [Questions from Claude sessions](#questions-from-claude-sessions) · [Export, print and copy](#export-print-and-copy) · [Settings](#settings) · [Keyboard shortcuts](#keyboard-shortcuts) · [Where Folio keeps its files](#where-folio-keeps-its-files) · [What has not been tried yet](#what-has-not-been-tried-yet)

A **tab** is one open file. The **command palette** (Shift+Command+P) lists what the menus offer, with the keys: type part of a name, and press Return to run the command.

**Help > User Guide** (Shift+Command+Slash, the keys of the question mark) opens this guide. It is a copy you can read but not change. If macOS opens the search box of the Help menu instead, choose User Guide below it.

**Help > Getting Started** is a single page for a quick start.

This guide names the shortcuts Folio comes with. You can change them in the settings. The menus show the keys as signs: ⌘ is Command, ⇧ is Shift, ⌥ is Option and ⌃ is Control.

## Open files

- **File > Open File** (Command+O), or **File > Open Folder** for a whole folder.
- In Finder, Control-click a file and choose Open With.
- **File > Open Recent** lists the files and folders you used last. Clear Menu there empties the list and touches no file.

A file opens as a new tab in the window you used last. Opening a file that is already open shows its tab.

Folio opens text, Markdown, HTML, LaTeX, CSV, TSV, logs, notebooks, pictures, and code and data files.

A tab says "(edited)" while it has unsaved changes. Closing a tab or a window with unsaved changes asks whether to save. **Tab > Move Tab to New Window** and **Tab > Merge All Windows** move tabs between windows.

**Unsaved text comes back.** Folio keeps a copy of it about a second after you type. When you quit, Folio closes without asking, and the next start brings back your windows, tabs, views and unsaved text. To be asked instead, turn off Restore unsaved changes in the settings.

## Views

Most documents have three views. Change them with the buttons at the right end of the tab row, or in the View menu.

- **Raw** (Command+1) is the text editor.
- **Rendered** (Command+2) is the finished page. It is for reading: if you type there, a note at the foot of the page says so, and its **Go to Raw** button shows the text with the cursor in it. Escape hides the note. HTML pages and PDFs do not show it.
- **Split** (Command+3) shows both. The page follows while you type.

What the rendered view shows:

| File | Rendered view |
|---|---|
| Markdown | The page, with diagrams, math, charts and maps. A click on a task's checkbox changes the text. |
| HTML | The page as a browser shows it, with its scripts. |
| LaTeX | The compiled PDF. |
| CSV, TSV | A table. Click a column's heading to sort. A big table starts with its first 2,000 rows and says so. |
| `.log`, `.jsonl`, `.ndjson` | One row for each line. The bar at the top filters by text and by level. |
| `.ipynb` | The notebook's cells and their outputs. Folio runs nothing. |
| `.svg` | The drawing. |

Pictures (`.png`, `.jpg`, `.jpeg`, `.gif`, `.webp`) have only a picture view. Folio never changes a picture file.

**Nothing is loaded from the internet.** A picture or script that a document takes from a web site stays out, in every kind of document. There is no setting for this.

**HTML.** The bar above the page has Reload and Turn Scripts Off. Scripts run by default; you can change that in the settings.

**Links.** A link to a web site in a Markdown document opens in your browser. In an HTML page or a PDF Folio shows the address first and asks. With the keyboard in a rendered Markdown document, Option+Tab goes to the next link, check box or button, and Shift+Option+Tab to the one before. Tab alone skips links and buttons.

**Outline.** **View > Toggle Outline** (Control+Command+O) shows the headings of a Markdown or HTML document, or the sections of a LaTeX document, at the right of the text. A click goes to a heading. From the text, Option+Tab goes to the outline; there the arrow keys choose a heading and Return goes to it. For HTML and LaTeX Folio changes from Rendered to Split first.

**From one part of the window to the next.** **Window > Focus Next Region** (F6) and **Window > Focus Previous Region** (Shift+F6) move the keyboard between the folder or Find in Files, the text, the rendered view, the outline, the history, the comments, the activity, the problems and the Inbox. A blue frame or the cursor shows where it is; an HTML page and a PDF show none.

**Zoom.** Command+Plus and Command+Minus change the size in one tab, and Command+0 goes back.

**Markdown editing.** In the text, Command+B makes bold, Command+I italic, and Command+K a link. **Edit > Format Markdown Table** tidies the table you are in.

**The line at the bottom** says where the cursor is, how many words the document has, its encoding, its line endings and how Folio watches the file. **File > Reopen with Encoding**, **File > Save with Encoding**, **Edit > Convert Line Endings to LF** and **Edit > Convert Line Endings to CRLF** change these. Folio never changes them unless you ask.

## Tab colours

A colour under a tab shows at a glance what belongs together.

**Tab > Tab Color**, or a right click on a tab, opens a panel. Choose what gets the colour: a folder, for every file in it, or only this file. Then choose the colour and press Return. **None** takes the colour away.

A colour set closer to the file wins over one further up: a file can have its own colour in a folder that has another. Folio remembers the colours. They are kept in Folio's own folder, not in yours.

With the keyboard, Up and Down choose the place, and Left and Right the colour. Escape closes the panel.

**Color tabs by repository automatically**, on the Appearance page of the settings, gives the files of each Git project a colour of their own. These colours are given out anew with every start. A colour you set wins.

Hold the pointer over a tab to read the name of its colour and where it comes from.

## LaTeX

The rendered view of a `.tex` file is its PDF. Folio compiles the document when you open that view, when you save, and when the file or a file it reads changes. It writes nothing next to your files.

- **The first time**, Folio asks before it downloads the LaTeX engine, Tectonic. Not Now keeps the text. The first compile also downloads the packages that the document uses, so it takes longer than later ones.
- **When a compile fails**, the last good PDF stays and is marked as old. The problems are listed below it. Press one to go to its line.
- **Build** above the PDF compiles now.
- **View > Jump to PDF** (Shift+Command+J) shows the place of the cursor in the PDF. A double-click in the PDF goes to the text.
- Documents that need to run other programs (shell escape, as the `minted` package does) do not compile in Folio.

## When another program changes a file

Folio watches the files you have open.

**Without unsaved changes** Folio loads the new text by itself, keeps your place and marks what changed.

**With unsaved changes** Folio keeps your text and asks in a bar above it:

- **Show Changes** compares the file with your text.
- **Reload** takes the file's text and drops yours, after asking.
- **Keep Mine** keeps your text. Folio then asks before a save replaces the other version.

If the file was deleted, the bar offers to keep the text as an unsaved document or to close the tab.

Folio also compares before every save, and asks before it replaces a version you have not seen. If another program writes at the very moment you save, a message says where the other version was kept.

The **Changes** menu:

- **Changes > Watch for Changes: Live** is the way described above. With **Changes > Watch for Changes: Monitored** Folio tells you about a new version and waits for you to choose Reload. With **Changes > Watch for Changes: Static** it does not look at the file until you save.
- **Changes > Hold Updates** keeps the text you are reading while the file goes on changing. Resume shows the newest version.
- **Changes > Follow End** keeps the end of a growing file in view. It is on for logs. Scrolling up pauses it.
- **Changes > Next Change** (F8) and **Changes > Previous Change** (Shift+F8) go to the marked places. On many keyboards you also hold the fn key.
- **Changes > Clear Change Marks** removes the marks.
- **Changes > Show What Changed** compares the text from before the last change by another program with yours. **Revert change** puts one place back, and **Revert all** all of them. The file changes only when you save.

## Activity and Follow

When an AI agent or another program writes several files, **View > Activity** (Control+Command+A) shows which ones, at the right of the document. It lists the files of the open folder that changed since you opened it, the newest first. A row says what happened last, how often the file changed, when, and whether it is open in a tab. Without a folder it lists changes to the files in this window's tabs.

- **Open**, or **Go to tab** for a file that is already open: also with Return or a double-click on the row. One click only chooses the row.
- **Show Changes** (Command+Return) compares the text from before the last change by another program with yours. It is there for open files only, because Folio keeps versions only of files you open.
- **Filter by name** narrows the list to a part of a file name or folder. Down goes to the list. Escape clears the filter, and then closes the panel.
- Files that come with a new folder are listed from their next change on.
- Files that the sidebar hides are not listed. The list holds 1,000 files, and it is empty again when you close the folder or quit Folio.

**Changes > Follow Changes**, also a button in the panel, shows the file that is being written: Folio goes to its tab and scrolls to the first changed place, or opens the file in a new tab, at the top. It is off until you turn it on, for each window by itself.

Follow never brings Folio to the front. If you are typing in a panel, a search box or the settings, the keyboard stays there. If you were in the text, you are in the new file's text afterwards. It also waits for you:

- It changes files at most every 2 seconds, and not within 3 seconds after you scroll, type, click in the document or change tabs. Then it goes to the file written last.
- It does not leave a tab that is on hold, and does not go to a tab set to Static or to a file open in another window.
- It opens only files Folio knows, and no logs or pictures.

## Local history

Folio keeps earlier versions of the files you open: when you open one, when you save it, and each time another program changes it. It only knows what happened while Folio was running. The versions stay on this Mac.

**View > Local History** (Control+Command+H) lists them beside the document, the newest first.

- **Choose one version** to read it in place of the text. Choose two, with Command or Shift held down, to compare them.
- **Compare with Current** (or Return) compares the version with your text. **Compare with Previous** compares it with the version before it.
- **Restore** puts the version into the tab as an unsaved change. Command+Z takes it back, and the file changes only when you save.
- **Clear This File's History** removes the versions of this file, after asking.
- Escape closes the list. Tab goes to the text.

The settings say how long versions are kept, how many, and how much space they may use.

## Folders

**File > Open Folder** shows a folder in a sidebar. A double-click opens a file. **View > Toggle Sidebar** hides and shows it.

With the keyboard in the sidebar, the arrow keys move, Return opens, F2 renames, and Command+Delete moves a file to the Trash after asking.

The **Folder** menu makes files and folders, renames, deletes, shows a file in Finder and copies its path. It also chooses whether hidden files, ignored files and files Folio cannot show are listed.

**File > Go to File** (Command+P) finds a file of the folder by part of its name.

**Git status.** For a file in a Git repository on this Mac, the bottom line of the window says how the file on disk stands: **Git: modified**, **staged**, **untracked**, **ignored**, **conflict** or **no changes**. Point at the line for a whole sentence. The sidebar shows the same with a mark after the name:

| Mark | Meaning |
|---|---|
| **M** | Changed since the last commit, not staged |
| **S** | Staged: in the next commit |
| **U** | Untracked: Git does not know the file |
| **D** | Deleted |
| **!** | Conflict |
| **•** | A folder with changes in it |

**Changes > Show Changes Since Last Commit** compares the last commit with your text. **Revert change** puts one place back; the file changes only when you save.

Folio only reads: it writes nothing to a repository, starts no program and downloads nothing, and Git need not be installed. The sidebar has marks only when the folder you opened is in a repository. Nothing is shown for a repository on a network drive or in a format Folio does not know. To turn it off, use **Show Git status** in the settings under Files.

## Find and replace

- **Edit > Find** (Command+F) searches the document in the view you are in. In a log it goes to the filter.
- **Edit > Find Next** (Command+G) and **Edit > Find Previous** (Shift+Command+G) go through the matches.
- **Edit > Replace** (Option+Command+F) replaces in the text. From the rendered view it changes to Split first.

**Edit > Find in Files** (Shift+Command+F) searches the text of every file in the open folder. The panel takes the place of the sidebar until you close it.

- The search starts while you type; Return starts it at once. **Match Case**, **Whole Word** and **Regex** change what counts as a match.
- **Files to include** and **Files to exclude** take patterns with commas between them, such as `*.md, docs/**`.
- A double-click on a match, or Return, opens the file there. Tab goes from box to box and Down from a box to the matches. There the arrow keys move; Left and Right close and open a file's matches.
- Files that `.gitignore` names are left out, and so are the folders named in the settings under Files.
- Escape stops a running search, and then closes the panel.

**Edit > Replace in Files** (Shift+Command+H) adds a box for the new text. Search first: what is replaced are the matches you see.

1. Choose **Preview**, or press Return in the box. Folio lists every replacement, the old text struck through and the new text marked. Nothing is written yet. A click on a box, or Space, leaves a file or a replacement out.
2. Choose **Replace** to write what is ticked, or **Cancel** to go back.

Only the matched text changes. A file that is open in a tab is changed in the tab, not on disk: Command+Z there takes it back, and the file changes when you save. With a regular expression, `$1` or `${name}` puts in what a group matched, and `$$` a dollar sign.

Folio leaves a file alone, and says why, when it changed since the search, is read-only or locked, or cannot be saved exactly as it was read.

**Undo Replace in Files**, shown with the result, puts back the files as they were, except those that changed again since. It undoes the last replace only, and only until Folio is quit.

## Broken links and backlinks

**View > Problems** (Control+Command+M) checks the links between the Markdown and HTML files of the open folder and lists them at the right of the document:

- **Broken link**: the file or folder does not exist.
- **Missing image**: the picture does not exist.
- **Missing anchor**: the part after `#` names no heading and no id.
- **Note**: the link works here but not everywhere, for example because upper and lower case differ from the file's name.

A click on a row, or Return, opens the file at the link. A document in Rendered changes to Split, so that you see the line. The arrow keys move, Tab goes to the text and Escape closes the panel.

**View > Backlinks** lists the places in other files of the folder that link to the document you are in. The two buttons at the top of the panel change between the lists.

The lists follow when you or another program saves, renames or deletes files. Folio reads the files as they were saved, not unsaved text. Links to web sites are not checked, and Folio does not go online for this. Files that `.gitignore` names are not read, and neither are files over 1 MB.

When the window is too narrow for everything beside the text, the panel you opened first closes.

## Review comments

Say what should change in a document, right at the passage. A comment is not part of the document: the file is never changed by it.

**Edit > Add Comment** (Control+Command+Y) opens the Comments panel with the passage and a text box. It is also in the right-click menu of the editor and of a rendered Markdown page. In the editor the comment is about exactly what you selected; without a selection, about the line the cursor is in. In the rendered view it is about the whole lines you selected. Press Command+Return or **Save comment** to keep it.

**View > Comments** lists the comments of the document in front, in the order of the text. Resolved ones are at the end, behind a button. Commented passages have a small speech bubble beside them: click it to see the comment.

Folio finds the passage again when the text around it moves. Each comment says where it is:

- **Line 12**: the passage is there.
- **Text changed**: the passage is not there any more, but the text around it is. The comment still shows the old passage.
- **Place not certain**: the passage occurs more than once, or much around it has changed.
- **Passage not found**: the comment stays in the list. If the text comes back, Folio finds it again.

What you can do with a comment:

- **Go to** (or Return) shows the passage in the source.
- **Reply** adds to it. Command+Return saves the reply.
- **Resolve** marks it as done, and **Reopen** takes that back.
- **Delete** removes it with its replies, after asking.

The Up and Down keys go from comment to comment, Tab goes to the buttons, and Escape closes the panel. What you are writing stays when you change tabs or close the panel, but not when you close the tab or quit Folio.

**For an AI agent:** **Edit > Copy Open Comments** copies the open comments as text, with the file, the lines, the passage and the replies. Paste them into the agent's window.

- Comments belong to the place of the file. **Save As, renaming and moving do not take them along.**
- Save an untitled document before you comment on it. Files that usually hold secrets, such as `.env`, and files you left out of local history take no comments, because a comment keeps a copy of its passage.
- Comments stay on this Mac until you delete them. Any program you run can read them there. The settings have **Delete All Comments** under Files. It removes the comments of every file, after asking.

## Questions from Claude sessions

Claude Code sessions with the `folio-link` mod can show their questions and tasks in Folio, and your answers go back to the session. The mod is in the folder `connectors/folio-link` of Folio's repository, with a description of how to set it up.

**The first time, Folio asks you.** A bar at the top of the window you used last says "A Claude session asks to connect to Folio", with the name, the folder and the program that the session gives.

- **Allow this session** lets this one in until it disconnects.
- **Always allow Claude sessions** turns on **Claude sessions** in the settings, under Connections. Later sessions then connect without a question. Turning it off there ends every session.
- **Deny** refuses it. Two minutes without an answer do the same.

The bar never takes the keyboard, so what you type in a document answers nothing. Its buttons work a moment after it appears.

**View > Inbox** (Control+Command+I) shows what the sessions ask, at the right of the window. The number in the menu, in the panel and on Folio's icon in the Dock says how many items wait, and the bottom line of the window says it in words.

- Choose an answer, type one, or both. **Send** or Command+Return sends it. Return makes a new line.
- **Claude went ahead assuming** means that the session did not wait. You can still answer. Folio then asks whether to send it as a correction.
- Web addresses in an item are listed whole below its text. **Open in Browser** opens one; Folio opens none by itself. **Copy** copies an address, or a piece of text that is meant to be pasted.
- Tab goes to the boxes and buttons, the Up and Down keys go from item to item, and Return on an item goes to its box. Escape closes the panel. What you were writing stays until you quit Folio or the item is gone.
- **Show answered** lists your answers of the last 30 days. **Clear history** removes them, after asking.
- When a session has ended, its items can no longer be answered here. **Dismiss** takes it out of the list.

A session gets only what you choose or type, and only for its own items. It does not see your documents.

**Notifications** are off. Turn on **Inbox notifications** in the settings to see a notification, without a sound, when something urgent waits while you are in another app. Before the first one macOS asks whether Folio may show them. A click on a notification brings Folio to the front with the item. If you refuse, the panel works as before, but macOS may leave out the number on the Dock icon too. You can change it in the Mac's own settings, under Notifications.

## Export, print and copy

- **File > Export to HTML** writes one file with everything in it. It is there for Markdown and HTML.
- **File > Export to PDF** writes a PDF of a Markdown, HTML or LaTeX document. Paper size, orientation, margins and colours are in the settings. A LaTeX document is saved exactly as it was compiled.
- **File > Print** (Control+Command+P) opens the Mac's print panel.
- **Edit > Copy as Rich Text** copies the selected part of a rendered page with its formatting, for a mail or a text document.

## Settings

**Folio > Settings** (Command+Comma) opens the settings. A change applies at once. The search box finds a setting on any page. Changed settings have a Reset button.

| Page | What is on it |
|---|---|
| **Appearance** | Light, dark or as the Mac is set. The size of documents. Colours for the tabs of each Git project. |
| **Files** | How files are watched, change marks, saving by itself, restoring unsaved text, the view a file opens in, local history, deleting all comments, Git status, folders that Find in Files and Go to File leave out, and the limit for large files. |
| **Editor** | Word wrap, line numbers, font size, minimap. |
| **Preview** | Your own stylesheet for rendered Markdown and CSV. |
| **Privacy and security** | Scripts in HTML files, and the sites whose links open without asking. |
| **Print and PDF** | Paper size, orientation, margins, colours, header and footer. |
| **Connections** | Claude Code sessions, and notifications from the Inbox. |
| **Keyboard** | The commands and their shortcuts. |
| **About** | The version, and the settings file. |

**To change a shortcut**, choose a command on the Keyboard page, choose Change and press the new keys. Folio says so when another command has them.

**Your own stylesheet:** put CSS in `preview.css` in the folder `styles` of the settings folder (see below), and turn it on under Preview.

## Keyboard shortcuts

**Help > Keyboard Shortcuts** lists all commands that have one, with your own changes.

| Command | Keys |
|---|---|
| New File | Command+N |
| New Window | Shift+Command+N |
| Open File | Command+O |
| Go to File | Command+P |
| Save | Command+S |
| Save As | Shift+Command+S |
| Save All | Option+Command+S |
| Close Tab | Command+W |
| Close Window | Shift+Command+W |
| Copy Path | Shift+Command+C |
| Print | Control+Command+P |
| Undo | Command+Z |
| Redo | Shift+Command+Z |
| Find | Command+F |
| Find Next | Command+G |
| Find Previous | Shift+Command+G |
| Replace | Option+Command+F |
| Find in Files | Shift+Command+F |
| Replace in Files | Shift+Command+H |
| Show Command Palette | Shift+Command+P |
| Raw View | Command+1 |
| Rendered View | Command+2 |
| Split View | Command+3 |
| Cycle View Mode | Shift+Command+V |
| Jump to PDF | Shift+Command+J |
| Zoom In | Command+Plus |
| Zoom Out | Command+Minus |
| Reset Zoom | Command+0 |
| Toggle Outline | Control+Command+O |
| Local History | Control+Command+H |
| Add Comment | Control+Command+Y |
| Activity | Control+Command+A |
| Problems | Control+Command+M |
| Inbox | Control+Command+I |
| Next Change | F8 |
| Previous Change | Shift+F8 |
| Focus Next Region | F6 |
| Focus Previous Region | Shift+F6 |
| Next Tab | Control+Tab |
| Previous Tab | Control+Shift+Tab |
| Move Tab Left | Control+Command+Left |
| Move Tab Right | Control+Command+Right |
| Settings | Command+Comma |
| User Guide | Shift+Command+Slash |

## Where Folio keeps its files

| What | Where |
|---|---|
| Settings, your stylesheet, unsaved text, local history, comments, answers in the Inbox | `~/Library/Application Support/Folio` |
| Logs | `~/Library/Logs/Folio` |
| What Folio can make or download again, with the LaTeX engine and compiled PDFs | `~/Library/Caches/Folio` |

The `Library` folder is hidden. In Finder, choose Go > Go to Folder and type the path.

Folio changes your documents only when you save, or when you turned on saving by itself. Moving Folio to the Trash does not remove these folders.

If the page of a tab stops working, Folio loads it again and keeps your text. If that happens several times in a short time, Folio stops and offers **Try Again**. Save and Close still work.

## What has not been tried yet

Folio for Mac is new. Nobody has used it with VoiceOver, on a Mac with an Intel processor, or on a macOS older than 27, and nobody has printed on paper with it. Dictation has not been tried either.

Text from an input method (Chinese, Japanese, Korean) is not supported: the first word can arrive wrong.
