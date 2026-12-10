# 0163. Settings and autosave are attached to `AppViewModel` after construction

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09
- **Task:** folio-72m.14.

## Decision

- `AppViewModel` gets its `SettingsStore` and `ISettingsPresenter` through `AttachSettings(store, presenter, time)`, called once by `PrimaryShell` after the window manager exists and before windows are created, like `AttachSession` (ADR 0100). The constructor did not change.
- `AttachSettings` creates `AutosaveService` and starts tracking tabs that already exist. `app.settings` is disabled until it is called.
- The store is a Core type and `ViewModels` references Core, so the layering (ADR 0029, SPEC 3) is unchanged. The window itself is behind `ISettingsPresenter`; WPF types stay in `Folio.App.Wpf`.

## Why

- Other tasks edit the `AppViewModel` constructor call sites and `PrimaryShell` at the same time. An attach method keeps this change to one added line there and does not break existing tests that build `AppViewModel` without settings.
- Tests of everything else keep running without a settings store.

## Consequences

- An `AppViewModel` without settings has no autosave and no Settings command. That is the state of every existing test and of automation-only setups.
- `AttachSettings` throws if called twice.
