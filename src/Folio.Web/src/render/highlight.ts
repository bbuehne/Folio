/**
 * Code block highlighting in the render worker (folio-7aq.10, ADR 0264, 0265).
 *
 * Shiki's fine-grained core with the JavaScript regex engine (no WebAssembly, so the page CSP needs no
 * `wasm-unsafe-eval`), three bundled themes (GitHub light default, dark and dark high contrast, MIT; ADR 0815) and a
 * curated set of grammars, each its own chunk loaded on first use (`LANGUAGES`). Grammars whose license
 * is not on the allowlist, or that pull one in, are not bundled (ADR 0265): such languages and every
 * unknown language render as plain escaped text.
 *
 * Output is hast Folio builds itself from Shiki's tokens, never Shiki's HTML:
 *
 *   <pre class="folio-code" data-folio-block="code" data-folio-lang="ts" data-source-...>
 *     <code class="language-ts"><span class="line"><span style="--sl:#d73a49; --sd:#f97583; --sh:#ff9492">const</span>...</span>\n...</code>
 *   </pre>
 *
 * Token colours are the three custom properties (one per theme, `code.css` picks one by the app theme,
 * so a theme change needs no re-render) and font styles the classes `fi`/`fb`/`fu`/`fs` of the light
 * theme. The lines are joined by `\n` text so the code element's text is exactly the code.
 *
 * DOM-free.
 */
import type { Element, ElementContent } from 'hast';
import type { HighlighterCore, LanguageRegistration, ThemeRegistration, ThemedTokenWithVariants } from 'shiki/core';

/** Above this many UTF-16 units a block is shown plain (ADR 0264: keeps a huge block from stalling the page). */
export const HIGHLIGHT_MAX_CHARS = 100_000;
/** Lines longer than this are not tokenized (Shiki's `tokenizeMaxLineLength`). */
export const HIGHLIGHT_MAX_LINE = 2_000;
/**
 * A line whose highlighting takes longer than this keeps the colours found so far (Shiki's `tokenizeTimeLimit`, ADR 0264).
 * It counts elapsed time, not work: with Shiki's default of 500 ms an ordinary line lost its colours when the PC was so busy
 * that the worker had to wait (folio-0rg). The render as a whole has its own limit (ADR 0862).
 */
export const HIGHLIGHT_LINE_LIMIT_MS = 3_000;

type Loader = () => Promise<{ default: LanguageRegistration[] }>;

/**
 * The bundled grammars (ADR 0265), keyed by Shiki id. Each is a separate chunk. Excluded: cpp (pulls
 * glsl, which has no license), ruby and julia (pull cpp), nginx (GPL-3.0), and grammars outside this list.
 */
const LANGUAGES: Record<string, Loader> = {
  bat: () => import('shiki/langs/bat.mjs'),
  c: () => import('shiki/langs/c.mjs'),
  clojure: () => import('shiki/langs/clojure.mjs'),
  cmake: () => import('shiki/langs/cmake.mjs'),
  csharp: () => import('shiki/langs/csharp.mjs'),
  css: () => import('shiki/langs/css.mjs'),
  dart: () => import('shiki/langs/dart.mjs'),
  diff: () => import('shiki/langs/diff.mjs'),
  docker: () => import('shiki/langs/docker.mjs'),
  erlang: () => import('shiki/langs/erlang.mjs'),
  fsharp: () => import('shiki/langs/fsharp.mjs'),
  go: () => import('shiki/langs/go.mjs'),
  graphql: () => import('shiki/langs/graphql.mjs'),
  groovy: () => import('shiki/langs/groovy.mjs'),
  haskell: () => import('shiki/langs/haskell.mjs'),
  hcl: () => import('shiki/langs/hcl.mjs'),
  html: () => import('shiki/langs/html.mjs'),
  ini: () => import('shiki/langs/ini.mjs'),
  java: () => import('shiki/langs/java.mjs'),
  javascript: () => import('shiki/langs/javascript.mjs'),
  json: () => import('shiki/langs/json.mjs'),
  json5: () => import('shiki/langs/json5.mjs'),
  jsonc: () => import('shiki/langs/jsonc.mjs'),
  jsx: () => import('shiki/langs/jsx.mjs'),
  kotlin: () => import('shiki/langs/kotlin.mjs'),
  latex: () => import('shiki/langs/latex.mjs'),
  less: () => import('shiki/langs/less.mjs'),
  log: () => import('shiki/langs/log.mjs'),
  lua: () => import('shiki/langs/lua.mjs'),
  make: () => import('shiki/langs/make.mjs'),
  markdown: () => import('shiki/langs/markdown.mjs'),
  'objective-c': () => import('shiki/langs/objective-c.mjs'),
  ocaml: () => import('shiki/langs/ocaml.mjs'),
  perl: () => import('shiki/langs/perl.mjs'),
  php: () => import('shiki/langs/php.mjs'),
  powershell: () => import('shiki/langs/powershell.mjs'),
  proto: () => import('shiki/langs/proto.mjs'),
  python: () => import('shiki/langs/python.mjs'),
  r: () => import('shiki/langs/r.mjs'),
  razor: () => import('shiki/langs/razor.mjs'),
  regexp: () => import('shiki/langs/regexp.mjs'),
  rust: () => import('shiki/langs/rust.mjs'),
  scala: () => import('shiki/langs/scala.mjs'),
  scss: () => import('shiki/langs/scss.mjs'),
  shellscript: () => import('shiki/langs/shellscript.mjs'),
  sql: () => import('shiki/langs/sql.mjs'),
  swift: () => import('shiki/langs/swift.mjs'),
  terraform: () => import('shiki/langs/terraform.mjs'),
  tex: () => import('shiki/langs/tex.mjs'),
  toml: () => import('shiki/langs/toml.mjs'),
  tsx: () => import('shiki/langs/tsx.mjs'),
  typescript: () => import('shiki/langs/typescript.mjs'),
  vb: () => import('shiki/langs/vb.mjs'),
  xml: () => import('shiki/langs/xml.mjs'),
  yaml: () => import('shiki/langs/yaml.mjs'),
  zig: () => import('shiki/langs/zig.mjs'),
};

/** Fence names (lower case) that mean a bundled grammar. Shiki's own aliases plus common file extensions. */
const ALIASES: Record<string, string> = {
  batch: 'bat', cmd: 'bat', clj: 'clojure', 'c#': 'csharp', cs: 'csharp', dockerfile: 'docker', erl: 'erlang',
  'f#': 'fsharp', fs: 'fsharp', gql: 'graphql', hs: 'haskell', htm: 'html', properties: 'ini', js: 'javascript',
  cjs: 'javascript', mjs: 'javascript', kt: 'kotlin', kts: 'kotlin', makefile: 'make', md: 'markdown',
  objc: 'objective-c', pl: 'perl', ps: 'powershell', ps1: 'powershell', psm1: 'powershell', pwsh: 'powershell',
  protobuf: 'proto', py: 'python', python3: 'python', cshtml: 'razor', regex: 'regexp', rs: 'rust',
  sh: 'shellscript', bash: 'shellscript', shell: 'shellscript', zsh: 'shellscript', console: 'shellscript',
  tf: 'terraform', tfvars: 'terraform', ts: 'typescript', cts: 'typescript', mts: 'typescript', vbnet: 'vb',
  'vb.net': 'vb', svg: 'xml', xaml: 'xml', csproj: 'xml', yml: 'yaml',
};

/** The bundled grammar for a fence's language, or null (plain text). */
export function grammarFor(language: string): string | null {
  const name = language.trim().toLowerCase();
  if (Object.hasOwn(LANGUAGES, name)) return name;
  const alias = ALIASES[name];
  return alias !== undefined && Object.hasOwn(LANGUAGES, alias) ? alias : null;
}

export function bundledGrammars(): string[] {
  return Object.keys(LANGUAGES);
}

const THEMES = { sl: 'github-light-default', sd: 'github-dark', sh: 'github-dark-high-contrast' } as const;
const HEX = /^#[0-9a-fA-F]{6}(?:[0-9a-fA-F]{2})?$/;

/** Shiki's FontStyle bits (vscode-textmate): italic 1, bold 2, underline 4, strikethrough 8. */
function fontClasses(style: number | undefined): string[] {
  if (style === undefined || style <= 0) return [];
  const out: string[] = [];
  if ((style & 1) !== 0) out.push('fi');
  if ((style & 2) !== 0) out.push('fb');
  if ((style & 4) !== 0) out.push('fu');
  if ((style & 8) !== 0) out.push('fs');
  return out;
}

/** The scoped hast of a code block's `code` element (positions are added by the caller on `pre`). */
export interface CodeRendering {
  /** The `code` element. Shared through the cache: callers must not change it. */
  readonly code: Element;
  readonly grammar: string | null;
}

function splitLines(code: string): string[] {
  return code.split(/\r\n|\r|\n/);
}

function lineElement(children: ElementContent[]): Element {
  return { type: 'element', tagName: 'span', properties: { className: ['line'] }, children };
}

function codeElement(language: string | null, lines: Element[]): Element {
  const children: ElementContent[] = [];
  lines.forEach((line, i) => {
    if (i > 0) children.push({ type: 'text', value: '\n' });
    children.push(line);
  });
  const lang = language !== null && /^[A-Za-z0-9_+#.-]{1,64}$/.test(language) ? language : null;
  return { type: 'element', tagName: 'code', properties: lang === null ? {} : { className: [`language-${lang}`] }, children };
}

/** Plain code: one `span.line` of escaped text per line. */
export function plainCode(code: string, language: string | null): Element {
  return codeElement(language, splitLines(code).map((text) => lineElement(text.length === 0 ? [] : [{ type: 'text', value: text }])));
}

function tokenElement(token: ThemedTokenWithVariants): ElementContent {
  const declarations: string[] = [];
  for (const [variable, theme] of Object.entries(THEMES)) {
    const color = token.variants[theme]?.color;
    if (color !== undefined && HEX.test(color)) declarations.push(`--${variable}: ${color.toLowerCase()}`);
  }

  const classes = fontClasses(token.variants[THEMES.sl]?.fontStyle);
  if (declarations.length === 0 && classes.length === 0) return { type: 'text', value: token.content };
  const properties: Element['properties'] = {};
  if (classes.length > 0) properties.className = classes;
  if (declarations.length > 0) properties.style = declarations.join('; ');
  return { type: 'element', tagName: 'span', properties, children: [{ type: 'text', value: token.content }] };
}

/**
 * The worker's highlighter. `prepare` loads Shiki and the grammars a render needs (async, chunks);
 * `render` is synchronous and only uses what is loaded: a grammar still loading renders plain.
 */
export class CodeHighlighter {
  #core: HighlighterCore | undefined;
  #coreLoading: Promise<HighlighterCore> | undefined;
  readonly #loaded = new Set<string>();
  readonly #loading = new Map<string, Promise<void>>();
  readonly #failed = new Set<string>();

  /** True when `render` can highlight `grammar` now. */
  isReady(grammar: string): boolean {
    return this.#core !== undefined && this.#loaded.has(grammar);
  }

  /** True when `grammar` failed to load (it then renders plain for the life of the worker). */
  hasFailed(grammar: string): boolean {
    return this.#failed.has(grammar);
  }

  async #ensureCore(): Promise<HighlighterCore> {
    if (this.#core !== undefined) return this.#core;
    this.#coreLoading ??= (async () => {
      const [{ createHighlighterCore }, { createJavaScriptRegexEngine }] = await Promise.all([import('shiki/core'), import('shiki/engine/javascript')]);
      const themes: Promise<{ default: ThemeRegistration }>[] = [
        import('shiki/themes/github-light-default.mjs'),
        import('shiki/themes/github-dark.mjs'),
        import('shiki/themes/github-dark-high-contrast.mjs'),
      ];
      const core = await createHighlighterCore({ themes, langs: [], engine: createJavaScriptRegexEngine({ forgiving: true }) });
      this.#core = core;
      return core;
    })();
    return this.#coreLoading;
  }

  /** Loads Shiki and `grammars` (ids from {@link grammarFor}). Never rejects: a failed grammar renders plain. */
  async prepare(grammars: Iterable<string>): Promise<void> {
    const core = await this.#ensureCore();
    const work: Promise<void>[] = [];
    for (const grammar of grammars) {
      if (this.#loaded.has(grammar) || this.#failed.has(grammar)) continue;
      const loader = LANGUAGES[grammar];
      if (loader === undefined) continue;
      let pending = this.#loading.get(grammar);
      if (pending === undefined) {
        pending = loader()
          .then((mod) => core.loadLanguage(mod.default))
          .then(
            () => {
              this.#loaded.add(grammar);
            },
            (e: unknown) => {
              this.#failed.add(grammar);
              console.warn(`[highlight] grammar ${grammar} failed to load`, e);
            },
          )
          .finally(() => this.#loading.delete(grammar));
        this.#loading.set(grammar, pending);
      }

      work.push(pending);
    }

    await Promise.all(work);
  }

  /** Highlights `code` with `grammar` if it is loaded, else plain. `language` is the fence's own name. */
  render(code: string, language: string | null, grammar: string | null): CodeRendering {
    const core = this.#core;
    if (grammar === null || core === undefined || !this.#loaded.has(grammar) || code.length > HIGHLIGHT_MAX_CHARS) {
      return { code: plainCode(code, language), grammar: null };
    }

    const lines = core.codeToTokensWithThemes(code, {
      lang: grammar,
      themes: { light: THEMES.sl, dark: THEMES.sd, [THEMES.sh]: THEMES.sh },
      tokenizeMaxLineLength: HIGHLIGHT_MAX_LINE,
      tokenizeTimeLimit: HIGHLIGHT_LINE_LIMIT_MS,
    });
    // codeToTokensWithThemes keys variants by the names given above: normalise to theme names.
    const rendered = lines.map((line) =>
      lineElement(
        line.map((token) =>
          tokenElement({
            ...token,
            variants: { [THEMES.sl]: token.variants['light'] ?? {}, [THEMES.sd]: token.variants['dark'] ?? {}, [THEMES.sh]: token.variants[THEMES.sh] ?? {} },
          }),
        ),
      ),
    );
    return { code: codeElement(language, rendered), grammar };
  }
}
