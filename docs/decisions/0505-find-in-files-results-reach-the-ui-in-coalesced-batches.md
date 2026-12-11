# 0505. Find in Files results reach the UI thread in coalesced batches, sorted by path

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.6

## Context

The engine streams one `FileSearchResult` per file from the thread pool, in completion order, up to 10,000 matches
(ADR 0501, 0503). Posting each result to the UI thread would queue thousands of dispatcher operations; building every row at
the end would show nothing until the search ends and then stall. SPEC 5.7: the panel must stay responsive.

## Decision

- One pump task per run reads `Results` on the thread pool into a pending list guarded by a lock. It posts a delivery to the
  UI thread (`IUiDispatcher.Post`) only when none is queued, so at most one delivery is ever waiting: the UI thread takes
  whatever arrived since the last one (natural back-pressure, no timer).
- A delivery adds at most 200 files (`MaxFilesPerDelivery`) and queues itself again for the rest, so one delivery's work is
  bounded even when the UI thread fell behind.
- Files are inserted at their place by relative path (ordinal ignoring case; ordinal as tie-break) with a binary search, so
  the tree is sorted while it fills. Matches stay in file order; file rows start expanded.
- Every run has a generation number. Starting a search (or a folder change) bumps it and clears the pending list; results
  and the summary of older runs are dropped when they arrive. The summary is applied only after the last pending result of
  its run is shown, so the counts and the status line always agree with the tree.
- The results tree virtualizes (`VirtualizingPanel.IsVirtualizing`, recycling, item scrolling): only visible rows get
  containers.

## Measured

- `FindInFilesPanelTests` (App.Wpf.Tests, real WPF dispatcher, the panel shown in an off-screen window): 400 files with 30
  matches each, capped at 10,000 matches, stream into the tree with the UI thread's longest wait for a posted message under
  the 250 ms bound used for large documents (ADR 0092, 0134). Debug build, warm disk; numbers of the run in PROGRESS.
- `FindInFilesViewModelTests`: the same search posts fewer UI operations than there are files and never has more than two
  queued at once (one delivery plus the summary).
- Not measured: a cold disk, a network folder, Release builds, real tens-of-thousands-of-file trees through the panel (the
  engine alone was measured in ADR 0501).

## Alternatives considered

- **A timer that flushes every N ms:** adds latency to the first result and a timer per panel; coalescing gives the batching
  without either.
- **`IProgress<T>` / a synchronization context in the engine:** rejected in ADR 0503; the view model owns marshalling.

## References

- SPEC 5.7; ADR 0092, 0134, 0501, 0503; Beads folio-y2u.6

## Amendment (2026-12-11, folio-00c)
A delivery also stops once it has run for `DeliveryBudget` (15 ms), after the file that crossed it, and puts the rest back at the front of the queue in order. With the 200-file cap alone, one delivery took about 450 ms on the CI runner (UI-thread CPU 422 ms: tree inserts and match rows) and failed the 250 ms responsiveness check in 2 of 4 runs. Tested in `FindInFilesViewModelTests.A_delivery_stops_adding_files_once_its_time_budget_is_spent_and_the_rest_follow_in_order` (fails without the budget).
