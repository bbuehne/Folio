# 0202. LaTeX compile service: build folder, untrusted mode, root detection, debounce, timeouts

- **Status:** Accepted (revisit)
- **Date:** 2026-12-16
- **Task:** folio-7kw.1 (Tectonic acquisition), folio-7kw.2 (Core: LaTeX compile service), folio-7kw.3 (Tectonic log parser)

## Context

SPEC 5.5 asks for compile on save and on Build, debounced, stale compiles cancelled, root detection, watched includes and
`.bib` files, first-use downloads with progress and clear failures, and an error list with file and line. SPEC 5.3 forbids
the app from altering user files or folders except on explicit save. ADR 0013 (Accepted, ADR 0201) fixed how Tectonic is
obtained. This records the choices the Core service made. Facts below were checked by running the pinned Tectonic 0.17.0
on the fixtures on 2026-12-16.

## Decision

**Acquisition (`TectonicInstaller`).**
- The pin did not move: `tectonic@0.17.0` is still the newest stable release (GitHub API, 2026-12-16; only the rolling
  `continuous` prerelease is newer). The pin (version, URL, size, SHA-256) is `TectonicRelease.Pinned`.
- **The msvc asset needs no VC++ runtime.** `dumpbin /dependents` on its `tectonic.exe` lists only Windows system DLLs
  (kernel32, advapi32, api-ms-win-core-synch-l1-2-0, bcryptprimitives, oleaut32, bcrypt, ws2_32, crypt32, ntdll, shell32,
  combase, userenv) and no delay-loaded ones: no `vcruntime140.dll`, `msvcp140.dll` or `api-ms-win-crt-*`, so the C
  runtime is linked statically. The msvc asset stays; the gnu fallback in ADR 0013 is not needed. Not run on a clean VM:
  the conclusion rests on the import table.
- Download over HTTPS through an injected `HttpClient` (tests use a fake handler) into `bin\<version>.download-<id>.zip`,
  hashing while streaming. The download stops when it grows past the pinned size; it fails when no bytes arrive for 60 s.
  Size and SHA-256 are checked before the zip is opened. Only `tectonic.exe` is extracted, into `bin\<version>.extract-<id>`,
  with a `.folio-verified` marker holding the hash, then the folder is renamed to `bin\<version>`. Any failure deletes the
  download and the extraction. Installed = the marker matches the pinned hash.
- One install at a time across windows and processes: an exclusive lock file `bin\install.lock` (open with no sharing;
  released by the OS if the holder dies). A caller that waited re-checks and returns without downloading. Waiting longer
  than 15 minutes fails with a message.

**Build folder.** Every compile writes into `Cache\Tectonic\builds\<name>-<16 hex of SHA-256(upper-cased full root path)>\`:
`staging\` is emptied and passed as `--outdir` and as the working directory; `--makefile-rules` goes to `deps.mk` beside it.
On success the PDF, `.synctex.gz` and `.log` are moved into `out\`. On failure `out\` keeps the last good PDF, so the view
can keep showing it while an agent's edit is broken. Nothing is written next to the user's files: Tectonic keeps
intermediates (`.aux`, `.bbl`) in memory unless `--keep-intermediates` is passed, and the real-compile tests assert the
fixture folder is byte-for-byte unchanged. A lock file `build.lock` in the folder serialises compiles of one root across
processes.

**Process.** `tectonic.exe --untrusted --synctex --keep-logs --color never --outdir <staging> --makefile-rules <deps.mk> <root>`,
environment `TECTONIC_CACHE_DIR=Cache\Tectonic\cache`, no shell, no window, stdin closed (an interactive TeX prompt ends
instead of waiting). `--untrusted` turns off shell escape and `-Z search-path`, whatever the document asks. Cancellation kills
the process tree the runner started (`Process.Kill(entireProcessTree: true)`), never any other process. What happens when Folio itself is ended by force: ADR 0889.

**Timeouts.** A compile is killed after 5 minutes (the first compile, which downloads and builds the LaTeX format, took
about 50 s here). It is also killed when Tectonic has printed `note: downloading <file>` and then nothing for 90 s, with a
message naming the file and asking to check the network. Quiet periods outside downloads are allowed: the TeX run itself
prints nothing until it ends. The watchdog is a 1 s timer on the injected `TimeProvider` (no busy loop).

**Progress.** Tectonic 0.17.0 prints `note: downloading <file>` per file on stdout (257 lines for `simple.tex` on an empty
cache), `note: generating format "latex"`, `note: Running TeX ...`, `note: Rerunning ...`, `note: Running BibTeX ...`. These
become `LatexCompileProgress` phases (DownloadingPackages with a running count, GeneratingFormat, Compiling). Tectonic
prints no total, so there is no percentage.

**Root detection (`LatexSources.ResolveRoot`).** A `% !TEX root = <path>` comment (case-insensitive, first 50 lines,
relative to the file, `.tex` added when missing, followed up to 8 hops) wins; a named file that does not exist falls back to
the file itself with a message. Otherwise a file with an uncommented `\documentclass` is its own root. Otherwise the first
`.tex` with `\documentclass` in the same folder or up to three parent folders whose dependencies include the file. Otherwise
the file itself. A save re-detects the root.

**Dependencies.** The union of a static scan (`\input`, `\include`, `\subfile`, `\bibliography`, `\addbibresource`,
`\addglobalbib`, comments stripped, resolved against the root's folder as TeX does, existing files only, cycles stopped) and
Tectonic's `--makefile-rules` output. Tectonic 0.17.0 writes non-root inputs in that file as `<outdir>\name` although it read
them from the root's folder; the parser maps them back. Watching uses the service's own `FileChangeMonitor`, so a change is a
confirmed content change and atomic saves arrive once.

**Debounce.** Save and dependency changes start a build 500 ms after the last change, and at most 3 s after the first one,
so an agent that writes continuously still gets builds. Opened and Build start at once and cancel the running compile; the next
compile starts only after the killed one has finished, so two Tectonic processes never share a build folder. Cancelled compiles
raise no Completed event. **Amended 2026-12-21:** a save or a dependency change no longer cancels the running compile (addendum below).

**Log parser (`TectonicLogParser`).** The `.log` is the main source: lines wrapped at 79 characters are joined; TeX's
open-file stack (`(name` ... `)`) gives the file, counting only tokens with a TeX extension or that resolve to a file; `! ...`
errors take the following `l.<n>` line; `file:line: message` lines; LaTeX/package/class warnings with their continuation
lines and `on input line <n>`; over- and underfull boxes; `File ... not found` as MissingFile. Tectonic's console
`error: file:line: msg` / `warning: file:line: msg` lines are added when the log did not already report the same problem,
and are the only source when TeX wrote no log. Tectonic boilerplate ("something bad happened inside XeTeX", "warnings were
issued", "errors were issued by BibTeX", the Fontconfig line) is dropped: the BibTeX line appears for every `\include`d
chapter's empty `.aux` (the fixture project) and is not a user problem; real missing citations surface as LaTeX warnings.

## Consequences

- The view never sees a half-written PDF from Tectonic, and a failed edit keeps the last good PDF on screen.
- Build folders accumulate, one per root ever compiled, under the cache (regenerable, removed with the cache on uninstall).
  Pruning old ones is follow-up work. **Amended 2026-12-16:** folders unused for 30 days are now pruned at startup ([ADR 0829](0829-latex-build-folder-pruning.md), folio-06s.1).
- `--untrusted` means documents that need `\write18` (minted, some TikZ externalisation) do not compile in Folio.
- Errors raised inside bundle files (a `.sty`) have a file name but no path on disk, so they are not clickable.
- The 79-character join can wrongly join a log line that is exactly 79 characters long with the next one.

## Alternatives considered

- **Output next to the source (`tectonic`'s default):** violates SPEC 5.3 and would fire Folio's own change monitor.
- **Hash of the path only as folder name:** unreadable in the cache folder; the stem prefix helps support without leaking more
  than the file name (the cache is local to the user).
- **A no-output watchdog for the whole run:** would kill long TeX runs, which print nothing until they end.
- **Parse only Tectonic's console:** it has file and line for errors but not undefined references or citations.

## References

- SPEC 5.3, 5.4, 5.5; ADR 0013, 0026, 0201, 0340, 0814
- Tectonic CLI: https://tectonic-typesetting.github.io/book/latest/v2cli/compile.html and `tectonic --help` of 0.17.0
- Code: `src/Folio.Core/Latex/`; tests `tests/Folio.Core.Tests/Latex/`; captured logs `tests/Folio.Core.Tests/Latex/TestData/logs/`
  (regenerate with `tools/latex/Capture-TectonicLogs.ps1`)

## Addendum 2026-12-21 (folio-yzu.5): paths named in a document, and work off the UI thread

- **Where a named path may lead.** A path in a `% !TEX root` comment, an input command, Tectonic's makefile rules, the SyncTeX file or the
  log is used only when it is on a local drive, or on the document's own drive or share. Another UNC path, another network drive and
  every device form (`\\?\`, `\\.\`) is refused from its text, before any file access (`LatexNamedPath`).
- **The user is told.** A root comment that names such a place is not followed, and the build message says so. A document whose
  input, bibliography, picture or listing commands name such a file is **not compiled**; the message lists the names and what to do.
- **Why not leave it to the engine:** Tectonic's documentation says that `--untrusted` disables the known-insecure features (shell escape,
  `-Z search-path`). It does not mention absolute or network input paths, so Folio does not rely on it for them.
- **Limit:** the scan reads the text. A name that a macro builds, or a local link to a network folder, is not seen.
- **Threads.** Finding the root and hashing the watched files (up to hundreds) run on the thread pool: `ILatexBuildService.Open` is called
  from there, and a save looks for the root again when its build starts. No lock that the UI thread takes is held meanwhile.
- **Platforms:** Core and ViewModels. The path rule is for Windows path forms; elsewhere shares are mounted folders and it allows them.

## Addendum 2026-12-21 (folio-5xd.1): changes during a compile

The first version cancelled the running compile on every change. With changes more frequent than a compile takes, no compile ended,
so the goal of the debounce (an agent that writes continuously still gets builds) was not met.

- **A save or dependency change lets the running compile finish** and starts one more after it: when the debounce has passed, or at
  once when the 3 s limit has. However many changes arrive, one compile runs and one waits, and the last change is always compiled.
- **Opening a document and Build still cancel** the running compile and start at once. Closing the last document and shutdown cancel it
  and drop what waits.
- **A result is marked when its sources changed** (`LatexCompileResult.SourcesChanged`): a change was reported during the compile, or
  the size or time of a watched file differs from before it. The second check finds a change the watcher has not reported yet, and
  starts the next compile itself. A view shows such a PDF, but not as current.
- **A failure during which a file changed is not reported**; it may come from a half-written file, and the next compile says whether the
  error is real. So while changes never stop, a real error appears only once they pause for the length of a compile. A timeout and a missing engine
  are reported, because no half-written file causes them.
- **The files a document names are watched before each compile**, not only after it, so a file that was added with the last edit is covered.
- **Root after a save:** it is looked for when the debounce ends, also while a compile runs. A document that names another root moves
  there without waiting; the old compile is cancelled if no open document needs it.
- **Limits:** a file known only from Tectonic's own list (a picture, a name built by a macro) is first watched after the compile that
  read it. A changed time with equal content costs one extra compile.
- **Platforms:** Core only, no platform service.

## Addendum 2026-12-21 (folio-5xd.2): files a document names before they exist

- **They are watched.** `LatexSources.FindInputs` gives the files the scanned commands name, found and missing. The build service watches both,
  so creating a chapter or a `.bib` starts a build, as does recreating a deleted one. `FindDependencies` and
  `LatexCompileResult.Dependencies` still list existing files only.
- **Which path:** the name with the default extension (`.tex`, `.bib`), and the name as written when it has another extension. A file
  created with no extension at all is not noticed; TeX would read it, but it is rare and would double the watches.
- **Bounded:** at most 64 missing paths per document; the rest is not watched until a build finds them. Each watch covers one name in one folder,
  never a tree. While the folder is missing too, the monitor looks once a second for the file and every 5 s for the folder.
- **The network rule holds:** a missing name goes through `LatexNamedPath` first, so one on another network place is dropped from its text
  alone. Names that no file can have are dropped too.
- **No gap:** a missing file is given to the monitor as known to be missing, so one created before the monitor's first look counts as a change.
- **Not covered:** pictures and listings that do not exist yet, and names built by macros.
- **Platforms:** Core only, no platform service.

## Amendment (2026-12-21, folio-927.10): waiting for the build folder has a limit

A compile waited for the build lock until it was cancelled. The OS frees the lock of a process that ends, but not of one that is
suspended, and a folder that may not be written looks the same. The wait now ends after 6 minutes (`BuildLockTimeout`; a holder that
works is killed after 5) with status `TimedOut` and a message that names the reason. The next compile tries again.
