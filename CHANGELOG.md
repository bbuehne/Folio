# Changelog

All notable changes to Folio are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow [Semantic Versioning](https://semver.org/).

Folio was built in nine milestones, M0 to M8. The 0.9.0 entry below sums them up. For the detail of each one (what was built, deferred and found broken, with the reasons) see [docs/PROGRESS.md](docs/PROGRESS.md).

## [Unreleased]

### Fixed
- A letter typed in the moment a new tab takes the keyboard gets lost less often. This was already rare, and it can still happen. (folio-6220)
- On a very busy computer, letters typed right after the shortcut for New File, Go to File or the command palette no longer end up in the document you are leaving. (folio-id3t)

## [0.14.0] - 2026-12-31

### Added
- When you type in the rendered view, a short note now says that it is for reading, with a button that goes to Raw. Before, nothing happened. HTML pages and PDFs do not show it. (folio-u9nm)

### Fixed
- The right-click menu, the find box and the hints of the raw text and the comparison have round corners and a clear edge again: a border, and a shadow outside high contrast. (folio-kgc.41)
- The button that shows the outline has its icon in Windows high contrast. Before, the button was empty. (folio-744v)
- After Dismiss in the What changed bar, the arrow keys go on scrolling the rendered page. (folio-u9nm)
- When you make a file read-only, or writable again, in File Explorer and go back to Folio, its tab follows at once. Before, you had to switch tabs first. (folio-kgc.56)

## [0.13.7] - 2026-12-29

### Fixed
- The right-click menu of the editor has its colours back. In dark it was black on dark grey, in high contrast it could not be seen, and in light the text showed through. (folio-kgc.41)
- When a LaTeX document is compiled again while you read its PDF, the keyboard stays in the PDF, so Page Down goes on working. The first PDF gets the keyboard too when you open the document in the rendered view. Before, you had to click into the PDF each time. (folio-kgc.34)
- When Folio is ended by force, for example from Task Manager, while it compiles a LaTeX document, the compile now ends too. (folio-swex)
- Replace in Files now says when a file in the folder is a link to a file somewhere else, and leaves it unticked until you choose it. (folio-sjq7)
- Holding down Alt+Shift+O shows or hides the outline once instead of flipping it back and forth. (folio-kgc.37)
- User guide: the part about broken links and backlinks shows its examples and folder names again. Some letters and all code marks were missing. (folio-3jda)
- Opening a file at a line, for example from Find in Files, now always shows that line in Split view. Sometimes the text stopped part of the way. The same goes for the first change when Folio follows changes. (folio-t17i)
- Delete All Comments in Settings also clears the last message in an open Comments panel, for example "Comment added." (folio-77lz)
- On a very busy computer, a run of letters typed right after New File, or after choosing a file in Go to File, is no longer lost. (folio-1eob)
- A Folio that git, a Claude session or a display command starts in the background now begins like one from the Start menu. Before, it kept settings of the terminal or session that started it, also after that had ended. (folio-9pbd)

## [0.13.6] - 2026-12-28

### Fixed
- Letters typed while a new tab is still opening are kept and entered in it. Before, some of them were lost. (folio-uli7)
- Letters typed right after the shortcut for New File, Go to File or the command palette, or after choosing a file in Go to File, no longer end up in the document you are leaving. They go into the new tab, the search box or the chosen file. (folio-uli7)
- After a rename or Save As, a screen reader reads the document's new name in the editor, and an HTML export gets it as its title. Before, both kept the old name until the document was opened again. (folio-529q)

## [0.13.5] - 2026-12-27

### Changed
- Opening a file that is already open in another window now brings that window to the front. (folio-kgc.21)

### Fixed
- Text typed after New File, or after opening a file from Go to File, now goes into the new tab. Before, it went into the document you had just left until you clicked into the new one. (folio-uli7)
- The comments of a file are no longer reported as unreadable while several programs change them in a row. (folio-8uab)

## [0.13.4] - 2026-12-25

### Changed
- Code blocks use newer colouring rules for C#, CSS, Dart, diff, Erlang, Go, Java, LaTeX, log files, PHP and Rust. (folio-yq7y)
- Diagrams are drawn with Mermaid 13. Flowcharts, state and entity diagrams have right-angled connectors and boxed labels, and drawing is faster. The `neo` look has no effect any more. (folio-s4h)

### Fixed
- The arrow and connecting lines of a timeline diagram now show in high contrast. (folio-s4h)
- A finished task in a Gantt chart is now readable in the dark theme. (folio-s4h)
- The circle for "zero or more" in an entity diagram is no longer a white dot in the dark theme. (folio-0im0)
- A diagram with math in a label is now drawn, with the math as you typed it. Before, you saw only an error. (folio-s4h)
- An error message about a diagram now names the right line when a setting before it takes several lines. (folio-s4h)

## [0.13.3] - 2026-12-24

### Fixed
- A changed setting is no longer refused when another program, such as a virus scanner, holds the settings file for a moment. The same goes for reading the answers kept by the Inbox, a stored key and the copy for undoing Replace in Files. (folio-ij6)

## [0.13.2] - 2026-12-24

### Fixed
- The comments of a file no longer disappear for a moment while another program saves them. (folio-08xs)
- The folder tree no longer misses a file that was added or removed right after you opened a large folder. (folio-o942)
- In Split view the preview now stays exactly where you scrolled it, also when the file changes. Before, the editor could push it back a little. (folio-w6kt)
- The Git status of a folder also lists its deleted files when the letter case of the folder's name has changed since the last commit. (folio-kgc.19)
- Local history no longer misses a version when another program, such as a virus scanner, holds one of its files for a moment. (folio-1s8x)

## [0.13.1] - 2026-12-23

### Fixed
- Grey text in the light theme is darker and easier to read: descriptions in Settings, the status bar, the panels. (folio-n6bs)
- An image tab no longer shows an empty yellow bar above the picture. (folio-n6bs)
- The button that shows the outline is easier to see. (folio-n6bs)
- Comments, Git status and chart data no longer miss a change made while Folio could not yet read their folder, for example because it was just being created. (folio-k9bd)

## [0.13.0] - 2026-12-23

### Added
- **Issue ids can be explained from your own Eponine server**, also in documents outside a repository and offline. Choose Settings > Files > Issues > **Eponine**, type your server's address and approve the code Folio shows on the server's page. The key can only read issue lists; Windows encrypts it for your account. Off by default. Switching it off deletes the lists from this computer. (folio-7f1.2, ADR 0882)
- **Another program can ask Folio to open a file of your project.** It is off by default: Settings > Connections > **Programs may ask to open files**. The first time, a bar in Folio's window names the program, the folder and the file, and you choose **No**, **Open only this file** or **Allow for this folder**. Folio never comes to the front for it and never tells the program what you chose or whether the file exists. An HTML document opened this way starts with its scripts off. The allowed folders are listed in the same place, where you can remove them. For the makers of such programs: `folio --ask-open`, described in ADR 0881. (folio-15c4, ADR 0881)

## [0.12.0] - 2026-12-23

### Added
- **You can comment on a passage, and an agent can read and answer.** Select text and choose Edit > **Add Comment** (Ctrl+Shift+Y), or use the right-click menu. The new **Comments** panel (View menu) lists the document's comments with Go to, Reply, Resolve and Delete, and commented passages have a small mark in the text. The comment follows its passage when the text around it changes, and says so when the passage itself was changed or is gone. The document is never altered. (folio-d64.6, ADR 0869)
- **An agent connected through `folio mcp` can list your comments, reply and mark them as resolved**, also when Folio is closed. Its reply appears in the panel at once. For other agents, Edit > **Copy Open Comments** puts them on the clipboard as text. (folio-d64.6, ADR 0869)
- **Settings > Files > Comments deletes all comments.** They are kept on this computer only and stay with the file's path: Save As and renaming do not carry them along. (folio-d64.6, ADR 0869)
- **You can hold updates while you read.** Changes > **Hold Updates** keeps the text of a tab as it is while an agent goes on writing the file. A bar below the page says that a newer version is waiting and how often the file changed at least. **Resume updates** shows the newest version with the usual change marks. Your unsaved edits are as safe as before: Folio tells you at once when the file changed, and a save asks before it overwrites. Agents that ask Folio about the tab are told that it shows an older version. (folio-d64.4, ADR 0872)
- **A chart in a Markdown document follows its data file.** When a program rewrites the CSV or JSON file a chart reads, Folio draws that chart again. The rest of the page and your place in it stay as they are. A file that is only half written does not show as an error. A Monitored tab and a tab on hold keep the charts as they are; the tooltip of the watch mode in the status bar says that chart data changed. (folio-dw5, ADR 0310)
- **Folio shows how a file stands against Git.** The status bar says "Git: modified", "staged", "untracked", "ignored", "conflict" or "no changes" for the open file, and the folder tree marks files with a letter (M, S, U, D or !) and folders that hold changes with a dot. It follows what agents write and commit. A file that differs only in line endings counts as unchanged. Folio reads the repository's files itself: it needs no Git, starts no program, uses no network and writes nothing. Turn it off in **Settings > Files > Git**. (folio-d64.7, ADR 0873)
- **Changes > Show Changes Since Last Commit** compares your text with the file in the last commit, in the view of Show What Changed, so you can put single changes back. (folio-d64.7, ADR 0873)
- **Logs open as rows you can filter, and follow the end as they grow.** `.log`, `.jsonl` and `.ndjson` files show one row for each line, with its level. Filter by text, by level, and in JSON lines by a field and its value; the bar says how many lines are shown, and new lines keep coming in. Scroll up and the view stays where you are. A JSON line opens to its full content, with numbers exactly as they are in the file. Raw shows the text as before, and Settings > Files > Open files in applies to logs too. (folio-d64.8, ADR 0874)
- **Agents can show you a log through `folio mcp`.** Folio refused `.log` files before. (folio-d64.8, ADR 0874)
- **Jupyter notebooks open as cells.** An `.ipynb` file shows its text with formulas and diagrams, its code in colour, and its outputs: text, errors, tables, pictures and formulas. Folio runs nothing in a notebook; where an output is a script or a widget, the page says that it was left out. When an agent writes the notebook, only the changed cells are drawn again and your place stays. Raw shows the JSON. Follow Changes opens notebooks too. (folio-d64.9, ADR 0875)
- **Images open in Folio.** `.png`, `.jpg`, `.jpeg`, `.gif` and `.webp` files show with their size in pixels, Fit and Actual size, zoom, and squares behind transparent parts. A file that is written again is shown at once; while it is half written, the last whole picture stays. Folio never changes an image. Pictures above 100 million pixels or 64 MB are not loaded, and the page says so. (folio-d64.9, ADR 0875)
- **SVG files show their drawing beside the source.** Edit the text and the drawing follows. Scripts in an SVG never run, and nothing it links to is loaded. (folio-d64.9, ADR 0875)
- **More code files open in colour**, among them Go, Rust, Java, C and C++. (folio-d64.9, ADR 0875)
- **Agents can show you notebooks and images through `folio mcp`.** (folio-d64.9, ADR 0875)
- **Folio explains issue ids in documents.** Choose **Settings > Files > Issues > Issue file in the repository**, and ids such as `folio-d64.6` in rendered Markdown and notebooks get a dotted line when the repository's `.beads/issues.jsonl` has them. Point at one, or press Tab and the arrow keys, to see the issue's title and state. The document, copies, prints and exports stay as they are, and nothing is sent anywhere. Off by default. (folio-7f1.1, ADR 0880)
- **You can move the divider in Split view of HTML and LaTeX files.** Drag it, or press Tab to reach it and use the arrow keys; Enter puts it back in the middle. The two sides always had half the width each. (folio-7kw.10, ADR 0877)
- **Maps show the land.** A GeoJSON or TopoJSON map that is at least three degrees wide or high has coastlines under its shapes. The outline ships with Folio; nothing is loaded from the internet. (folio-fms, ADR 0878)
- **Documents have a light high contrast theme.** With a light Windows contrast theme, documents show black on white; they were white on black in a light window. The Explorer preview does the same. (folio-1zp, ADR 0879)

### Fixed
- **A map shape that crosses longitude 180 is drawn as one shape.** It was a strip across the whole map. Halves that a file has cut at that line stand together again, and a map of the whole world continues the shape at its other edge. (folio-56l, ADR 0876)
- **Open documents follow a Windows contrast theme or accent colour at once.** They kept the old look until light or dark changed too. (folio-1zp, ADR 0879)
- **Folio offers to load remote content when only a chart needs it.** The bar with "Load for this document" appeared only when a remote picture was left out. (folio-s58, ADR 0234)
- **A chart that could not load its data is drawn once it may.** After Save As, or after you loaded remote content, a chart that showed an error stayed that way until you edited it or opened the document again. (folio-azv, ADR 0310)
- **A long question in a language such as Chinese or Japanese no longer ends a session's connection to the Inbox.** Its text now reaches Folio as it is; a message that is still too long is refused on its own, and the session stays connected. (folio-0pk, ADR 0867)
- **An answer in the Inbox that is too long says so.** It said that the answer held characters that cannot be sent. (folio-gml, ADR 0844)
- **Local history keeps a version of a growing file that was cut back and written again within seconds.** Only the later version was kept. (folio-flg, ADR 0846)

## [0.11.0] - 2026-12-22

### Added
- **The Inbox shows web addresses as links and has Copy buttons.** Under the text of a question or task, each web address is listed in full and opens in your browser when you click it or press Enter; nothing opens by itself. **Copy** puts an address, or text that Claude marked to be pasted (in backticks or a code block), on the clipboard exactly as shown. An address that could pass for another site, such as one with a name before an `@`, one cut short or one with look-alike letters, is not made a link. (folio-zsd, ADR 0844)
- **You can undo one change an agent made and keep the rest, at any time.** Changes > **Show What Changed** compares your text with the version before the last change from outside Folio, also hours later. **Revert change** puts one place back and **Revert all** every place; Ctrl+Z undoes it, and the file changes only when you save. **Compare with current** in the History panel and **Show changes** in the Activity panel now open the same view. It is read-only, and says why, when the tab cannot be edited or Folio is not certain how to read the earlier text. (folio-d64.5, ADR 0868)

### Fixed
- **A diff is visible in HTML and LaTeX tabs in the Rendered view.** Show changes and Show diff opened it behind the rendered page. (folio-d64.5, ADR 0868)
- **Long lines wrap on both sides of a diff.** The left side cut them off at the middle of the view. (folio-d64.5, ADR 0868)
- **Taking a change from a diff leaves the line endings of other lines alone.** In a file that mixes line endings, putting removed lines back could change the ending of the line above them, and Accept all or Revert all with 1,000 changes or more could change those in between. (folio-d64.5, ADR 0868)
- **The count at the top of the Inbox is a small badge again.** It was stretched across the whole header. (folio-zsd)

## [0.10.0] - 2026-12-22

### Added
- **folio-link, a Claude Code mod for the Inbox.** It shows the questions and tasks that a session queues in CC-Docket in Folio's Inbox, and brings your answers back to the session. It is installed from a copy of the repository, not with Folio: see [connectors/folio-link](connectors/folio-link/README.md). (folio-ltg.7, ADR 0867)
- **`folio bridge --no-start`** connects to a running Folio only, and never starts one. (folio-ltg.7, ADR 0840)

## [0.9.17] - 2026-12-22

### Added
- **You can change keyboard shortcuts.** Settings > Keyboard lists every command. Search by name or by key, then choose Change and press the new keys, or remove or reset a shortcut. If the key belongs to another command, Folio says which one and asks. Changes work at once in every window and open tab, and menus and tooltips show the new keys. Keys that would get in the way of typing or of Windows are refused with the reason. (folio-cb6, ADR 0866)

### Changed
- **`settings.json` is easier to read.** Folio writes characters such as `+` and letters with accents as they are, not as codes like `\u002B`. (folio-cb6, ADR 0866)

### Fixed
- **The first Markdown document appears with less delay when its headings or bold text contain emoji or non-Latin text.** The fonts for these are now loaded while the preview is idle, not when the text is first shown. (folio-3h5, ADR 0807)
- **Code keeps its colours when the PC is very busy.** A line could be left partly uncoloured when highlighting it had to wait for more than half a second; it now gets three seconds. (folio-0rg, ADR 0264)

## [0.9.16] - 2026-12-22

### Fixed
- **Status messages are read by a screen reader.** Search counts, replace progress, History, Activity, Problems and Inbox status lines, Quick Open and Command Palette status, and error messages in Settings and in dialogs were marked as announcements but WPF never sent them, so a screen reader stayed silent. They now go through one mechanism that reads a message when it changes or appears, once when it changes quickly. Not yet tried with Narrator or NVDA. (folio-927.1, ADR 0860)
- **A folder that cannot be listed says so to a screen reader.** The row's name in the folder tree now carries the same message as the warning icon and tooltip. (folio-927.2, ADR 0860)
- **Undo Replace in Files undoes the latest replace only.** After a replace that changed only open tabs, the button could put back files from an older replace. Now it is not shown then; use Ctrl+Z in the tab. A replace that changed nothing no longer takes away the undo of the one before it, and the button then says "Undo previous Replace in Files". (folio-927.3, ADR 0825)
- **The folder tree stays calm in big folders.** When a program saves through a temporary file, only that one row comes and goes. Before, every row after it was moved too, thousands of updates in a large folder. (folio-927.4, ADR 0861)
- **Problems, Backlinks, the LaTeX problems and the Outline keep your place while a file is being written.** The selected row, the keyboard and the scroll position stay, also when lines move. If the selected problem is fixed, the next one is selected. (folio-927.5, ADR 0861)
- **The preview recovers when a document takes far too long to show.** It now says so instead of waiting without end, the text stays as it is, and the preview tries again when the document changes. Export and print say so too. (folio-927.6, ADR 0862)
- **CSV and TSV tables with very many columns stay responsive**, also when only one broken line is that long. The first 1,000 columns are shown, the line above the table says how many there are, and a button shows more. Tables of more than 100 columns start with fewer rows; "Show more" adds them. (folio-927.7, ADR 0863)
- **Documents with many diagrams or charts show all of them.** The time limit of a diagram now counts only its own drawing, not the time it waits for the ones before it. This also holds for export and print. Diagrams of a document you have left no longer hold up the next one. (folio-927.8, ADR 0864)
- **A page that keeps crashing no longer reloads for ever.** The editor, the HTML view and the PDF view try again up to three times within five minutes, then say what happened and offer **Try again**. Your text, unsaved changes included, stays in Folio, and Save, Save As and Close work at once in the meantime. Tabs in the background load again when you show them. (folio-927.9, ADR 0865)
- **A running Folio stays reachable for new launches** when Windows is short of resources for a moment. It tries again until it can take the next launch; before, opening a file from Explorer or the command line could time out until Folio was restarted. (folio-927.10, ADR 0041)
- **A suspended or stuck `folio --wait` no longer keeps Folio from closing.** (folio-927.10, ADR 0041)
- **A PDF build no longer waits without end** when another program or a stopped Folio keeps the document's build folder in use. After 6 minutes it says so and you can compile again. (folio-927.10, ADR 0202)
- **The Explorer preview's helper process ends when Explorer has gone**, also when Explorer was closed or restarted while a preview was shown. (folio-927.10, ADR 0736)
- **Copy as Rich Text and HTML export stay within their size limits when one picture is used many times.** Each use now counts. Uses past the limit show the picture's alternative text, and the export's message lists them. (folio-927.11, ADR 0601, ADR 0622)
- **The question about unsaved changes fits on the screen with many files.** The list scrolls and the buttons stay visible. (folio-927.12)
- **A LaTeX document opened a second time says "Compiling…" until its new compile is done**, not "Compiled" for the older PDF it shows meanwhile. (folio-927.12)
- **A document that becomes smaller is checked again in Problems**, instead of staying listed as too large until the folder is read again. (folio-927.12)

## [0.9.15] - 2026-12-21

### Changed
- **Links in the PDF of a LaTeX document ask first**, like links in HTML documents: you see the site and the full address, and can always allow a site. Both use the same list, in Settings > Privacy and security. (folio-1e7, ADR 0857)

### Fixed
- **The PDF of a LaTeX document keeps updating while an agent is still writing its files.** Before, constant changes could keep it from ever appearing. While files are changing, the view says that it is compiling again, and errors from a half-written file no longer flash up. (folio-5xd.1, ADR 0202)
- **Creating a chapter or bibliography that a LaTeX document already names** now updates the PDF. (folio-5xd.2, ADR 0202)
- **A network drive that stops answering no longer holds up other files.** Files on your computer and on other drives keep updating, and a tab whose drive does not answer says "Not watching" until it does. Closing Folio no longer waits for file checks on such a drive. (folio-5xd.3, ADR 0858)
- **Side panels no longer squeeze the document to nothing in a narrow window.** The folder tree gets narrower first, then the panels, and if that is not enough the panel you opened longest ago closes. What you typed in it is kept, and a wider window gives everything its usual width back. (folio-5xd.4, ADR 0859)
- **Dragging a tab when the tabs wrap onto more rows** now drops it where you point, and the mark appears on that row. (folio-5xd.5, ADR 0140)

## [0.9.14] - 2026-12-21

A safety release: saves, unsaved text and file watching no longer fail silently, and links in HTML documents ask first.

### Added
- **A clear message when the editor page and Folio do not match.** If the editor page is a different version from Folio, or Folio never answers it, you see "This part of Folio is out of date" with what to do (restart Folio; if it keeps happening, reinstall or update) instead of a blank editor. (folio-chl)

### Fixed
- **Saving never silently replaces a newer version of a file.** Folio now looks at the file on disk before every save, in Live and Monitored tabs too. If another program changed it, or it cannot be read, Folio asks; autosave leaves the file alone and marks the tab. If another program writes at the very moment Folio saves, its version is kept, and a message says where: in Local History, or in a file in Folio's data folder. (folio-yzu.1, ADR 0853)
- **Undo past another program's change asks before the older text is saved.** Ctrl+Z works as before, but if it takes you back to the text from before an agent's change, saving asks first and autosave waits. (folio-yzu.1, ADR 0853)
- A tab no longer jumps back to older text when a change was noticed just before you saved. (folio-yzu.1)
- **Very unusual Markdown files in an open folder** can no longer stop Folio or keep the Problems panel busy. (folio-yzu.2)
- **A mistake in the settings file**, such as a setting written twice, no longer stops Folio from starting. Folio keeps the last good settings, says what is wrong and leaves the file alone. (folio-yzu.2, ADR 0052)
- **The recent list and tab colors** are no longer lost when another program is using their file while Folio starts. (folio-yzu.2)
- **One unusable line in a `.gitignore`** no longer affects the folder tree, Quick Open, Find in Files or the Problems panel. Named character classes such as `[[:digit:]]` now work. (folio-yzu.2)
- **Folio adds its folder to PATH only once**, and removes every copy, when another PATH entry has an unmatched quote. (folio-yzu.2, ADR 0722)
- **An unusual line number in LaTeX output** no longer makes a successful build look failed. (folio-yzu.2)
- **If the editor cannot open a document**, Folio tries again, then says so and locks the editor. What you typed is kept. (folio-yzu.3, ADR 0854)
- **Typing right before you close** a tab, a window or Folio is no longer lost. (folio-yzu.3, ADR 0854)
- **Signing out, restarting or shutting down Windows** keeps unsaved text. With Restore unsaved changes off, Folio holds the shutdown and asks. (folio-yzu.3, ADR 0856)
- **Unsaved text that Folio cannot read when it starts** is kept for about 30 days instead of being deleted, and the message names the file. (folio-yzu.3, ADR 0855)
- **If Folio cannot write its safety copy of unsaved text**, it keeps trying and names the tabs that are not protected. (folio-yzu.3, ADR 0855)
- **One unexpected error could silently stop live updates** for every open file. Folio now keeps watching the others, restarts by itself, and says so when it cannot watch. A tab whose file cannot be watched says Not watching and tries again. (folio-yzu.4, ADR 0340)
- **Restoring a version from Local History** could garble accented letters when the tab had another encoding. Restore now puts in the text the preview shows, and asks when the encoding is unclear or cannot hold the text. (folio-yzu.4, ADR 0833)
- **History limits in Settings** are applied when you finish typing, not on every digit. (folio-yzu.4)
- **Local History keeps to its size limit** also when a large file is rewritten often. (folio-yzu.4)
- A window position file that was briefly unreadable no longer loses the other windows' positions. (folio-yzu.4)
- The Problems panel no longer says "more than 5,000 links" for files that were cut off for another reason. (folio-yzu.4)
- **Links in HTML documents show where they go** and ask before your browser or mail program opens. You can choose to always open links to a site; the list is in Settings > Privacy and security. (folio-yzu.5, ADR 0857)
- Rendered documents are stricter about which files in their folder they load. (folio-yzu.5)
- **LaTeX documents that name a file on another network share** are not compiled; Folio says which file and what to do. Files on the same share as the document still work. (folio-yzu.5, ADR 0202)
- Opening and saving large LaTeX projects no longer holds up the window. (folio-yzu.5)
- **Export to HTML** includes only files that fit where they are used (pictures, sound, video, fonts) and lists the ones it left out. (folio-yzu.5)
- Logs and crash reports show less about your files and the addresses in your documents. (folio-yzu.5)
- The question about screenshots says that it covers every file shown in Folio. (folio-yzu.5)

## [0.9.13] - 2026-12-21

New menus (File, Edit, View, Changes, Tools, Window, Help) with Undo, Cut, Copy and Paste in Edit, a Help menu and Getting Started, and HTML pages that follow the files they load.

### Added
- **Help menu.** Help > User Guide (F1) opens the user guide in Folio, Help > Getting Started a short introduction, Help > Keyboard Shortcuts the Command Palette with only the commands that have a shortcut, and Help > About Folio the version, license and project page. Check for Updates is in this menu now. The guide and Getting Started open as read-only copies, so you cannot save over the ones Folio ships with. (folio-tdo)
- **Edit > Undo, Redo, Cut, Copy, Paste and Select All.** They act on the text box you are typing in, or on the document in the view you are in: the editor, the rendered Markdown or CSV view (Copy and Select All), or an HTML page (Copy and Select All). Cut and Paste are off for read-only documents, Undo and Redo when there is nothing to undo. The keyboard shortcuts work exactly as before. (folio-tdo, ADR 0851)
- **Getting Started.** A short page on what Folio is for and how to watch files that agents change. It opens on the first start after Setup and from the Help menu. (folio-tdo, ADR 0731 amendment)
- **The HTML view follows the files a page loads.** When a stylesheet, script, image, font or frame page that an HTML document loaded from its folder changes on disk, the rendered view reloads by itself (a Live tab) and keeps your place, once for several files written together. In a Monitored tab the view's notice names the changed file and Reload shows it; a Static tab does not watch. Up to 256 files in 16 folders per page are watched; files are checked by size and time, never read for this. (folio-7kw.9, ADR 0402 addendum)

- **The folders Find in Files and Quick Open skip are a setting.** Settings > Files > Search lists the folder names that are left out at any depth, `node_modules`, `.git`, `bin` and `obj` to begin with. Add, change or remove names (a folder name only, no path; the list may be empty), or reset to the four. A change applies to the next search and to Quick Open's file list as it refreshes a moment later. The folder tree and the live watch still treat those four names specially. (folio-y2u.12, ADR 0508 addendum)

### Changed
- **Menus reorganised.** The menu bar is now File, Edit, View, Changes, Tools, Window and Help. The new **Changes** menu holds Watch This File (Live, Monitored, Static), Follow Changes, Follow End and Next/Previous Change and Clear Change Marks. Edit holds Undo to Select All, Copy as Rich Text and Copy Path, and Find. Tools holds the Command Palette, Format Markdown Table, the encoding and line-ending commands and Settings. View keeps the views, panels, sidebar, a Folder Tree submenu, zoom, Go to File and Jump to PDF. File keeps files and windows, and gains Reopen with Encoding. Access keys changed to stay unique in each menu. (folio-tdo)
- **First start after Setup.** Instead of the Welcome window, a notice under the menu says Folio was installed for your Windows account only, where, and that Setup changed no file associations and no PATH; its Windows integration button opens that page of Settings. The notice takes no focus. (folio-tdo, ADR 0731 amendment)
- **Tab into a document starts at its top.** Tab from the tab strip into the editor goes to the first thing in the page, and Shift+Tab from below goes to the last, as in a web browser. F6 and closing a menu, the palette or a dialog still put you back where you were. The same holds for HTML and PDF views. (folio-hi5, ADR 0821 amendment 3)
- The old Reload automatically setting (`autoReloadWhenClean`) is no longer read. It has been converted to New tabs watch files at start-up since 0.9.12, and that conversion stays for anyone upgrading from an earlier version. (folio-q81.3)

### Removed
- **The Welcome window** and File > Welcome to Folio. Its facts are in the first-run notice and Getting Started, and its choices are in Settings > Windows integration and Settings > Updates and about. (folio-tdo, ADR 0731 amendment)

### Fixed
- The Disable scripts choice of an HTML tab is kept when Folio restores its session. Before, a restored HTML tab followed the scripts setting again, in the view and when printed. (folio-7kw.8, ADR 0405 addendum)

## [0.9.12] - 2026-12-20

LaTeX documents jump between source and PDF, the open folder gets a link checker, logs can follow their end, and HTML pages print and copy as you see them.

### Added
- **Jump between a LaTeX source and its PDF.** View > Jump to PDF (Ctrl+Shift+J) shows the place of the cursor in the compiled PDF, switching from Raw to Split if needed; double-click in the PDF goes to that line in the source. Uses the SyncTeX data Tectonic writes. (folio-7kw.5, ADR 0848)
- **Problems and backlinks for the open folder.** View > Problems and Backlinks (Ctrl+Shift+M) lists links between Markdown and HTML files in the folder that point to a missing file, image or heading, and which files link to the current one. Links Folio does not open (root-absolute like `/docs/a.md`, drive paths, network paths) and links that differ only in letter case are listed as notes, not errors. Folio reads only local files to check them. (folio-d64.10, ADR 0845)
- **Follow End for growing files.** A log or other file that another program appends to is reloaded by reading only the new part, and View > Follow End keeps the view at the end as lines arrive; scroll up to read, and following resumes when you are back at the end. (folio-a0n.3, ADR 0846)
- **Copy as Rich Text for HTML documents.** File > Copy as Rich Text (or Ctrl+C in the page) copies the selection of an HTML document, cleaned of scripts and hidden content, to paste into Word or Outlook. In Markdown, formulas and diagrams are now pasted as pictures, drawn in the light theme even when Folio is dark, including ones scrolled out of view. (folio-u6y.8, folio-u6y.6, folio-5ct, ADR 0621, 0623)
- **Print and PDF of HTML pages as they are shown.** When an HTML document runs its scripts, Print and Export to PDF print the page as the view shows it, after it has finished loading (at most 10 seconds), with its own print styles; the view keeps its scroll position. With Disable scripts on, or in the Raw view, the page prints without scripts as before and Folio says what is missing. (folio-o6j, ADR 0849)
- **Open recent folders, and each window keeps its folder.** File > Open Recent lists folders too, and offers to remove one that no longer exists. Restoring a session reopens each window with the folder it showed. (folio-y2u.9, folio-y2u.8)
- **Your own names that local history never keeps.** Settings > Files > Your own excluded names takes file names with `*` and `?` wildcards, in addition to the built-in list. (folio-a0n.4)
- **LaTeX sections in the outline.** The outline panel lists the `\section`, `\subsection` and similar headings of a `.tex` file. (folio-06s.4)
- **Inbox of Claude sessions (preview, for connector programs).** View > Inbox (Ctrl+Shift+I) lists questions and tasks that Claude sessions are waiting on, sent by a connector program over Folio's local pipe, and sends your answers back. Connectors are off until you allow one: a connecting program asks first, in a bar that does not take focus, and Settings > Connections lists them with a switch each. Windows notifications for urgent items are off by default (Settings > Connections). No connector ships yet; the CC-Docket one is in progress. (folio-ltg, ADR 0840, 0841, 0844)
- **Screenshots for agents.** Folio's MCP server has a `screenshot` tool that returns a picture of a Folio window; the first request of each session asks you in a bar that does not take focus. (folio-2wu)

### Changed
- **Remote content works behind a manual proxy.** Charts and pages allowed to load remote data now go through the Windows proxy set in Settings > Network and Internet > Proxy (manual setup); automatic proxy scripts are not supported. (folio-qs3, ADR 0407)
- **Replace in Files previews** show the lines around each change, centred on it. (folio-0ih)
- The watch-mode default is written to settings once at start from the old Reload automatically choice. Nothing changes for you; the old setting is dropped in a later version. (folio-q81.4)

### Fixed
- **The folder tree keeps its contents when a folder cannot be listed for a moment** (a sync client or antivirus holding it), and tries again, instead of showing it empty. Folders that are normally skipped (such as `node_modules`) update live when expanded. (folio-fk3, folio-pfn, folio-y2u.10, folio-844)
- **An HTML document keeps your place when it reloads**, also when the new page is short at first or a second reload follows quickly. (folio-e6o, ADR 0402)
- **A tab moved to another window opens at the place you were reading**, also right after a smooth scroll. (folio-a8y)
- **Several prompts waiting at once share one taskbar flash**, which stops only when none waits. (folio-ddc)
- **Large Markdown documents show their first screen sooner** on a busy computer. (folio-3h5)
- Settings > Files > Your own excluded names: the text boxes were only a few characters wide. (folio-ae0)

## [0.9.11] - 2026-12-18

Each tab chooses how it follows its file: Live, Monitored or Static. Text and config files can be opened from Explorer, and local history skips files that hold secrets.

### Added
- **Watch mode per tab: Live, Monitored or Static.** Live (the default, as before) shows an outside change by itself. Monitored shows the "Changed on disk" banner and a dot on the tab, and loads the new version only when you choose Reload. Static stops watching the file; Save then checks the file first and asks before it overwrites a version someone else wrote. Set it from the tab's right-click menu (Watch for changes), the status bar, View > Watch for Changes or the command palette; a tab whose mode differs from the default shows a small icon. Each tab keeps its mode for the session, and Settings > Files > New tabs watch files sets the default (it replaces the Reload automatically switch, whose setting carries over). The Activity panel shows each open file's mode. (folio-q81, ADR 0838)
- **Local history skips files that usually hold secrets.** Files named like `.env`, `*.pem`, `*.key`, `id_rsa`, `.npmrc`, `credentials.json` or `*.tfvars` are never recorded; templates such as `.env.example` still are. The History panel says why such a file has no history, and Settings > Files > Local history lists the names. History kept before this version ages out as usual or can be cleared. (folio-a0n.2, ADR 0833)
- **Text and config file association.** Settings > Windows integration (and the Welcome window) has a Text and config files switch. It is off by default. Turned on, an installed Folio is offered in Open with and Open with Folio for `.txt`, `.log`, `.json`, `.yaml`, `.yml`, `.toml`, `.ini` and `.xml`, like the other types, with its own icon. It never makes Folio the default, and the make-default reminder stays Markdown-only. Scripts, `.reg`, `.rtf`, `.url`, `.svg` and `.env` are deliberately left out. (folio-a0n.1, ADR 0839)

### Changed
- **The view modes are three icon buttons at the right end of the tab row.** Raw (braces), Rendered (eye) and Split (two panes) replace the strip of text buttons above the tabs, so the document gains a row of height. The active mode is filled and underlined; each button has a tooltip with its shortcut (Ctrl+1, Ctrl+2, Ctrl+3), a screen reader name and toggle state, and is disabled when the file type lacks that view, as before. The View menu is unchanged. (folio-fqz, ADR 0837)

### Fixed
- **A file being replaced is no longer briefly reported as deleted.** When another program replaced a watched file while Folio was checking it (access denied for a moment), Folio could count it as missing and report it deleted, then back. Only a file that is really gone counts as deleted now; other errors are checked again. A network share that drops now shows as unreadable after a few seconds instead of deleted. (folio-dhs, ADR 0340)

## [0.9.10] - 2026-12-17

Watching agents: change marks that stay, and an Activity panel with Follow changes.

### Added
- **Activity panel and Follow changes.** View > Activity (Ctrl+Shift+A) lists the files under the open folder that another program changed, newest first: name, folder, what happened (created, changed, deleted, renamed), how many times, when, size, and whether the file is open in a tab. Open (or Go to tab) is a button and Enter; Show changes (Ctrl+Enter) compares an open file's version before the newest outside write with its current text; a filter narrows the list; F6 reaches the panel. Follow changes (a switch in the panel, View > Follow Changes, off by default) shows the file an agent writes: it selects the file's tab or opens a new one, and goes to the first changed place, without bringing Folio forward or taking the keyboard, and it waits while you scroll, type or switch tabs. A screen reader is told which file it switched to. Folio reads no file to build the list.
- **Change marks stay after an outside change.** The places an agent or another program changed in an open file stay marked, in the raw and rendered views, CSV and TSV, with a dashed line where text was deleted. F8 and Shift+F8 (also View > Next Change and Previous Change) step through them, Esc or View > Clear Change Marks removes them, and the status bar counts them ("2 changes"). Settings > Files > Change marks chooses between until the next change (the default), until you clear them, and the old brief flash only. (folio-d64.2, ADR 0834)

## [0.9.9] - 2026-12-17

Local history: every version of an open file, to compare and restore.

### Added
- **Local history.** Folio keeps a version of each open file when it opens, each time another program (such as an agent) changes it, and each time you save, on this computer only. View > Local History (Ctrl+Alt+H) opens a History panel beside the document: versions newest first with what happened, when and the size change. Select one to see it read-only, two to compare them; Compare with current and Compare with previous do the same in one click. Restore puts a version back as an unsaved change that Ctrl+Z undoes; the file changes only when you save. Clear this file's history, and in Settings > Files > Local history the space used and Clear history, remove versions after asking. On by default: 30 days, 200 versions per file, 1 GiB in all. (folio-d64.1, ADR 0833)

### Fixed
- **Large documents with many code blocks render without a pause at the end.** The copy buttons of every code block were added in one step when the render finished, which could freeze the view for a moment on a slower computer; they are now added as each part of the document appears. (folio-kwn, ADR 0807)
- **Opening or reloading a file holds it for less time.** On a busy computer Folio could keep a file open for up to a second while loading it, which can make an agent's save of that file fail; it is now closed within milliseconds. The same fix applies to reading a LaTeX document's compiled PDF. (folio-jj3, ADR 0832)

## [0.9.8] - 2026-12-16

A fix for printing LaTeX documents, and Folio holding files open for less time while agents write them.

### Fixed
- **Print of a LaTeX document could print only one page.** Folio printed as soon as the PDF was loaded, which could be before the print engine had laid out all its pages. Print now waits until every page is laid out, and says so if that does not happen. (folio-l3a, ADR 0830)
- **Folio holds a file open for less time while it reads it.** Reads of images and data files (Copy as Rich Text, HTML export, previews) closed the file only when a background thread was free; under load that could keep the file open for over a second and make an agent's save fail. The file is now closed as soon as it is read. (folio-s67, ADR 0832)
- **Exports and settings no longer fail when another program briefly holds the file.** An antivirus or indexer that opens a file just written could make Export to HTML or PDF, or saving settings, fail; Folio now waits a moment and tries again, as it already did for the session file. (folio-2jq, ADR 0832)
- **Starting several Folio windows at once could time out** in rare cases while one waited for the other. (folio-n1f)

## [0.9.7] - 2026-12-16

LaTeX documents with their compiled PDF, Open with Folio for folders, and update download progress.

### Added
- **Open with Folio for folders.** Turn on Settings > Windows integration > Folders (or the same box in the Welcome window) and File Explorer offers "Open with Folio" when you right-click a folder or the empty space inside one. The folder opens as the window's folder, with its tree and Find in Files. Off by default; for your account only; turning it off or uninstalling removes exactly what Folio added. A folder that a window already shows goes to that window instead of opening a second one. (folio-4x5.9)
- **Update download progress.** After you choose Restart and Update or Install When Folio Closes, a bar under the menu shows the download with a progress bar and the percent, and a Cancel download button. Cancel stops the download and installs nothing; Folio keeps running and Check for Updates can download it again. A failed download says so in the bar and in a message. When Install When Folio Closes finishes, the bar says the update is ready. Screen readers hear the start, cancel, failure and finish, not every percent. (folio-4x5.7)
- **LaTeX documents show their compiled PDF.** A `.tex` file has Rendered and Split views again: the PDF, drawn by pdf.js in an isolated view with no access to Folio. It compiles when you open the view, save, or when the file or a file it reads changes on disk, and the new PDF keeps your reading position. The first time, Folio asks before downloading the Tectonic engine (21 MB, once, from GitHub), with progress and Cancel; Not now keeps the document in Raw. A failed compile keeps the last good PDF, marked stale, with an error list below it whose rows open the file at the line. Find (Ctrl+F) and zoom work in the PDF. (folio-7kw.4)
- **LaTeX file association.** Settings > Windows integration (and the Welcome window) has a LaTeX files switch again. It is off by default. Turned on, an installed Folio is offered for `.tex` files in Open with, in the right-click Open with Folio entry and on Windows' Default apps page, like Markdown and HTML. A setting saved before the switch was removed applies again. (folio-06s.3, ADR 0828)
- **Export to PDF and Print for LaTeX documents.** File > Export to PDF saves the compiled PDF of a `.tex` document exactly as Tectonic made it, and File > Print (Ctrl+Alt+P) prints it through the Windows print dialog, at full quality and without added margins or headers. When there is no up-to-date PDF (not compiled yet, compiling, the last compile failed, or the Tectonic engine is not downloaded) the command says why and does nothing. With unsaved changes, Folio first asks whether to go on with the PDF compiled from the saved file. (folio-06s.2, ADR 0830)

### Changed
- **Old LaTeX build output is cleaned up.** Folio keeps the last PDF of each LaTeX document it compiled in its cache. At startup it now removes those kept for documents not compiled for 30 days, never one open in a tab or being compiled by another Folio window. Reopening such a document builds its PDF again; downloaded TeX packages are kept. (folio-06s.1)

### Fixed
- `folio "D:\"` (a drive root in quotes) now opens the drive instead of reporting a stray quote. (folio-4x5.9)

## [0.9.6] - 2026-12-14

Find and Replace, in the open document and across files.

### Added
- **Find and Replace in the open document.** Ctrl+F finds in the view you are in: the source editor, the rendered Markdown or CSV view (a find bar with match count, Match case and Whole word, all matches highlighted), or the rendered HTML view. F3 and Shift+F3 move to the next and previous match, Ctrl+H replaces in the source (from the rendered view it switches to Split). A new Edit menu holds Find, Find Next, Find Previous, Replace and Find in Files. (folio-6ov)
- **Replace in Files.** Edit > Replace in Files (Ctrl+Shift+H) adds a Replace box to the Find in Files panel. Replace... shows every replacement first, with a check box per file and per match, and writes nothing until you choose Replace. Only the matched text changes: encoding, byte order mark, line endings and the final newline stay exactly as they were. Files that changed since the search, read-only files and files Folio cannot save exactly are left alone and listed with the reason. Files open in a tab are changed in the tab (one Ctrl+Z undoes it), not on disk. Until Folio closes, Undo Replace in Files puts the files back, unless they changed again since. Regular expressions can use $1 and ${name}. (folio-5al)

## [0.9.5] - 2026-12-13

A fix for Restart and Update.

### Fixed
- **Restart and Update now starts Folio again.** Since 0.9.0 the update was installed but Folio stayed closed: the restart was requested only after the exit had already ended the process. Updating from 0.9.4 or earlier still closes Folio once, because the old version runs that step; from the next version on Folio restarts by itself. (folio-uls)

## [0.9.4] - 2026-12-13

A fix for the Tab Color dialog.

### Fixed
- The Tab Color dialog's Cancel button and the Escape key did nothing; they now close the dialog without applying. (folio-eef)

## [0.9.3] - 2026-12-13

Tab colors.

### Added
- **Tab colors**: right-click a tab and choose Tab Color... (or "Tab Color..." in the Command Palette). Pick a color and a level of the file's path: the git repository (the default), any folder above or below it, or the file alone. A deeper level overrides the ones above it without replacing them. Two sets of eight colors share the swatch row (hold Alt or use the 1 | 2 button). Each tab shows its color as a stripe in every window, and says it in its tooltip and to screen readers. Colors are saved in Folio's own data folder. A new setting, "Color tabs by repository automatically" (Settings > Appearance, off by default), gives each repository a color for the current run only. (folio-7s4, ADR 0823)

## [0.9.2] - 2026-12-13

Keyboard navigation between the parts of a window, and release notes in the update flow.

### Added
- **Release notes in the update flow**: the update prompt now has Release Notes (opens the new version's notes in a read-only tab) and Release Page (the GitHub release) next to Restart and Update. On the first start after an update a banner says "What's new in Folio <version>" and opens the notes on request; it never takes focus and shows once. Settings > Updates and about has "What's new in this version". (folio-bie, ADR 0822)
- **F6 and Shift+F6 move the keyboard between the parts of a window**: the folder tree or Find in Files, the tab bar, banners, the editor, the preview, the outline and the HTML view, in reading order, skipping what is hidden and wrapping around. They work from the editor and the preview too, and are listed in the Command Palette and the Window menu (Focus Next Region, Focus Previous Region). (folio-1nw, ADR 0821)

### Changed
- The menu bar is no longer a Tab stop. Alt, F10 and the menu access keys reach it, as in other Windows apps. (folio-1nw)

### Fixed
- Tab reached the status bar buttons before the sidebar, tabs and editor; it now reaches them last, where the status bar is drawn. (folio-1nw)
- Tab from the tab bar skipped the document and went straight to the status bar; it now enters the editor or preview. (folio-1nw)

## [0.9.1] - 2026-12-13

A security update for the HTML view.

### Security
- **HTML documents can no longer open network connections around Folio's checks.** A script in an HTML document could use WebRTC, WebTransport, preconnect hints or speculative prefetch to reach programs on your own computer or local network, or the internet, without asking. Those paths never pass through Folio's request filter. The HTML view's browser engine now connects nowhere by itself. Everything a document loads goes through Folio, which applies the remote-content setting and refuses local and private addresses. WebRTC no longer works in the HTML view. (folio-qd3, ADR 0820)

### Changed
- Every file Folio installs now names "Folio" as the product and "Folio contributors" as the publisher in its file details.

## [0.9.0] - 2026-12-12

The first public beta. It runs on Windows 11 (64-bit). The installer is not code-signed, so Windows SmartScreen warns when you run it. See the [README](README.md) for what that means and for the known limits.

### Added

**Opening, saving and keeping files safe (M1)**
- Open and save text files with byte-exact preservation of encoding, byte order mark (UTF-8, UTF-16), per-line line endings and trailing-newline state. A file that does not round-trip exactly opens read-only. Binary files are refused with an offer to open them in the default app.
- Windows with tabs. Drag a tab out to make a window, or into another window. Move Tab to New Window and Merge All Windows commands.
- One running Folio per user. Opening a file again adds a tab. A named pipe with same-user and same-elevation checks.
- A `folio` command line: several files, a folder, `--line`, `--new-window`, `--wait` (so Folio can be a Git editor), `--data-dir`.
- Session restore and hot exit: windows, tabs, views and scroll positions come back, with unsaved edits as unsaved tabs.
- Settings stored in a JSON file that applies live. Optional autosave (off by default). Recent files and folders, and a taskbar jump list.
- A Command Palette (Ctrl+Shift+P) over every command.
- The Monaco editor in WebView2 behind a versioned, origin-checked bridge. Light and dark themes.
- `.tex` files open as text with syntax highlighting.

**Markdown and rendering (M2)**
- Raw, Rendered and Split views with scrolling kept in step.
- CommonMark and GitHub-flavored Markdown: tables, clickable task lists, footnotes, GitHub alerts, front matter, emoji shortcodes, definition lists, sub and superscript, abbreviations.
- Math (KaTeX), Mermaid diagrams, Vega and Vega-Lite charts (data files next to the document), GeoJSON and TopoJSON maps, syntax-highlighted code (Shiki). A block that fails shows an error box in place.
- Two-layer sanitization and a strict content security policy. Remote images are blocked until you allow them.
- GitHub-like light, dark and high contrast preview themes, and your own `preview.css`.
- Markdown editing helpers (bold, italic, link, paste a URL over a selection, paste an image, format a table). Encoding and line-ending commands.
- CSV and TSV as a sortable table.

**Live change detection (M3)** (the main feature)
- Every open file is watched. Atomic "temp file and rename" saves, bursts and Folio's own saves are handled.
- No unsaved edits: automatic reload that keeps your place, highlights the changed lines, and offers a **What changed** diff.
- Unsaved edits: never reloaded on its own. A banner offers Show diff, Reload (asks first) and Keep mine. A diff view takes changes one at a time or all at once, each one undoable.
- Deleted or renamed files: keep open as unsaved, or close. A file that disappears and returns within seconds counts as a change.
- A marker on background tabs. Change banners never take the keyboard focus.

**HTML (M4)**
- HTML files render in a separate, isolated WebView2 with no bridge and no connection to Folio. Scripts run by default and can be turned off per document or globally. Remote content is off by default, with a bar to allow it for one document.

**Folders and search (M5)**
- A folder tree that updates as files change, with create, rename, move to the Recycle Bin and reveal in File Explorer. It follows `.gitignore`.
- Quick Open (Ctrl+P), Find in Files (Ctrl+Shift+F, with regular expressions and include and exclude patterns) and an outline panel for Markdown and HTML.

**Export and print (M6)**
- Export to PDF, export to a self-contained HTML file, print, and copy a rendered selection as rich text. A light print theme by default, and print settings.

**Windows integration and installer (M7)**
- A per-user installer (`Folio-Setup.exe`, no administrator rights) built with Velopack, with a confirm screen. Unsigned. First-run Welcome window with opt-in PATH and default-app choices.
- Optional file associations and an "Open with Folio" entry. A File Explorer preview pane for `.md` files.
- An update check against GitHub Releases (on by default, easy to turn off). No analytics, no accounts.
- `folio mcp`, an MCP server that lets an agent open a file in Folio, read what failed to render, list tabs, jump to a line and close a tab. It cannot edit or save files and never takes the keyboard focus.
- App icons, interface size and a separate document zoom.

**Hardening (M8)**
- A redesigned Settings window: eight pages, search, "Changed only", per-setting reset, a narrow layout, and it remembers its place.
- A crash handler that writes unsaved buffers to a recovery store, a notice at the next start and a crash report with no document text.
- Performance work for large files (live preview off above 5 MiB, time-sliced first render, pooled message handling) and fewer held-open files.
- An accessibility pass: names and roles for UI Automation, keyboard access keys, change banners announced without taking focus, reduced motion respected.
- A tab tooltip with the full path. Clearer messages when a launch fails, for read-only files in Save All, and for a busy clipboard.
- A dark PDF page colour fix and a time-out for the remote-content proxy.

### Known issues

- Windows 11 only. Windows 10, mixed-DPI multi-monitor setups, network shares and WSL paths are untested.
- No check with a real screen reader or a real Windows high contrast theme yet (folio-t6l).
- The installer is unsigned (SmartScreen warns).
- LaTeX files are text only: no compile and no rendered view.
- Printing to a physical printer has not been tested by a test.
- Some timing-dependent tests are flaky on a busy machine.

The complete list, with Beads issue numbers, is in [docs/PROGRESS.md](docs/PROGRESS.md).

[0.14.0]: https://github.com/bbuehne/Folio/releases/tag/v0.14.0
[0.13.7]: https://github.com/bbuehne/Folio/releases/tag/v0.13.7
[0.13.6]: https://github.com/bbuehne/Folio/releases/tag/v0.13.6
[0.13.5]: https://github.com/bbuehne/Folio/releases/tag/v0.13.5
[0.13.4]: https://github.com/bbuehne/Folio/releases/tag/v0.13.4
[0.13.3]: https://github.com/bbuehne/Folio/releases/tag/v0.13.3
[0.13.2]: https://github.com/bbuehne/Folio/releases/tag/v0.13.2
[0.13.1]: https://github.com/bbuehne/Folio/releases/tag/v0.13.1
[0.13.0]: https://github.com/bbuehne/Folio/releases/tag/v0.13.0
[0.12.0]: https://github.com/bbuehne/Folio/releases/tag/v0.12.0
[0.11.0]: https://github.com/bbuehne/Folio/releases/tag/v0.11.0
[0.10.0]: https://github.com/bbuehne/Folio/releases/tag/v0.10.0
[0.9.17]: https://github.com/bbuehne/Folio/releases/tag/v0.9.17
[0.9.16]: https://github.com/bbuehne/Folio/releases/tag/v0.9.16
[0.9.15]: https://github.com/bbuehne/Folio/releases/tag/v0.9.15
[0.9.14]: https://github.com/bbuehne/Folio/releases/tag/v0.9.14
[0.9.13]: https://github.com/bbuehne/Folio/releases/tag/v0.9.13
[0.9.12]: https://github.com/bbuehne/Folio/releases/tag/v0.9.12
[0.9.11]: https://github.com/bbuehne/Folio/releases/tag/v0.9.11
[0.9.10]: https://github.com/bbuehne/Folio/releases/tag/v0.9.10
[0.9.9]: https://github.com/bbuehne/Folio/releases/tag/v0.9.9
[0.9.8]: https://github.com/bbuehne/Folio/releases/tag/v0.9.8
[0.9.7]: https://github.com/bbuehne/Folio/releases/tag/v0.9.7
[0.9.6]: https://github.com/bbuehne/Folio/releases/tag/v0.9.6
[0.9.5]: https://github.com/bbuehne/Folio/releases/tag/v0.9.5
[0.9.4]: https://github.com/bbuehne/Folio/releases/tag/v0.9.4
[0.9.3]: https://github.com/bbuehne/Folio/releases/tag/v0.9.3
[0.9.2]: https://github.com/bbuehne/Folio/releases/tag/v0.9.2
[0.9.1]: https://github.com/bbuehne/Folio/releases/tag/v0.9.1
[0.9.0]: https://github.com/bbuehne/Folio/releases/tag/v0.9.0
