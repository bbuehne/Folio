# Getting started with Folio

Folio shows Markdown, HTML, LaTeX, CSV and text files, and lets you edit them. It is made for watching files that other programs change, such as AI agents that rewrite your notes, plans and code. When a file changes on disk, Folio shows the new version and marks what changed.

This page is read-only. Help > Getting Started opens it again at any time. For everything else, open the **User Guide** with **F1** or Help > User Guide.

## Open a file or a folder

- **File > Open File** (Ctrl+O) opens one or more files. Each file opens in its own tab.
- **File > Open Folder** shows a folder as a tree on the left. Click a file in the tree to open it.
- **Go to File** (Ctrl+P, in the View menu) finds a file in the open folder by typing part of its name.
- You can also drag files onto Folio, or run `folio notes.md` in a terminal if you added `folio` to your PATH (see Settings below).

## Choose a view

Each tab has three views. Use the View menu or the buttons at the right end of the tab row:

- **Raw** (Ctrl+1): the text, in an editor.
- **Rendered** (Ctrl+2): the finished page, with diagrams, math and tables.
- **Split** (Ctrl+3): both side by side.

## Decide how a tab watches its file

The **Changes** menu holds everything about changes that other programs make. Changes > **Watch This File** has three choices for the tab you are looking at:

- **Live**: changes on disk show up by themselves. This is the default.
- **Monitored**: Folio tells you a newer version is on disk, and loads it only when you choose Reload.
- **Static**: Folio does not check the file at all.

You can also click the watch mode in the status bar at the bottom right, or right-click the tab.

## See what changed

After a file changes on disk, the places that changed stay marked.

- Press **F8** for the next change and **Shift+F8** for the previous one. **Esc** clears the marks.
- The same commands are in the Changes menu: Next Change, Previous Change and Clear Change Marks.
- **Local History** (Ctrl+Alt+H, in the View menu) lists earlier versions of the file, so you can compare them or bring one back.

## Follow an agent at work

When an agent writes several files in a folder:

- **Activity** (Ctrl+Shift+A, in the View menu) lists every file under the open folder that changed, newest first.
- **Follow Changes** (in the Changes menu) shows each file as it is written: Folio selects its tab, or opens it, and goes to the first change. It never brings Folio to the front.
- **Problems and Backlinks** (Ctrl+Shift+M, in the View menu) lists links between your files that are broken.

## Tell an agent what to change

Select a passage and choose Edit > **Add Comment** (Ctrl+Shift+Y). The comment is kept beside the document, not in it. An agent with `folio mcp` can read it, answer and mark it as resolved; for another one use Edit > **Copy Open Comments**. **Comments** in the View menu lists them.

## Copy into email or Word

Select part of a rendered Markdown page and choose Edit > **Copy as Rich Text**. It pastes with its headings, lists and tables.

## Settings

**Tools > Settings** (Ctrl+,) has every setting. Folio was installed for your Windows account only, and Setup did not change your file associations or your PATH. To make Folio open Markdown, HTML or other files when you double-click them, or to add the `folio` command to your PATH, open **Windows integration** in Settings.

## Find any command

**Tools > Command Palette** (Ctrl+Shift+P) lists every command. Type part of a name to find it. **Help > Keyboard Shortcuts** lists only the commands that have a shortcut. To change one, open **Settings > Keyboard**.
