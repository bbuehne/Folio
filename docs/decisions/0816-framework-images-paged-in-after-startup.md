# 0816. Framework images are paged in off the UI thread after startup

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-8gx.11 (Find in Files first-layout stall on CI). Related: ADR 0505, 0092, 0134.

## Context

`FindInFilesPanelTests` failed once on a GitHub `windows-latest` runner (CI run 48926255877, 4 logical CPUs): the UI thread
was unavailable for 273 ms against the 250 ms bound. It never failed locally. The stall sampler (folio-72m.29) recorded:

- the UI thread in `Waiting/Executive` in all 7 snapshots, with about 17.5 ms of CPU across 173 ms sampled, no other
  thread of the process in the way, no lock (no `Monitor.Enter` on the stack), no GC;
- the stall from +7 ms, with no dispatcher operation or message seen since the measurement began. The UI thread was still
  in the test's synchronous code after the probe started: `vm.Open("hit")`. That call sets the query (the `TextBox`), the
  status line and the results of a new search, so it is the first use in the process of the Fluent `TextBox`, `TreeView`
  and text code.
- two stacks whose innermost frame is in `PresentationFramework.dll` itself (`+0x292F70`, `+0x224DD0`), both 16-byte
  aligned, so both at the first instruction of a method.

A thread in a kernel wait has its user-mode instruction pointer in a system call stub (`ntdll`) when it waits on a lock,
event, I/O or sleep. The sampler shows exactly that locally for a `Thread.Sleep` on the UI thread
(`ntdll.dll+0x161444 < ... KERNELBASE`). An instruction pointer in ordinary ReadyToRun code, at a method's first
instruction, means the thread entered the kernel on a page fault there: an instruction fetch from a code page of
`PresentationFramework.dll` that was not in memory. On a fresh CI runner nothing is cached, so each such fault is a
synchronous read from the VM's disk. Locally the framework images are in memory and the faults are soft (microseconds).

**Local reproduction.** The machine's own framework files are warm and cannot be evicted without administrator rights. A
copy of the 10.0.16 runtime made with unbuffered copies (`robocopy /J`), used through `DOTNET_ROOT`, has never been
mapped as an image, so its code pages are read from disk on first touch, as on CI. One run of the test each:

| Runtime | Hard page faults in the measured window | Open on the UI thread |
|---|---|---|
| Installed (warm) | 29 | 6 ms |
| Fresh copy, no warm-up | 372 / 422 | 8-11 ms |
| Fresh copy, this warm-up first | 105 | 8 ms |

On the local NVMe disk 400 faults cost a few ms, so the stall's length did not reproduce; on the runner's disk they cost
hundreds of ms. The remaining 105 faults are in images loaded after the warm-up in the test process (wpfgfx, D3DCompiler,
System.Text.Json and others), which the app has already loaded when its warm-up runs.

What is not proven: that the CI stall was page faults. The evidence above is consistent with nothing else found, but the
runner was not traced. The sampler now records the proof directly (see Diagnostics).

## Decision

- `FrameworkImageWarmup` (App.Wpf, `Services/`) runs once per process, started at `ApplicationIdle` after the first window
  painted (beside the recent-list prune of ADR 0182), on a thread of its own in Windows background mode (low CPU, I/O and
  memory priority). It loads the WPF assemblies the shell uses (PresentationFramework, PresentationCore, WindowsBase,
  System.Xaml, PresentationFramework.Fluent), then reads one byte of every committed, readable page of every image loaded
  from the .NET and WPF framework folders (the app folder when self-contained), largest first, at most 128 MB. The page
  faults and their disk reads happen on that thread. The pages join the working set as shared image pages; no private
  memory is used, and if Windows trims them they stay in its standby cache, where a touch is a soft fault.
  About 67 MB in 46 images in the test process (99-182 ms cold on NVMe, 5 ms warm); 82 MB in 74 images in the app
  (26 ms warm).
- The test fixture `WpfUiThread` runs the same warm-up, to the end, before the first test, as the app does after its first
  paint. It waits for it because a test opens its first window at once, where a user needs seconds to reach a panel.
- **The 250 ms bound is unchanged.**

### Alternatives considered

- **`PrefetchVirtualMemory`** on the image ranges: tried first and measured not to help. After it (67 MB, about 110 ms),
  touching the images still took 10,705 hard faults, against 8,297 without it. The documentation says nothing about image
  mappings.
- **Show the panel once before measuring**, or measure only after the first layout: hides the cost from the test and leaves
  the app's first Ctrl+Shift+F on a cold machine as slow as before.
- **Raise the bound**: no; the cost was moved, not accepted.
- **Rely on the Windows prefetcher**: it learns the pages an app touches in its first seconds after launch, not a panel
  opened later, and only from the second launch on.

## Diagnostics

- `NativeStack` prefixes each captured stack with whether the page of the innermost instruction is in the working set
  (`QueryWorkingSetEx`): "ip page NOT resident: page fault in progress" is the direct proof.
- `UiStallSampler` reports the process's hard page faults (from the same `SYSTEM_PROCESS_INFORMATION` it already reads)
  between the first and last snapshot of the longest stall; `UiResponsiveness` reports them for the whole window.
- `FindInFilesPanelTests` logs how long `Open` took on the UI thread and the warm-up's size and time.

## Consequences

- One background pass of disk reads (tens of MB) per boot when the framework is not cached; nothing measurable when it is.
- Images loaded after the warm-up (a feature's first assembly load) are not covered.
- If the CI stall recurs with the warm-up in place, the new diagnostics say whether it is still page faults (and the hard
  fault count says how many); then the next step is covering later-loaded images or the specific images named.

## References

- SPEC 5.7; ADR 0092, 0134, 0182, 0505; Beads folio-8gx.11, folio-00c, folio-8t9.
- Win32: `PrefetchVirtualMemory`, `QueryWorkingSetEx`, `SetThreadPriority(THREAD_MODE_BACKGROUND_BEGIN)`, `VirtualQuery`.
