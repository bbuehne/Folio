# bridge

Page side of Bridge v1 (ARCHITECTURE 6.7). The host side is `src/Folio.Core/Bridge`.

## Source of truth and regeneration

`protocol.ts` defines the envelope, the constants and every message (`ProtocolMap`). Both
sides are generated or checked from it. After any change to `protocol.ts`, run this from the
repository root:

```
pnpm --dir src/Folio.Web run gen:bridge
```

This one command:

1. writes `generated/bridge.schema.json` (ts-json-schema-generator), and
2. runs `tools/Folio.BridgeGen`, which writes `src/Folio.Core/Bridge/Generated/*.g.cs`:
   records, enums with JSON converters, constants, the `BridgeMessages` registry and the
   System.Text.Json source-generation context.

Commit `protocol.ts` together with both outputs. CI runs the same command and fails if the
result differs from the commit. BridgeGen supports only a small subset of JSON Schema and stops
with an error on anything else, so a construct C# cannot represent fails loudly.

## Modules

| File | Purpose |
| --- | --- |
| `protocol.ts` | Types only: the wire format (ADR 0045 to 0049). |
| `catalogue.ts` | `PROTOCOL` constants and the `MESSAGES` catalogue at run time, checked by the compiler against `ProtocolMap`. |
| `envelope.ts` | Envelope validation (mirrors `EnvelopeCodec`) and serialization. Outgoing strings are made well-formed (ADR 0046). |
| `transfer.ts` | Chunked transfers: split with the surrogate-pair rule, reassembly with a SHA-256 check (ADR 0045). |
| `text.ts` | `lfSha256` (pre-save hash, equal to `TextDocument.ComputeLfNormalizedSha256()`), UTF-8 length, `toWellFormed`. |
| `monaco.ts` | `fromMonacoChanges`: Monaco content changes to `doc.changed` edits (ADR 0049). No Monaco import. |
| `transport.ts` | `BridgeTransport`, `WebView2Transport` over `window.chrome.webview`, `WebKitTransport` for a WKWebView (ADR 0884), `TestTransport` for Vitest. |
| `webHost.ts` | Which web view the bundle is built for, and the app origin there. Fixed by the build (`FOLIO_WEB_HOST`). |
| `guards.ts` | `createBridgeTransport`: a transport only in the top window of the app origin, inside the web view the bundle is built for. |
| `client.ts` | `BridgeClient`: handshake, correlation, timeouts, chunking, ordered dispatch, typed `emit`/`on`/`handle`. |

## Use

```ts
const transport = createBridgeTransport(window);
if (transport !== undefined) {
  const client = new BridgeClient(transport, { buildId });
  client.handle('doc.flush', async ({ docId }) => ({ version, ...(await lfSha256(textOf(docId))) }));
  client.on('theme.changed', applyTheme);
  const hello = await client.connect();
}
```

Register handlers before `connect()`: the host may send requests right behind its hello reply.

The host feeds `WebMessageReceived` into `BridgeEndpoint.ReceiveAsync(args.Source,
args.WebMessageAsJson)` and sends with `PostWebMessageAsJson` (`src/Folio.App.Wpf/WebHost`, folio-7aq.2,
ADR 0090). `src/host/pageHost.ts` registers the document handlers before `connect()` and routes them to the Monaco
`EditorSession` (`src/editor/`, ADR 0120 to 0124).

## Tests

- `tests/unit/bridge/*.test.ts` (Vitest) and `tests/Folio.Core.Tests/Bridge` (xUnit).
- Both read the golden files in `tests/bridge-contract`: valid, invalid and tolerant envelopes,
  a chunked transfer, the `lfSha256` cases and the `doc.changed` apply cases.
