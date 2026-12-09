# 0047. Bridge origin check: exact app origin, printable ASCII, two parsers must agree

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ARCHITECTURE 6.4 requires the host to accept messages only from `https` + `app.folio.invalid`
(case-insensitive, no port, no trailing dot). Core repeats the check on the `args.Source` string
(defense in depth). ADR 0017 notes that WebView2 does not normalize a trailing dot. URL parsers
differ on edge cases such as backslashes, userinfo, IDNA mapping and percent-encoding. A check
that relies on one parser inherits its quirks.

## Decision

`OriginValidator.IsAppOrigin(source)` returns true only if all of these hold:

1. every character is printable ASCII (`!` to `~`). Whitespace, controls and any non-ASCII
   character fail, so Unicode case folding (dotless i, long s, Kelvin sign), full-width letters
   and IDNA dot variants never match;
2. the first 25 characters equal `https://app.folio.invalid` ignoring ASCII case only;
3. the next character, if any, is `/`, `?` or `#`. So `:` (any port, even `:443`), `.`
   (trailing dot or a longer host), `@` (userinfo), `\` and everything else fail;
4. `Uri.TryCreate` agrees: scheme `https`, `IdnHost` `app.folio.invalid`, default port, empty
   userinfo.

The page activates its transport only if `location.origin === "https://app.folio.invalid"`
and `window.top === window`, and if reading `top` throws it stays off. The browser serializes
`location.origin` (lower-case host, default port dropped), so a plain string compare suffices
there.

## Consequences

- About 50 hostile variants are unit tested (`OriginValidatorTests`), including the blob and
  view-source wrappers and the document and user-content hosts.
- folio-7aq.2 must pass `args.Source` unchanged and must also check that the sending
  `CoreWebView2` belongs to a tab (6.4). Core cannot see that.

## Alternatives considered

- **`Uri` alone with `OrdinalIgnoreCase` host compare:** `OrdinalIgnoreCase` is not
  ASCII-only, and `Uri` normalizes some inputs (backslashes) instead of rejecting them.
- **Exact ordinal match of the whole prefix:** would reject `HTTPS://APP.FOLIO.INVALID/`, which
  6.4 calls case-insensitive.

## References

- ARCHITECTURE 6.4; ADR 0017; Beads folio-7aq.1, folio-7aq.2.
- `src/Folio.Core/Bridge/OriginValidator.cs`, `tests/Folio.Core.Tests/Bridge/OriginValidatorTests.cs`,
  `src/Folio.Web/src/bridge/guards.ts`.
