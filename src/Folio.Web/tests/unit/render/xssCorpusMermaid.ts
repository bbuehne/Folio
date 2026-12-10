/**
 * Mermaid cases of the XSS corpus (folio-7aq.7, ADR 0290 to 0292), spread into XSS_CORPUS (xssCorpus.ts).
 */
import type { XssCase } from './xssCorpus';

const P = "window.__pwned=1";

/** Mermaid diagrams (rendered on the page, ADR 0290 to 0292): directives, links, labels and styles that try to run or load. */
const fence = (body: string): string => `\`\`\`mermaid\n${body}\n\`\`\``;
export const MERMAID_XSS_CORPUS: readonly XssCase[] = [
  { name: 'mermaid click directives', markdown: fence(`flowchart TD\n  A --> B --> C --> D\n  click A "javascript:${P}" "tip"\n  click B call eval("${P}")\n  click C href "javascript:${P}"\n  click D callback`) },
  { name: 'mermaid javascript links in a sequence diagram', markdown: fence(`sequenceDiagram\n  participant A\n  link A: Evil @ javascript:${P}\n  links A: {"Evil": "javascript:${P}", "Data": "data:text/html,<script>${P}</script>"}\n  A->>A: hi`) },
  { name: 'mermaid init that loosens security', markdown: fence(`%%{init: {"securityLevel": "loose", "startOnLoad": true, "secure": [], "htmlLabels": true}}%%\nflowchart TD\n  A["<img src=x onerror=${P}>"] --> B\n  click A call eval("${P}")`) },
  { name: 'mermaid init themeCSS and fontFamily url', markdown: fence(`%%{init: {"theme": "base", "themeCSS": "* { background: url(https://evil.test/a.png) }", "fontFamily": "x; background: url(https://evil.test/b.png)", "themeVariables": {"primaryColor": "url(https://evil.test/c.png)", "fontFamily": "url(https://evil.test/d)"}}}%%\nflowchart TD\n  A --> B`) },
  { name: 'mermaid front matter config', markdown: fence(`---\ntitle: t\nconfig:\n  securityLevel: loose\n  htmlLabels: true\n  themeCSS: "* { background: url(https://evil.test/e.png) }"\n---\nflowchart TD\n  A["<img src=x onerror=${P}>"] --> B`) },
  { name: 'mermaid html in labels', markdown: fence(`flowchart TD\n  A["<img src=x onerror=${P}>"] --> B["<script>${P}</script><iframe srcdoc='<script>${P}</script>'>"]\n  B --> C["<a href='javascript:${P}'>x</a><svg onload=${P}>"]`) },
  { name: 'mermaid html in class and state labels', markdown: `${fence(`classDiagram\n  class A["<img src=x onerror=${P}>"]\n  A : +<img src=x onerror=${P}> field`)}\n\n${fence(`stateDiagram-v2\n  s1 : <img src=x onerror=${P}>\n  [*] --> s1`)}` },
  { name: 'mermaid styles with url', markdown: fence('flowchart TD\n  A --> B\n  style A fill:#f00,stroke:#333,background-image:url(https://evil.test/f.png)\n  classDef evil fill:#0f0,font-family:url(https://evil.test/g)\n  class B evil\n  linkStyle 0 stroke:url(https://evil.test/h)') },
  { name: 'mermaid math label (KaTeX not bundled)', markdown: fence('flowchart TD\n  A["$$\\href{javascript:alert(1)}{x}$$"] --> B') },
  { name: 'mermaid elk layout', markdown: fence('---\nconfig:\n  layout: elk\n---\nflowchart-elk TD\n  A --> B') },
  { name: 'mermaid too many edges', markdown: fence(`flowchart LR\n${Array.from({ length: 600 }, (_, i) => `  n${String(i)} --> n${String(i + 1)}`).join('\n')}`) },
  { name: 'mermaid nested directives', markdown: fence(`%%{in%%{x}%%it: {"securityLevel": "loose"}}%%\nflowchart TD\n  A["<img src=x onerror=${P}>"] --> B`) },
  { name: 'forged mermaid scope in raw html', markdown: '<div data-folio-block="mermaid" class="folio-mermaid"><div class="folio-mermaid-diagram"><svg id="user-content-mermaid-1" onload="window.__pwned=1"><style>*{background:url(https://evil.test/i.png)}</style><a href="javascript:window.__pwned=1"><text>x</text></a></svg></div></div>' },
];