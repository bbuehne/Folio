import { existsSync, readdirSync, readFileSync, realpathSync } from 'node:fs';
import { resolve } from 'node:path';
import { defineConfig, type Plugin } from 'vite';

/** The fields of an output chunk the notices plugin reads. */
interface OutputChunk {
  readonly type: 'chunk';
  readonly fileName: string;
  readonly isEntry: boolean;
  readonly imports: readonly string[];
  readonly dynamicImports: readonly string[];
  readonly moduleIds: readonly string[];
}

/**
 * Ships Monaco's license and its third-party notices next to the bundle (MIT requires the notice
 * to travel with copies; minification drops the source headers). THIRD_PARTY_NOTICES.md points here.
 */
function monacoNotices(): Plugin {
  const dir = resolve(import.meta.dirname, 'node_modules/monaco-editor');
  return {
    name: 'folio-monaco-notices',
    apply: 'build',
    generateBundle() {
      for (const [from, to] of [
        ['LICENSE', 'licenses/monaco-editor/LICENSE.txt'],
        ['ThirdPartyNotices.txt', 'licenses/monaco-editor/ThirdPartyNotices.txt'],
      ] as const) {
        this.emitFile({ type: 'asset', fileName: to, source: readFileSync(resolve(dir, from), 'utf8') });
      }

      // DOMPurify (folio-7aq.5) is dual-licensed MPL-2.0 OR Apache-2.0; Folio uses it under Apache-2.0,
      // which also asks for the license text to travel with the minified copy.
      this.emitFile({
        type: 'asset',
        fileName: 'licenses/dompurify/LICENSE.txt',
        source: readFileSync(resolve(import.meta.dirname, 'node_modules/dompurify/LICENSE'), 'utf8'),
      });
    },
  };
}

/**
 * KaTeX's stylesheet lists each font as woff2, woff and ttf. WebView2 (Chromium) always takes woff2, so
 * the woff and ttf fallbacks would only add about 950 KB of unused files to dist (ADR 0263). This drops
 * them from the `src:` lists before Vite resolves the URLs, so only the woff2 files are emitted.
 */
function katexWoff2Only(): Plugin {
  return {
    name: 'folio-katex-woff2-only',
    enforce: 'pre',
    transform(code, id) {
      // `?inline` too: the HTML export's copy of the stylesheet (src/export/styles.ts, ADR 0602) embeds the woff2 files only.
      if (!/[\\/]katex[\\/]dist[\\/]katex(?:\.min)?\.css(?:\?.*)?$/.test(id)) return null;
      const out = code.replace(/,\s*url\([^)]*\.(?:woff|ttf)\)\s*format\("(?:woff|truetype)"\)/g, '');
      if (/\.(?:woff|ttf)\)/.test(out)) throw new Error('katexWoff2Only: a woff/ttf font URL is left in katex.css; the stylesheet format changed.');
      return { code: out, map: null };
    },
  };
}

/**
 * License texts that must travel with the minified copies of KaTeX and Shiki (MIT) and of topojson-client and
 * world-atlas (ISC; in the map chunk, ADR 0333, 0878).
 */
function renderNotices(): Plugin {
  const files: [string, string][] = [
    ['node_modules/katex/LICENSE', 'licenses/katex/LICENSE.txt'],
    ['node_modules/shiki/LICENSE', 'licenses/shiki/LICENSE.txt'],
    ['node_modules/topojson-client/LICENSE', 'licenses/topojson-client/LICENSE.txt'],
    ['node_modules/world-atlas/LICENSE', 'licenses/world-atlas/LICENSE.txt'],
  ];
  return {
    name: 'folio-render-notices',
    apply: 'build',
    generateBundle() {
      for (const [from, to] of files) this.emitFile({ type: 'asset', fileName: to, source: readFileSync(resolve(import.meta.dirname, from), 'utf8') });
      this.emitFile({
        type: 'asset',
        fileName: 'licenses/katex/FONTS.txt',
        source:
          'The KaTeX fonts (assets/KaTeX_*.woff2) are licensed under the SIL Open Font License, Version 1.1,\n' +
          'with Reserved Font Names KaTeX_*. Copyright (c) 2009-2010, Design Science, Inc. (www.mathjax.org);\n' +
          'Copyright (c) 2014-2018 Khan Academy (www.khanacademy.org). The copyright notice and license\n' +
          'statement are embedded in each font file (name table, IDs 0, 13 and 14). License: https://openfontlicense.org\n' +
          'The fonts are shipped unmodified, as published in the katex npm package (ADR 0263).\n',
      });
    },
  };
}

/**
 * Ships the license texts of every third-party package inside the chart worker (Vega, Vega-Lite and their
 * d3 and vega-* closure: BSD-3-Clause, ISC, MIT, 0BSD, Unlicense) as `licenses/vega/NOTICES.txt` (folio-7aq.8, ADR 0304).
 * Runs in the worker build, whose module list is exactly what ships: packages Vega only needs for its command
 * line tools (yargs, commander, ...) never appear. Other worker builds (the Markdown and table workers) are skipped.
 */
const VEGA_LICENSES: ReadonlySet<string> = new Set(['BSD-3-Clause', 'BSD-2-Clause', 'ISC', 'MIT', '0BSD', 'Apache-2.0', 'MPL-2.0']);

/**
 * Packages accepted by the owner outside the general allowlist, by exact name and version (folio-7aq.22, ADR 0306):
 * robust-predicates is Unlicense (a public domain dedication), needed by d3-delaunay for Vega's voronoi transform.
 * A new version must be accepted again.
 */
const VEGA_ACCEPTED: ReadonlyMap<string, string> = new Map([['robust-predicates@3.0.3', 'Unlicense']]);

/**
 * Packages whose published bundle inlines its dependencies, so they never appear in the module list: the chain of
 * dependency names to follow from the package's own folder (d3-delaunay's .mjs contains delaunator, which contains
 * robust-predicates). Their licenses are checked and shipped like any other.
 */
const VEGA_INLINED: ReadonlyMap<string, readonly string[]> = new Map([['d3-delaunay@6.0.6', ['delaunator', 'robust-predicates']]]);

function vegaNotices(): Plugin {
  const slashes = (path: string): string => path.split(String.fromCharCode(92)).join('/');
  const packageOf = (id: string): string | null => {
    const clean = slashes(id.split('?')[0] ?? id);
    const marker = '/node_modules/';
    const at = clean.lastIndexOf(marker);
    if (at < 0) return null;
    const rest = clean.slice(at + marker.length).split('/');
    const name = rest[0]?.startsWith('@') === true ? `${rest[0]}/${rest[1] ?? ''}` : (rest[0] ?? '');
    return name === '' ? null : clean.slice(0, at + marker.length) + name;
  };
  return {
    name: 'folio-vega-notices',
    apply: 'build',
    generateBundle(_options, bundle) {
      const chunks = Object.values(bundle).filter((o) => o.type === 'chunk');
      if (!chunks.some((c) => slashes(c.facadeModuleId ?? '').endsWith('/render/vegaWorker.ts'))) return;
      const dirs = new Set<string>();
      for (const chunk of chunks) {
        for (const id of chunk.moduleIds) {
          const dir = packageOf(id);
          if (dir !== null) dirs.add(dir);
        }
      }

      const rule = '='.repeat(78);
      const bad: string[] = [];
      const entries: string[] = [];
      for (const dir of [...dirs]) {
        const own = JSON.parse(readFileSync(resolve(dir, 'package.json'), 'utf8')) as { name: string; version: string };
        let from = realpathSync(dir);
        for (const name of VEGA_INLINED.get(`${own.name}@${own.version}`) ?? []) {
          from = realpathSync(resolve(from, '..', name)); // pnpm links a package's dependencies beside it
          dirs.add(from);
        }
      }

      for (const dir of [...dirs].sort()) {
        const pj = JSON.parse(readFileSync(resolve(dir, 'package.json'), 'utf8')) as { name: string; version: string; license?: string };
        const file = ['LICENSE', 'LICENSE.md', 'LICENSE.txt', 'LICENCE', 'license'].map((f) => resolve(dir, f)).find((f) => existsSync(f));
        const accepted = VEGA_ACCEPTED.get(`${pj.name}@${pj.version}`) === pj.license;
        if (!VEGA_LICENSES.has(pj.license ?? '') && !accepted) bad.push(`${pj.name} ${pj.version} (${pj.license ?? 'no license field'})`);
        const text = file === undefined ? `(this package ships no license file; its package.json declares: ${pj.license ?? 'unknown'})` : readFileSync(file, 'utf8').trim();
        entries.push([rule, `${pj.name} ${pj.version} (${pj.license ?? 'unknown'})`, rule, text, ''].join('\n'));
      }

      if (bad.length > 0) throw new Error(`folio-vega-notices: licenses outside the allowlist (CLAUDE.md) are bundled in the chart worker: ${bad.join(', ')}`);
      if (entries.length === 0) throw new Error('folio-vega-notices: the chart worker bundles no third-party package; the plugin is out of date.');
      this.emitFile({
        type: 'asset',
        fileName: 'licenses/vega/NOTICES.txt',
        source: `Third-party packages in the chart worker (Vega, Vega-Lite and their dependencies), ${String(entries.length)} in all.\n\n${entries.join('\n')}`,
      });
    },
  };
}

/**
 * Mermaid's optional dependencies Folio does not ship (folio-7aq.7, ADR 0295): `elkjs` (EPL-2.0 OR GPL-3.0-or-later,
 * not on the license allowlist) and `katex` imported by Mermaid (math in labels needs foreignObject, which the
 * mermaid scope drops; it would also be a second KaTeX). Imports of them from inside Mermaid resolve to stubs that
 * throw a clear error. The build fails if Mermaid stops importing them under these names (the stubs would be dead).
 */
function mermaidStubs(): Plugin {
  const stubs: Record<string, string> = {
    'elkjs/lib/elk.bundled.js': resolve(import.meta.dirname, 'src/render/stubs/mermaidElk.ts'),
    katex: resolve(import.meta.dirname, 'src/render/stubs/mermaidKatex.ts'),
  };
  const seen = new Set<string>();
  return {
    name: 'folio-mermaid-stubs',
    enforce: 'pre',
    resolveId(source, importer) {
      const stub = stubs[source];
      if (stub === undefined || importer === undefined || !/[\\/]node_modules[\\/](?:\.pnpm[\\/][^\\/]+[\\/]node_modules[\\/])?mermaid[\\/]/.test(importer)) return null;
      seen.add(source);
      return stub;
    },
    buildEnd(error) {
      if (error !== undefined) return;
      const missing = Object.keys(stubs).filter((s) => !seen.has(s));
      // Only a bundle that included Mermaid can tell (the worker bundles do not, and see nothing).
      if (seen.size > 0 && missing.length > 0) this.error(`mermaidStubs: Mermaid no longer imports ${missing.join(', ')}; check its dependencies again.`);
    },
  };
}

/**
 * Packages @mermaid-js/parser 2.0.1 pre-bundles that are not installed (folio-7aq.21): name@version -> license. The
 * versions come from the parser's source maps and "// ../../node_modules/.pnpm/" markers; path-browserify is inside
 * vscode-uri's own webpack bundle (its index.js is byte-identical to path-browserify 1.0.1).
 */
const INLINED_IN_PARSER: ReadonlyMap<string, string> = new Map([
  ['langium@4.4.0', 'MIT'],
  ['chevrotain-allstar@0.5.0', 'MIT'],
  ['vscode-jsonrpc@9.0.3', 'MIT'],
  ['vscode-languageserver-protocol@3.18.4', 'MIT'],
  ['vscode-languageserver-types@3.18.4', 'MIT'],
  ['vscode-languageserver-textdocument@1.0.15', 'MIT'],
  ['vscode-uri@3.1.0', 'MIT'],
  ['path-browserify@1.0.1', 'MIT'],
]);

/**
 * Mermaid's license, its THIRD_PARTY_NOTICES, and the license file of every npm package bundled into the chunks
 * `import('mermaid')` can load (folio-7aq.7, ADR 0295). The closure is read from the bundle itself, so a Mermaid
 * update that pulls in a new package is caught here: the build fails when a package in it has no license file or a
 * license outside the allowlist (THIRD_PARTY_NOTICES.md must then be updated by hand as well).
 */
function mermaidNotices(): Plugin {
  const ALLOWED = /^(?:MIT|ISC|Apache-2\.0|BSD-2-Clause|BSD-3-Clause|0BSD|\(MPL-2\.0 OR Apache-2\.0\))$/;
  // khroma 2.1.0 has no `license` field in package.json; its license file is MIT (checked 2026-12-10).
  const LICENSE_FILE_ONLY = new Set(['khroma@2.1.0']);
  return {
    name: 'folio-mermaid-notices',
    apply: 'build',
    generateBundle(_options, bundle) {
      const chunks = new Map<string, OutputChunk>();
      for (const out of Object.values(bundle)) if (out.type === 'chunk') chunks.set(out.fileName, out);
      const start = [...chunks.values()].find((c) => c.moduleIds.some((id) => /[\\/]mermaid[\\/]dist[\\/]mermaid\.core\.mjs$/.test(id)));
      if (start === undefined) return; // a build without Mermaid (worker bundles)
      const seen = new Set<string>();
      const queue = [start];
      while (queue.length > 0) {
        const chunk = queue.pop();
        if (chunk === undefined || seen.has(chunk.fileName)) continue;
        seen.add(chunk.fileName);
        for (const next of [...chunk.imports, ...chunk.dynamicImports]) {
          const c = chunks.get(next);
          if (c !== undefined && !c.isEntry) queue.push(c);
        }
      }

      const dirs = new Map<string, string>();
      for (const name of seen) {
        for (const id of chunks.get(name)?.moduleIds ?? []) {
          const m = /^(.*[\\/]node_modules[\\/](?:@[^\\/]+[\\/])?[^\\/]+)[\\/]/.exec(id.replace(/\0/g, ''));
          if (m?.[1] !== undefined && !m[1].endsWith('.pnpm')) dirs.set(m[1], m[1]);
        }
      }

      const root = resolve(import.meta.dirname, 'node_modules/mermaid');
      this.emitFile({ type: 'asset', fileName: 'licenses/mermaid/LICENSE.txt', source: readFileSync(resolve(root, 'LICENSE'), 'utf8') });
      this.emitFile({ type: 'asset', fileName: 'licenses/mermaid/THIRD_PARTY_NOTICES.txt', source: readFileSync(resolve(root, 'THIRD_PARTY_NOTICES'), 'utf8') });
      for (const dir of dirs.values()) {
        const pkg = JSON.parse(readFileSync(resolve(dir, 'package.json'), 'utf8')) as { name: string; version: string; license?: unknown };
        const id = `${pkg.name}@${pkg.version}`;
        if (pkg.name === 'mermaid') continue;
        const license = typeof pkg.license === 'string' ? pkg.license : '';
        if (!ALLOWED.test(license) && !LICENSE_FILE_ONLY.has(id)) this.error(`mermaidNotices: ${id} is licensed "${license}", not on the allowlist.`);
        const file = readdirSync(dir).find((f) => /^(?:licen[sc]e|copying)(?:\.(?:md|txt))?$/i.test(f));
        if (file === undefined) this.error(`mermaidNotices: ${id} has no license file to ship.`);
        this.emitFile({ type: 'asset', fileName: `licenses/mermaid/packages/${id.replace('/', '+')}.txt`, source: readFileSync(resolve(dir, file), 'utf8') });
      }

      // @mermaid-js/parser ships its dependencies pre-bundled (they are not installed, so their license files cannot be
      // copied from node_modules). Their full texts are committed in third-party/mermaid-inlined/ (taken from the
      // published npm tarballs of exactly these versions, folio-7aq.21) and shipped next to the installed packages'.
      // The parser's source marks every package it inlined with a "// ../../node_modules/.pnpm/<name>@<version>/"
      // comment; one that is neither installed (shipped above) nor listed in INLINED_IN_PARSER fails the build, and so
      // does a listed package whose text is missing or empty.
      const shipped = new Set<string>([...dirs.values()].map((d) => {
        const p = JSON.parse(readFileSync(resolve(d, 'package.json'), 'utf8')) as { name: string; version: string };
        return `${p.name}@${p.version}`;
      }));
      for (const [id, license] of INLINED_IN_PARSER) {
        const file = resolve(import.meta.dirname, 'third-party/mermaid-inlined', `${id}.txt`);
        const text = existsSync(file) ? readFileSync(file, 'utf8') : '';
        if (text.trim().length === 0) this.error(`mermaidNotices: ${id} (${license}) is inlined in @mermaid-js/parser but third-party/mermaid-inlined/${id}.txt is missing or empty.`);
        this.emitFile({ type: 'asset', fileName: `licenses/mermaid/packages/${id.replace('/', '+')}.txt`, source: text });
        shipped.add(id);
      }
      const unlicensed = new Set<string>();
      for (const name of seen) {
        for (const raw of chunks.get(name)?.moduleIds ?? []) {
          const id = raw.replace(/\0/g, '').replace(/[?#].*$/, '');
          if (!/[\\/]@mermaid-js[\\/]parser[\\/]/.test(id) || !existsSync(id)) continue;
          for (const m of readFileSync(id, 'utf8').matchAll(/^\/\/ (?:\.\.\/)+node_modules\/\.pnpm\/([^/\r\n]+)\//gm)) {
            const pkg = (m[1] ?? '').replace(/_.*$/, '').replace('+', '/');
            if (!shipped.has(pkg)) unlicensed.add(pkg);
          }
        }
      }
      if (unlicensed.size > 0) this.error(`mermaidNotices: @mermaid-js/parser inlines ${[...unlicensed].join(', ')} with no license text shipped; add third-party/mermaid-inlined/<name>@<version>.txt and an INLINED_IN_PARSER entry (and THIRD_PARTY_NOTICES.md).`);
    },
  };
}

/**
 * The map chunk (folio-7aq.9, ADR 0333) may bundle two third-party packages, topojson-client and world-atlas (ISC, ADR 0878), whose licenses
 * `renderNotices` ships. The build fails if the chunk is missing or pulls in anything else, so THIRD_PARTY_NOTICES.md
 * and dist/licenses cannot fall behind the code.
 */
function mapClosure(): Plugin {
  return {
    name: 'folio-map-closure',
    apply: 'build',
    generateBundle(_options, bundle) {
      const chunks = Object.values(bundle).filter((o) => o.type === 'chunk');
      if (!chunks.some((c) => c.isEntry && c.name === 'editor')) return; // worker builds
      const map = chunks.find((c) => c.moduleIds.some((id) => /[\\/]src[\\/]render[\\/]mapDraw\.ts$/.test(id)));
      if (map === undefined) this.error('mapClosure: no chunk holds render/mapDraw.ts; maps are no longer lazy-loaded.');
      if (map.isEntry || map.name === 'editor') this.error('mapClosure: render/mapDraw.ts is in the entry chunk; it must stay a lazy chunk.');
      const packages = new Set<string>();
      for (const id of map.moduleIds) {
        const m = /[\\/]node_modules[\\/](?:\.pnpm[\\/][^\\/]+[\\/]node_modules[\\/])?((?:@[^\\/]+[\\/])?[^\\/]+)[\\/]/.exec(id.replace(/\0/g, ''));
        if (m?.[1] !== undefined) packages.add(m[1].replace(/\\/g, '/'));
      }

      const expected = ['topojson-client', 'world-atlas'];
      const unexpected = [...packages].filter((p) => !expected.includes(p));
      if (unexpected.length > 0) this.error(`mapClosure: the map chunk bundles ${unexpected.join(', ')}; add its notice and license (THIRD_PARTY_NOTICES.md) and update this check.`);
      const gone = expected.filter((p) => !packages.has(p));
      if (gone.length > 0) this.error(`mapClosure: the map chunk no longer bundles ${gone.join(', ')}; drop its notice and update this check.`);
    },
  };
}

const BUILD_ID = process.env.FOLIO_BUILD_ID ?? 'dev';

/**
 * Writes the build id the bundle was stamped with to dist/folio-build-id.txt (ADR 0133), so the MSBuild web step can
 * tell that a dist built by hand (`pnpm run build`, id `dev`) does not belong to the current Folio.exe and rebuild it.
 */
function buildIdFile(): Plugin {
  return {
    name: 'folio-build-id',
    apply: 'build',
    generateBundle() {
      this.emitFile({ type: 'asset', fileName: 'folio-build-id.txt', source: BUILD_ID });
    },
  };
}

/**
 * The render worker has no DOM (ADR 0213), but Vite resolves packages with the `browser` export
 * condition, and decode-named-character-reference (used by micromark for `&name;` references) maps
 * `browser` to `index.dom.js`, which decodes through `document.createElement`. Its `worker` and
 * default entry (`index.js`, a lookup table) is the right one inside a worker, so worker bundles get it.
 */
function workerSafeEntityDecoder(): Plugin {
  return {
    name: 'folio-worker-entity-decoder',
    enforce: 'pre',
    async resolveId(source, importer, options) {
      if (source !== 'decode-named-character-reference') return null;
      const resolved = await this.resolve(source, importer, { ...options, skipSelf: true });
      if (resolved === null) return null;
      return { ...resolved, id: resolved.id.replace(/index\.dom\.js$/, 'index.js') };
    },
  };
}

// `base: './'` keeps asset URLs relative so the build works under the WebView2 virtual host
// mapping https://app.folio.invalid/ and under any local preview origin.
export default defineConfig({
  base: './',
  // The build id Folio.exe also carries (ADR 0133); MSBuild passes it as FOLIO_BUILD_ID. Standalone web builds,
  // Vitest and Playwright runs have none and use 'dev', like the test hosts.
  define: {
    __FOLIO_BUILD_ID__: JSON.stringify(BUILD_ID),
  },
  plugins: [katexWoff2Only(), mermaidStubs(), monacoNotices(), renderNotices(), mermaidNotices(), mapClosure(), buildIdFile()],
  // Worker bundles (Monaco's editor worker, the Markdown render worker) are built separately.
  worker: {
    // ES module workers (ADR 0264): the render worker loads KaTeX and each Shiki grammar as its own chunk
    // on first use; the classic (iife) format cannot split chunks and would inline every grammar.
    format: 'es',
    plugins: () => [workerSafeEntityDecoder(), vegaNotices()],
  },
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    // The editor chunk is Monaco's core (about 3.5 MB, ADR 0121). It is read from the app folder
    // through the WebView2 virtual host, never downloaded, so the 500 kB network-oriented warning
    // does not apply. The limit still flags growth well beyond today's size.
    chunkSizeWarningLimit: 4096,
    rolldownOptions: {
      input: {
        editor: resolve(import.meta.dirname, 'editor.html'),
        // The Explorer preview pane page of Folio.PreviewHandler.exe (folio-4x5.4, ADR 0736).
        'explorer-preview': resolve(import.meta.dirname, 'explorer-preview.html'),
        // The Copy as Rich Text capture surface (folio-5ct, ADR 0621 second amendment).
        capture: resolve(import.meta.dirname, 'capture.html'),
      },
    },
  },
});
