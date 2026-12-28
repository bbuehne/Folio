# 0013. Tectonic: download a pinned release on first use, verify SHA-256

- **Status:** Accepted (2026-12-16, ADR 0201; the pin is re-checked when folio-7kw.1 starts)
- **Date:** 2026-12-09

## Context

SPEC 5.5: bundle Tectonic, or download a pinned release on first use into app
data with checksum verification, and record the choice. First-use package
downloads must run in the background with progress and fail with a clear
message, never a hang. Facts checked 2026-12-09 (GitHub API and Tectonic source):

- **Latest release:** `tectonic@0.17.0`, 2026-07-27. Windows assets:
  - `tectonic-0.17.0-x86_64-pc-windows-msvc.zip`, 21,060,223 bytes,
    `sha256:f61ce51f0b0ade1015b7de7ef368541c5424e9756ecbd0d7af97d6d48030845f`
  - `tectonic-0.17.0-x86_64-pc-windows-gnu.zip`, 12,755,716 bytes,
    `sha256:77a0ebba1cc54f6145dbc27377e253c9fffa07eab7c368ff9ef30c2d05557365`
  (digests from the GitHub release asset `digest` field; the release publishes
  no separate checksum file).
- **License:** MIT (`LICENSE`, `Cargo.toml license = "MIT"`).
- **TeX files:** the binary carries no TeX packages. On first compile it reads a
  "bundle". The default is `https://relay.fullyjustified.net/default_bundle_v33.tar`
  (format serial 33), which redirects to `tlextras-2022.0r0.tar`,
  2,881,562,112 bytes (about 2.7 GiB). The "indexed tar" backend downloads an
  index, then fetches **only the files a document needs** with HTTP range
  requests and caches them. 0.17.0 re-checks the remote bundle at most once a
  week.
- **Cache:** under the user cache dir, overridable with `TECTONIC_CACHE_DIR`.
  `-C/--only-cached` compiles from cache only.
- **Offline bundle:** possible. `--bundle` accepts a local directory, `.zip` or
  `.ttb` file; `tectonic -X bundle create` builds a `.ttb` from a TeX Live
  tarball. A full bundle is TeX Live content under many licenses (not audited).

## Decision

- Do **not** bundle Tectonic in the installer. On the first LaTeX compile, Core's
  LaTeX service downloads the pinned **msvc** asset over HTTPS from the GitHub
  release URL into `%LOCALAPPDATA%\Folio\Cache\Tectonic\bin\0.17.0\`, checks
  size and SHA-256 against constants compiled into Folio **before** extracting,
  extracts to a temp folder and renames into place. Mismatch: delete, show an
  error, do not run.
- Run Tectonic with `TECTONIC_CACHE_DIR=%LOCALAPPDATA%\Folio\Cache\Tectonic\cache`
  so its package cache sits under Folio's cache (ADR 0026, 0010) and honours
  `--data-dir`.
- Use the default network bundle (lazy per-file download). Do not ship an
  offline TeX bundle.
- Upgrading Tectonic = changing the pinned version, URL, size and hash in one
  commit, with the LaTeX fixture tests rerun.

**macOS (amendment 2026-12-23, folio-kgc.6).** The same release and the same checks, with the asset of the computer's processor:

- `tectonic-0.17.0-aarch64-apple-darwin.tar.gz`, 21,704,674 bytes,
  `sha256:a3f1cac7c5678f01661a92212f58480ae3b0634115d880dbc59e2953ded45667`
- `tectonic-0.17.0-x86_64-apple-darwin.tar.gz`, 21,790,177 bytes,
  `sha256:7c90ef5b6ddb1eb1937e4337add5237b79338e4b9676459fa91187d24d6cdf80`

Size and digest match the GitHub API and a download. Both link only libraries of the system (`otool -L`); the minimum is macOS 11
(Apple silicon) and 10.12 (Intel). The installer takes only the file `tectonic` out of the archive and makes it runnable for the
user. The real-compile tests pass on Apple silicon. **Not checked:** an Intel Mac, and a sandboxed or notarized app. The
Apple silicon build has only an ad-hoc signature and the Intel build none; macOS marks files a sandboxed app writes as
quarantined, which may stop them from running. That belongs in the shell work. Seen in the unsandboxed app: ADR 0894.

## Consequences

- Users who never open `.tex` files never download anything; the installer and
  every Velopack full package stay about 21 MB smaller.
- Bundling the binary would not make LaTeX work offline anyway: packages still
  download on first compile. First LaTeX use needs network either way.
- Two network phases (binary, then packages) both need progress and clear
  failure messages (SPEC 5.5). Tectonic's own download progress must be parsed
  from its output. Checked in folio-7kw.2 (ADR 0202): 0.17.0 prints one
  `note: downloading <file>` line per file on stdout, but no total, so progress
  is a running file count, not a percentage.
- The release asset is fetched from github.com at runtime; this is allowed by
  SPEC 5.5 and is not a web-layer CDN load (SPEC 2 offline rule).
- **VC++ runtime (checked 2026-12-16, folio-7kw.1, ADR 0202):** the msvc
  `tectonic.exe` imports only Windows system DLLs (`dumpbin /dependents`: kernel32,
  advapi32, api-ms-win-core-synch-l1-2-0, bcryptprimitives, oleaut32, bcrypt,
  ws2_32, crypt32, ntdll, shell32, combase, userenv; no delay loads). No
  `vcruntime140.dll`, `msvcp140.dll` or `api-ms-win-crt-*`: the C runtime is
  static, so the msvc asset stays. Not run on a clean VM or Windows Sandbox;
  the conclusion rests on the import table.
- **Pin re-checked 2026-12-16 (folio-7kw.1):** `tectonic@0.17.0` is still the
  newest stable release (only the rolling `continuous` prerelease is newer); the
  size and digest above match the GitHub API and a download. The pin lives in
  `src/Folio.Core/Latex/TectonicRelease.cs`.
- **CI:** real-compile tests need network for the binary and packages. Cache
  `Cache\Tectonic` (binary + package cache) with `actions/cache`, keyed on the
  Tectonic version and a hash of the LaTeX fixtures. Unit tests of the compile
  service use a fake process. After a warm cache, a test run with `-C` proves
  the fixtures compile without network; a missing package then fails clearly.

## Alternatives considered

- **Bundle the binary in the installer:** works offline for the binary only;
  adds ~21 MB (zipped) to every install for a feature many users never use.
  Revisit if the owner wants LaTeX to start without a binary download.
- **Bundle a full offline TeX bundle:** ~2.7 GiB and mixed TeX Live licenses
  that would need auditing under the SPEC 2 license rule.
- **Use a user-installed TeX distribution:** not what SPEC 2 specifies.

## References

- SPEC 2, 5.5; ARCHITECTURE 8; EXECUTION_PLAN 7; ADR 0010, 0026
- Beads: folio-7kw.1 (Tectonic acquisition), folio-7kw.2 (LaTeX compile service)
- Release and assets: https://github.com/tectonic-typesetting/tectonic/releases/tag/tectonic%400.17.0
- Bundle selection, default URL, local dir/zip/ttb: `crates/bundles/src/lib.rs`,
  indexed tar range requests: `crates/bundles/src/itar.rs`, weekly re-check:
  `crates/bundles/src/cache.rs`, `TECTONIC_CACHE_DIR`: `crates/io_base/src/app_dirs.rs`,
  format serial 33: `crates/engine_xetex/src/lib.rs`, all in
  https://github.com/tectonic-typesetting/tectonic
- Bundle building: https://github.com/tectonic-typesetting/tectonic/tree/master/bundles
- CLI (`--bundle`, `-C`, `--synctex`, `--untrusted`):
  https://tectonic-typesetting.github.io/book/latest/v2cli/compile.html
- First compile downloads and caches: https://tectonic-typesetting.github.io/book/latest/getting-started/first-document.html
- GitHub Actions cache: https://github.com/actions/cache
