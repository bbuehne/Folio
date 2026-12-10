# agent-sim

Rewrites a file repeatedly, the way AI agents and editors do, so Folio's external change detection (SPEC 5.4) can be tested. Node 20+ ESM, no dependencies, no build step.

```
node tools/agent-sim/agent-sim.mjs --from fixtures/encoding/utf16le-bom-crlf.md --pattern mixed --count 30 --interval-ms 200 --json
node tools/agent-sim/agent-sim.mjs C:\scratch\notes.md --pattern temp-rename --count 100 --burst 10 --interval-ms 100 --seed 42
node tools/agent-sim/agent-sim.mjs --from fixtures/markdown/kitchen-sink.md --work-dir C:\scratch\run1 --pattern delete-create --delay-ms 2000 --count 3
```

Run `--help` for all options. Exit codes: `0` ok, `1` runtime error (message on stderr), `2` usage error, `3` refused because the target is inside `fixtures/`.

## Safety

The tool resolves real paths (symlinks and junctions included) and refuses anything inside the repo's `fixtures/` folder. Use `--from <fixture>` to copy a fixture into `--work-dir` (default: a fresh `folio-agent-sim-*` dir under the OS temp folder) and rewrite the copy. The copy keeps the fixture's file name, and the start event reports its path.

## Save patterns (`--pattern`)

| Pattern | What happens on disk |
|---|---|
| `inplace` | Open with truncate, write, close (one step). |
| `truncate-write` | Truncate to 0 bytes, wait `--gap-ms`, then write. A zero-byte file is visible in between. |
| `temp-rename` | Write a temp file in the same folder, `rename` over the target (atomic replace, the target never disappears). |
| `temp-delete-rename` | Write temp, delete target, wait `--gap-ms`, rename temp to target (delete+create gap). |
| `delete-create` | Delete target, wait `--delay-ms` (default 500), create it again. Tests "reappears within a few seconds". |
| `rename-away` | Rename target to `<name>.moved-<seq>`. It never comes back; the run stops after this write. |
| `stream-append` | One save made of many small appends (`--stream-chunks`, `--stream-gap-ms`), like an agent streaming output. Always uses the `append` mutation. |
| `noop` | Rewrite identical bytes. The app must ignore it (content hash unchanged). |
| `vscode` | VS Code default save: open with truncate, write, `fsync`, close. Same file, no rename. |
| `git-checkout` | `git checkout`/`restore`: unlink, immediately exclusive-create the new file, set mtime. New file identity, no gap. |
| `vim` | Vim with `backupcopy=no`: rename original to `name~`, wait `--gap-ms`, write a fresh file, delete the backup. |
| `mixed` (default) | Cycles through all of the above except `rename-away`. |

The VS Code, git and vim descriptions are our model of what those tools do, not captures from the real programs.

## Content mutations (`--mutation`)

`append` (1-3 lines), `modify-middle`, `insert-heading` (`## Agent heading N` at a random line), `replace` (whole content), or `mixed` (default, chosen with the seeded PRNG). Everything is deterministic for a given `--seed` and input file.

Mutation is byte-aware. The tool detects the BOM (UTF-8, UTF-16 LE/BE) and keeps it, writes in the same encoding, keeps each existing line's own terminator (CRLF/LF/CR, so mixed files stay mixed), uses the dominant style for new lines, and keeps a missing trailing newline missing. `--mutate-encoding` rotates utf8, utf8bom, utf16le, utf16be on every write; `--mutate-eol` alternates CRLF and LF. Files that are not valid text in the detected encoding are rejected.

## Timing

`--count N` total writes, `--interval-ms` between writes (or between bursts), `--burst N` writes back-to-back with no delay, `--jitter-ms` adds 0..N random ms (seeded).

## Output

Human log by default; the last line is `final sha256: <hex>`. With `--json`, one JSON object per line:

```
{"type":"start","timestamp":"...","path":"...","bytes":1234,"sha256":"...","encoding":"utf16le",...}
{"type":"write","seq":3,"pattern":"vscode","mutation":"modify-middle","timestamp":"...","path":"...","sha256AfterWrite":"...","bytes":2056,"targetExists":true}
{"type":"final","path":"...","writes":30,"finalSha256":"...","targetExists":true,"stoppedEarly":false}
```

After each write the tool reads the file back and verifies it matches what it intended to write (it fails with exit 1 if something else modified it). `finalSha256` is the hash the app should end up showing; it is `null` after `rename-away`. Each retry also emits a `retry` event (so a collision is never hidden). A write that needed retries also carries `retries` and `transientErrors`.

## Windows behaviour (observed, Windows 11, Node 24)

Everything above runs on Windows. With nothing else holding the file, all patterns succeed, including `rename` over an existing file (Node uses a replacing move). The edge cases appear when another process has the target open. We held the file with .NET `FileShare.ReadWrite` (no `FileShare.Delete`), which is the .NET default for `File.OpenRead`/`FileStream` readers:

| Pattern | Result while a reader holds the file without `FileShare.Delete` |
|---|---|
| `inplace`, `truncate-write`, `noop`, `vscode`, `stream-append` | Succeed (writers are allowed by `FileShare.ReadWrite`). |
| `temp-rename` | `EPERM` on the rename over the target. |
| `temp-delete-rename`, `delete-create`, `git-checkout`, `rename-away`, `vim` | `EBUSY` on the delete or rename. |

The simulator retries `EPERM`/`EBUSY`/`EACCES` (`--retries`, default 200 so a 5 s budget with `--retry-delay-ms` default 25; every retry is emitted as a `{"type":"retry","seq","label","code","attempt","maxRetries"}` event) and exits 1 with the error if retries run out. Real agents hit the same errors, and the app must cope: open watched files with `FileShare.ReadWrite | FileShare.Delete`, read quickly, and never hold handles open across saves. Node's own readers already share delete access, so these errors only appear when the app (or an antivirus/indexer) holds a handle without it.

Other Windows notes: `fs.watch` reports a rename as a `rename` event for both names; polling an absent file with `existsSync` during `delete-create`/`vim` sees the gap reliably for gaps of a few ms or more; a failed `temp-*` write cleans up its temp file.

## Tests

`node --test "tools/**/*.test.mjs"` (Node 24 does not accept a bare directory argument; `node --test` run from inside `tools/` also works).
