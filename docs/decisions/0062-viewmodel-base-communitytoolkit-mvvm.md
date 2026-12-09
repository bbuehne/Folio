# 0062. View model base types: CommunityToolkit.Mvvm 8.4.2

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

`Folio.ViewModels` (net10.0, Core only, UI-framework-free) needs `INotifyPropertyChanged` plumbing for window,
tab, banner, status bar and settings view models, and the same code must keep working when the shell moves from
WPF to WinUI 3 (SPEC 3.2). Writing `SetProperty` and change-notification boilerplate by hand for every view model is
repetitive; a source generator removes most of it.

## Decision

Use **CommunityToolkit.Mvvm 8.4.2** (MIT, Microsoft / .NET Foundation, pinned exactly in `Directory.Packages.props`,
listed in `THIRD_PARTY_NOTICES.md`).

- Base class `ObservableObject` (`SetProperty`, `OnPropertyChanged`) for every view model.
- `[ObservableProperty]` partial properties for simple state with no derived properties (`AppViewModel.RecentFiles`,
  `AppViewModel.Theme`). Where a change must also raise other properties (`IsDirty`, `CanSave`, `Title`) the code uses
  explicit `SetProperty`/`OnPropertyChanged` so the notification set is visible in one place.
- Commands are **not** `RelayCommand`/`AsyncRelayCommand`. The command registry (ADR 0064) has its own
  `FolioCommand` (id, display name, gesture, enabled state, async execute with a cancellation token, `ICommand`) because
  the palette and `command.invoke` need those members and a result for disabled commands. The toolkit's attribute
  `[RelayCommand]` is therefore not used.

Facts checked, not assumed:

- The package targets .NET Standard 2.0/2.1 and .NET 6 and is documented as usable from WPF and WinUI 3 alike
  (Microsoft Learn, MVVM Toolkit overview). It references no UI framework, so the architecture test for
  `Folio.ViewModels` still passes.
- Partial-property generation compiles under this repo's SDK (10.0.302, C# latest) with `TreatWarningsAsErrors`: the
  build has zero warnings.
- Version 8.4.2 was the newest on nuget.org on 2026-12-09.

## Consequences

- One small dependency (plus its analyzer/generator, which is build-time only and not shipped).
- A WinUI 3 port reuses every view model unchanged; only bindings change.
- If the generator ever conflicts with a future SDK, the fallback is explicit `SetProperty`, which these classes
  already use for most state.

## Alternatives considered

- **In-house `ObservableObject` and command classes:** about 150 lines, zero dependencies, but every future view model
  would hand-write notifications and we would own the maintenance. The toolkit is small, permissive and in wide use.
- **ReactiveUI, Prism:** much larger, bring their own conventions and schedulers; not needed for plain MVVM.

## References

- SPEC 3.1, 3.2
- ARCHITECTURE 1, 2
- https://learn.microsoft.com/en-us/dotnet/communitytoolkit/mvvm/
- Beads: folio-72m.7
