# 0005. Analyzer baseline: AnalysisLevel=latest, AnalysisMode not Recommended (yet)

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

`Directory.Build.props` sets `TreatWarningsAsErrors=true` for every project
(SPEC 8.1: zero warnings). Turning on a stricter analyzer mode at the same time
would make every new rule violation a build error before there is real code to
tune the rules against. Microsoft's docs:

- `AnalysisLevel=latest` uses the latest released analyzers; rules enabled by
  default for that release run.
- `AnalysisMode` widens the enabled set: `None` < `Default` < `Minimum` <
  `Recommended` < `All`. `Recommended` enables more rules as build warnings.
- `EnforceCodeStyleInBuild` is off by default; when on, IDExxxx style rules
  configured as warnings run on build.

## Decision

- `AnalysisLevel=latest`, `AnalysisMode` left at its default,
  `EnforceCodeStyleInBuild=false` (all in `Directory.Build.props`).
- Code style preferences live in `.editorconfig` as `:suggestion` only.

This is a deliberate first step, not the end state. **Plan to revisit:** once
M1 has real code in Core, ViewModels and App.Wpf, a task (to be created under
the M1 or M8 epic) turns on `AnalysisMode=Recommended`, builds, and for each
rule that fires either fixes the code or sets the rule's severity in
`.editorconfig` with a one-line reason. Then consider
`EnforceCodeStyleInBuild=true`. No rule is silenced without a written reason.

## Consequences

- The day-one build passes with warnings as errors and still runs the default
  CA rules.
- Some useful rules (for example around `ConfigureAwait`, disposal, globalization)
  are not enforced until the revisit task runs; reviewers watch for them.
- `latest` follows the SDK; with the SDK pinned to one feature band
  (ADR 0004; 10.0.4xx since 2026-12-20) the rule set changes only when the SDK does.

## Alternatives considered

- **`AnalysisMode=Recommended` now:** fails the build on day one with
  TreatWarningsAsErrors; tuning rules with no real code is guesswork.
- **`AnalysisLevel=10` (fixed):** more stable but ignores the pinned SDK's
  newer rules; can be adopted if `latest` causes churn.
- **Warnings not as errors:** violates SPEC 8.1.

## References

- SPEC 8.1
- Beads: folio-53h.1
- MSBuild properties (`AnalysisLevel`, `AnalysisMode`, `EnforceCodeStyleInBuild`):
  https://learn.microsoft.com/en-us/dotnet/core/project-sdk/msbuild-props
