import { existsSync, readdirSync, readFileSync, realpathSync } from 'node:fs';
import { resolve } from 'node:path';
import { defineConfig, type Plugin } from 'vite';

/** The fields of an output chunk the notices plugin reads. */
interface OutputChunk {
  readonly type: 'chunk';
  readonly name: string;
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
 * Mermaid's license, its THIRD_PARTY_NOTICES, and the license file of every npm package bundled into the chunks
 * `import('mermaid')` can load (folio-7aq.7, ADR 0295). The closure is read from the bundle itself, so a Mermaid
 * update that pulls in a new package is caught here: the build fails when a package in it has no license file or a
 * license outside the allowlist (THIRD_PARTY_NOTICES.md must then be updated by hand as well).
 */
function mermaidNotices(): Plugin {
  const ALLOWED = /^(?:MIT|ISC|Apache-2\.0|BSD-2-Clause|BSD-3-Clause|0BSD|\(MPL-2\.0 OR Apache-2\.0\))$/;
  return {
    name: 'folio-mermaid-notices',
    apply: 'build',
    generateBundle(_options, bundle) {
      const chunks = new Map<string, OutputChunk>();
      for (const out of Object.values(bundle)) if (out.type === 'chunk') chunks.set(out.fileName, out);
      const start = [...chunks.values()].find((c) => c.moduleIds.some((id) => /[\\/]node_modules[\\/]mermaid[\\/]dist[\\/]index\.js$/.test(id)));
      if (start === undefined) {
        // Worker bundles have no Mermaid. The page build always does: not finding it means its entry file was renamed,
        // and the licenses would silently not ship (folio-s4h, ADR 0883).
        if ([...chunks.values()].some((c) => c.isEntry && c.name === 'editor')) this.error('mermaidNotices: the page build has no node_modules/mermaid/dist/index.js; find Mermaid\'s new entry file.');
        return;
      }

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

      // roughjs (the hand-drawn look) publishes one file with its four dependencies already inside, so the module list
      // names only roughjs. They are installed next to it: ship their licenses as well.
      for (const dir of [...dirs.values()]) {
        if (!/[\\/]roughjs$/.test(dir)) continue;
        const rough = JSON.parse(readFileSync(resolve(dir, 'package.json'), 'utf8')) as { dependencies?: Record<string, string> };
        for (const name of Object.keys(rough.dependencies ?? {})) {
          const real = realpathSync(resolve(dir, '..', name));
          dirs.set(real, real);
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
        if (!ALLOWED.test(license)) this.error(`mermaidNotices: ${id} is licensed "${license}", not on the allowlist.`);
        const file = readdirSync(dir).find((f) => /^(?:licen[sc]e|copying)(?:\.(?:md|txt))?$/i.test(f));
        if (file === undefined) this.error(`mermaidNotices: ${id} has no license file to ship.`);
        // A package may hold ported code with notices of its own (Mermaid's core, Sankey, treemap, Venn, ZenUML ...).
        const notices = readdirSync(dir).find((f) => /^THIRD_PARTY_NOTICES(?:\.(?:md|txt))?$/i.test(f));
        const texts = [file, ...(notices === undefined ? [] : [notices])].map((f) => readFileSync(resolve(dir, f), 'utf8').trim());
        this.emitFile({ type: 'asset', fileName: `licenses/mermaid/packages/${id.replace('/', '+')}.txt`, source: `${texts.join('\n\n')}\n` });
      }

      // Mermaid 12 shipped a parser with other packages already bundled into it (folio-7aq.21). Mermaid 13 does not. A
      // package built that way marks what it holds with "// ../../node_modules/.pnpm/<name>@<version>/" comments; one
      // that is not installed (so its license is not shipped above) fails the build.
      const shipped = new Set<string>([...dirs.values()].map((d) => {
        const p = JSON.parse(readFileSync(resolve(d, 'package.json'), 'utf8')) as { name: string; version: string };
        return `${p.name}@${p.version}`;
      }));
      const unlicensed = new Set<string>();
      for (const name of seen) {
        for (const raw of chunks.get(name)?.moduleIds ?? []) {
          const id = raw.replace(/\0/g, '').replace(/[?#].*$/, '');
          if (!/[\\/]node_modules[\\/](?:@mermaid-js[\\/]|mermaid[\\/])/.test(id) || !existsSync(id)) continue;
          for (const m of readFileSync(id, 'utf8').matchAll(/^\/\/ (?:\.\.\/)+node_modules\/\.pnpm\/([^/\r\n]+)\//gm)) {
            const pkg = (m[1] ?? '').replace(/_.*$/, '').replace('+', '/');
            if (!shipped.has(pkg)) unlicensed.add(pkg);
          }
        }
      }
      if (unlicensed.size > 0) this.error(`mermaidNotices: Mermaid bundles ${[...unlicensed].join(', ')} with no license text shipped; add it here and to THIRD_PARTY_NOTICES.md.`);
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

/** The web view the pages are built for (ADR 0884): WebView2, or WebKit for a Mac or iOS shell (`pnpm run build:webkit`). */
const WEB_HOST = process.env.FOLIO_WEB_HOST ?? 'webview2';
if (WEB_HOST !== 'webview2' && WEB_HOST !== 'webkit') throw new Error(`FOLIO_WEB_HOST is '${WEB_HOST}'; it must be 'webview2' or 'webkit'.`);

/** Stops the build when the editor page holds the other web view's origin or channel (ADR 0884), or lacks its own origin. */
function oneWebHost(): Plugin {
  const webkit = ['folio-app://', 'folio-doc', 'folioReceive', 'messageHandlers'];
  const webview2 = ['https://app.folio.invalid'];
  const [own, other] = WEB_HOST === 'webkit' ? [webkit, webview2] : [webview2, webkit];
  return {
    name: 'folio-one-web-host',
    apply: 'build',
    generateBundle(_options, bundle) {
      // `folio-document.invalid` (the guard host of urlPolicy.ts and chartData.ts) is in both and is not the `folio-doc` scheme.
      const code = Object.values(bundle).map((file) => (file.type === 'chunk' ? file.code : '')).join('\n').replaceAll('folio-document.invalid', '');
      const extra = other.filter((text) => code.includes(text));
      const missing = own.filter((text) => !code.includes(text));
      if (extra.length > 0 || missing.length > 0) {
        throw new Error(`The ${WEB_HOST} bundle must hold only its own bridge channel; found: ${extra.join(', ') || 'none'}; missing: ${missing.join(', ') || 'none'}.`);
      }
    },
  };
}

/**
 * The pages of a WebKit build may load a document's pictures under Folio's own scheme and nothing from the network: the shell blocks
 * http and https there (ADR 0884).
 */
function webKitContentPolicy(): Plugin {
  const windows = "img-src 'self' data: blob: https:;";
  return {
    name: 'folio-webkit-content-policy',
    apply: 'build',
    transformIndexHtml(html, context) {
      if (WEB_HOST !== 'webkit' || !context.path.endsWith('/editor.html')) return html;
      if (!html.includes(windows)) throw new Error('editor.html no longer has the img-src the WebKit build replaces.');
      return html.replace(windows, "img-src 'self' data: blob: folio-doc:;");
    },
  };
}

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
    __FOLIO_WEB_HOST__: JSON.stringify(WEB_HOST),
  },
  plugins: [katexWoff2Only(), monacoNotices(), renderNotices(), mermaidNotices(), mapClosure(), buildIdFile(), oneWebHost(), webKitContentPolicy()],
  // Worker bundles (Monaco's editor worker, the Markdown render worker) are built separately.
  worker: {
    // ES module workers (ADR 0264): the render worker loads KaTeX and each Shiki grammar as its own chunk
    // on first use; the classic (iife) format cannot split chunks and would inline every grammar.
    format: 'es',
    plugins: () => [workerSafeEntityDecoder(), vegaNotices()],
  },
  build: {
    // A folder of its own, so a WebKit build can never end up in the Windows package.
    outDir: WEB_HOST === 'webkit' ? 'dist-webkit' : 'dist',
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
