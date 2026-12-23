# 0852. Local WebView2 runs check the integrated-GPU pin

- **Status:** Accepted (revisit)
- **Date:** 2026-12-21
- **Task:** folio-wax

## Context

The AMD discrete-GPU driver (amdkmdag.sys, bug check 0x3B) blue-screened this PC on 12-10, 12-16 and 12-20 while msedgewebview2.exe
ran. The owner's mitigation pins msedgewebview2.exe to the integrated GPU in Windows Graphics settings. Windows stores that as one
value per exe path under `HKCU\Software\Microsoft\DirectX\UserGpuPreferences`, named by the full path of a runtime version folder
(`C:\Program Files (x86)\Microsoft\EdgeWebView\Application\<version>\msedgewebview2.exe`) with data such as
`SpecificAdapter=...;GpuPreference=1073741824;`. WebView2 auto-updates into a new version folder, so the pin silently lapsed on
12-20 and the next window test ran on the discrete GPU.

## Decision

- One read-only guard, `tools/Folio.Snap/GpuPinGuard.cs` (namespace `Folio.GpuPin`), compiled into Folio.Snap and linked as source
  into `Folio.UiTests` and `Folio.App.Wpf.Tests` (the pattern `WindowSizing.cs` already uses). No new project, and nothing in Core,
  ViewModels or the shipped app changes, so layering is untouched.
- The decision (`GpuPinGuard.Evaluate`) is a pure function of: on CI or not (`CI` or `GITHUB_ACTIONS` set), the override variable,
  the version-named folders under the runtime's `Application` folder, and the preference values.
  1. CI: allowed.
  2. `FOLIO_SKIP_GPU_PIN_CHECK=1`: allowed (for an owner who knows; documented in the Snap README).
  3. No `msedgewebview2.exe` entry at all: allowed (a machine without the mitigation is not blocked).
  4. No version-named runtime folder: allowed (nothing to compare with).
  5. Entries exist but none for the newest installed version (compared as versions, not text): **refused**. The message names the
     newest version, the version that had the pin, and the fix: Settings > System > Display > Graphics > Add desktop app > the
     newest exe path > the same GPU as the existing entry.
  6. The newest entry's `SpecificAdapter` differs from the most recent older entry's: **refused** (a wrong GPU choice).
- `GpuPinGuard.ReadMachine` opens the key read-only (`Registry.CurrentUser.OpenSubKey(key, writable: false)`); nothing is written.
- Wiring: `Folio.Snap` before it launches Folio (exit code 4, nothing run); `FolioApp.Launch` in `Folio.UiTests`; the assembly
  fixture `WpfUiThread` in `Folio.App.Wpf.Tests`, which every real-WebView2 test uses. In the fixtures the guard **throws** with its
  message, so the run stops; it is not a skip. A side effect: the pure-WPF tests that also use `WpfUiThread` fail too while the pin has
  lapsed. That is accepted; one fix (re-adding the pin) clears them all.

## Consequences

- The Windows Graphics setting stays the owner's to change; the guard only reads and tells.
  **Update 2026-12-23 (owner, q77):** `tools/gpu-pin/Update-GpuPin.ps1` copies the choice to a new version, by hand or from a scheduled task at
  sign-in that the owner installs. It never replaces a choice, and the guard stays: WebView2 can update while someone is signed in.
- Version-only matching: it cannot know the pin names the integrated GPU, only that it matches the earlier entries (6).
- Not verified: the guard throwing inside a real xUnit fixture run (WebView2 tests were not run for this change, by design).

## Platforms

- **Logic:** the decision is plain C# over strings (`GpuPinInputs`), unit tested with fake machines.
- **Platform services:** Windows only: HKCU registry read and the WebView2 runtime folder. Test tooling, not shipped.
- **macOS:** not applicable (no WebView2; WKWebView has no per-process GPU pin); the check does not compile into any macOS target.
- **iOS companion (iPhone, iPad):** not applicable.
- **Linux (later):** not applicable.
