# generate-large

Generates a large text file for large-file tests (SPEC 5.10: open a 50 MB text file without freezing). Node 20+ ESM, no dependencies.

```
node tools/largefile/generate-large.mjs                                  # 50 MB markdown into the OS temp dir
node tools/largefile/generate-large.mjs --size 200MB --kind log --out C:\scratch\big.log --seed 7
node tools/largefile/generate-large.mjs --size 10MB --kind csv --eol crlf --json
```

| Option | Meaning |
|---|---|
| `--size` | `10MB`, `50MB`, `200MB`, `1GB`, or plain bytes. Binary units (1MB = 1,048,576 bytes). Default `50MB`. |
| `--kind` | `markdown` (headings, lists, code, tables, quotes), `plain`, `csv` (header + quoted fields), `log` (timestamped lines). Default `markdown`. |
| `--seed` | PRNG seed (default 1). Same seed, kind, size and eol give identical bytes (and SHA-256). |
| `--out` | Output path (default `<os temp>/folio-large-<kind>-<size>.<ext>`). Overwritten if it exists. |
| `--eol` | `lf` (default) or `crlf`. |
| `--json` | One JSON summary line: path, bytes, sha256, seconds, peakRssBytes. |

The output is UTF-8 with some accented, CJK, Arabic and emoji text, no NULs, ending with a newline. The size is met or exceeded by less than about 0.01% (generation stops at a chunk boundary).

Memory: the file is generated and written in 256 KiB chunks. V8's default young generation would otherwise let resident memory climb to about 150 MB, so when run as a CLI the script re-executes itself once with `--max-semi-space-size=1` (set `FOLIO_LARGEFILE_NO_REEXEC=1` to skip). Measured peak RSS is about 90 MB for 200 MB. Calling `generate()` from another module skips that re-exec.

Speed (Windows 11, Node 24): 50 MB in about 0.7 s, 200 MB in about 3-4 s.

Safety: exit code 3 and nothing written if the output path (after resolving symlinks) is inside the repo's `fixtures/` folder. Exit codes: 0 ok, 1 error, 2 usage error.

Tests: `node --test "tools/**/*.test.mjs"`.
