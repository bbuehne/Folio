# 0722. `folio` on PATH: a NativeAOT launcher alone in `current\bin`, added to the user's PATH

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11

## Context

folio-4x5.3: a per-user `folio` command, and `folio --wait file` must work as git's editor
(`git config core.editor "folio --wait"`). Velopack 1.2.161 has no PATH or command-alias feature (Context7, Velopack
docs, 2026-12-11; its only launcher is the root stub, which does not wait, ADR 0721). Git for Windows runs an editor
command with arguments through its `sh`, which finds `folio.exe` on PATH but not `folio.cmd`. `current\` itself holds
the self-contained .NET runtime, WebView2Loader.dll and createdump.exe: putting it on PATH would make those DLLs and exes
visible to every program that searches PATH.

## Decision

- **Launcher:** a new project `src/Folio.Cli` (assembly `folio`, no Folio references) published NativeAOT by
  `Pack-Folio.ps1` to `current\bin\folio.exe` (about 1 MB; the folder holds nothing else, the script checks it). It:
  - is a GUI-subsystem exe like Folio.exe, so every caller treats `folio` exactly like `Folio.exe` (git waits; cmd and
    PowerShell do not wait for a GUI program, as before, ADR 0070);
  - starts `..\Folio.exe` with `CreateProcessW`, passing its own raw command line tail character for character (only the
    program name is replaced, always quoted), waits, and returns Folio's exit code; 3 if Folio.exe is missing or cannot
    start (ADR 0040);
  - hands redirected standard handles (git, pipes, `folio mcp` clients) to Folio.exe; otherwise attaches to the caller's
    console so Folio.exe's own `AttachConsole(ATTACH_PARENT_PROCESS)` finds it (`--help`, `--version`, errors);
  - ignores Ctrl+C/Ctrl+Break itself (a .NET handler, not the inherited "ignore" flag) so Folio.exe's `--wait` handling
    (exit 6, ADR 0150) decides.
- **PATH:** the install and after-update hooks append `<root>\current\bin` to `HKCU\Environment\Path` if it is not there;
  the uninstall hook removes it. Editing is byte-exact for everything else: other entries keep order, spelling, quotes,
  `%VAR%` references and empty segments; the value keeps its type (REG_EXPAND_SZ or REG_SZ; a missing value is created as
  REG_EXPAND_SZ; any other type is left alone). Segments split at `;` outside quotes; comparison ignores case, quotes and a
  trailing backslash. A list ending in `;` keeps ending in one, so remove(add(x)) == x. If removal leaves the value empty it
  is deleted. A `WM_SETTINGCHANGE` "Environment" broadcast follows a change (new terminals started from Explorer see it;
  open terminals do not, as with every installer).
- **Toolchain:** NativeAOT needs the MSVC linker (Visual Studio Build Tools; present on `windows-latest`). The SDK's implicit
  ILCompiler 10.0.10 is flagged by NuGet audit (GHSA-p3jp-9v83-76w9, Brotli decoder, fixed in 10.0.14), so the script
  publishes with `RuntimeFrameworkVersion=10.0.16`, which makes the SDK use the patched ILCompiler and NativeAOT runtime.
  Normal builds of `Folio.Cli` are plain IL (`PublishAot` only with `-p:FolioPublishLauncher=true`), with the AOT and trim
  analyzers on. Central package management forbids pinning an implicit package, and an explicit `PackageReference` to
  ILCompiler failed with the .NET 10 SDK ("PrivateSdkAssemblies ItemGroup is required").
- **Tests:** `tests/Folio.Cli.Tests` runs the launcher as a process in a temporary layout with a test double
  (`tests/Folio.Cli.TestEditor`) as `Folio.exe`, including a real `git commit` with `GIT_EDITOR="folio --wait"` and `bin`
  on PATH (git isolated from system and global config). `Pack-Folio.ps1` reruns the same tests against the published
  NativeAOT `folio.exe` (`FOLIO_LAUNCHER_UNDER_TEST`). The real Folio.exe as git editor stays covered by the FlaUI test
  of ADR 0150.

## Consequences

- `folio`, `folio --wait`, `folio mcp`, `folio --version` work from any shell and from git once a new terminal is opened
  after install.
- One extra short-lived process per launch (the launcher), and the updater kills a waiting launcher together with Folio
  when it applies an update (it does so only after Folio's exit flow, ADR 0703).
- Packaging needs the MSVC linker; a machine without it cannot pack.
- The self-contained Folio.exe is still built on the SDK's 10.0.10 runtime pack, which the same advisory lists; that is
  outside this task and filed as a Beads issue.

## Alternatives considered

- **`current\` on PATH:** no extra binary, but exposes the runtime DLLs, WebView2Loader.dll and createdump.exe to every
  PATH search.
- **`folio.cmd`:** not found by git's `sh`; batch files also mangle some arguments and ask "Terminate batch job?".
- **A console-subsystem launcher:** synchronous output in cmd, but a terminal would stay blocked while a `folio x.md`
  launch becomes the primary, and a console window flashes when started from Explorer or Run.
- **A .NET Framework 4.8 launcher:** tiny and no native toolchain, but another runtime in the repository and slower start.
- **Velopack's stub:** does not wait or forward the exit code (ADR 0721).

## References

- SPEC 5.9; ADR 0040, 0070, 0150, 0700, 0703, 0721, 0723, 0724; Beads folio-4x5.3
- https://learn.microsoft.com/dotnet/core/deploying/native-aot/
- https://github.com/advisories/GHSA-p3jp-9v83-76w9

## Amendment (2026-12-11, folio-4x5.12, owner decision q15)

The install and after-update hooks no longer add `current\bin` unconditionally: the entry follows the opt-in setting
`shell.folioOnPath` (default off), offered by the first-run Welcome and the Settings window, and an older install's entry is
kept by a one-time migration. See ADR 0724 (amendment) and ADR 0731. The launcher and the PATH editing rules are unchanged.

## Addendum (2026-12-21, folio-yzu.2): quotes in PATH, and a length limit

- **Correction.** The decision above says entries split at `;` outside quotes. Checked on Windows 11 (build 26200) with a throwaway folder:
  `SearchPath`, `CreateProcess` and Windows PowerShell split at every `;` and do not read quotes in PATH at all; only `cmd.exe` reads them,
  and it finds nothing behind a quote that is never closed. Folio followed the `cmd` rule, so one unmatched `"` anywhere before its entry
  hid the entry: it was added again at every start and could not be removed.
- **Decision.** Every `;` separates. The one entry that spans separators is Folio's own when its folder has a `;` in its name; it is
  written, and recognised, in quotes. Adding is therefore idempotent whatever else is in the list, and removing (the setting turned
  off, or uninstall) takes out every copy, including the ones added before this fix, leaving everything else byte for byte. Folio does
  not repair the unmatched quote; until the user does, `folio` is found by programs and PowerShell but not by `cmd`.
- **Repeated copies are left while the setting is on.** Folio adds no more of them; it rewrites PATH only to add or remove its entry.
- **Length.** If the value would exceed 8,191 characters (what `cmd.exe` can work with; a variable may have 32,767) the entry is not
  added: `UserPathChange.TooLong`, in the log like the other outcomes. A longer existing value is left alone and an entry in it can
  still be removed.
- **Platforms:** Windows only: the registry value, `;` and `cmd`'s quotes. macOS and Linux separate with `:` and have no quoting; how the
  `folio` command gets on PATH there is not decided here (ADR 0842).
