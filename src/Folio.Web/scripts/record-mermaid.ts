/**
 * Records real Mermaid output for the mermaid scope tests (folio-7aq.7, ADR 0290).
 *
 *   pnpm --dir src/Folio.Web exec node scripts/record-mermaid.ts
 *
 * Renders each sample below in Edge (Playwright, the WebView2 engine) with Mermaid's bundled ESM build and exactly
 * Folio's configuration (`src/render/mermaidConfig.ts`: source preparation, site configuration, light palette), and
 * writes the raw SVG strings Mermaid returns, before any Folio sanitizing, to
 * `tests/unit/render/mermaid-recorded/<name>.svg`. The scope tests feed those to `sanitizeMermaidSvg`, so the
 * allowlist is tested on what the pinned Mermaid really emits. Re-run after a Mermaid upgrade and review the diff.
 *
 * Nothing here ships; nothing is fetched from the network (the page is served from node_modules by a route).
 */
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, extname, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { chromium } from '@playwright/test';

const webRoot = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const outDir = resolve(webRoot, 'tests/unit/render/mermaid-recorded');
const configUrl = pathToFileURL(resolve(webRoot, 'src/render/mermaidConfig.ts')).href;
const config = (await import(configUrl)) as typeof import('../src/render/mermaidConfig');

/** The diagram id prefix the recordings use (the page uses `user-content-mermaid-<n>`). */
export const RECORDED_ID = 'user-content-mermaid-r1';

export const SAMPLES: Record<string, string> = {
  flowchart: `flowchart LR
  A[Start] --> B{Is it?}
  B -->|Yes| C(Round)
  B -- No --> D[(Database)]
  C --> E((Circle))
  D -.-> E
  E ==> F>Flag]
  subgraph one [Group one]
    F --> G{{Hex}}
  end
  classDef warm fill:#f96,stroke:#333,stroke-width:2px
  class G warm
  style A fill:#bbf,stroke:#f66,stroke-width:2px,color:#fff,stroke-dasharray: 5 5`,
  sequence: `sequenceDiagram
  autonumber
  participant Alice
  actor Bob
  Alice->>+John: Hello John, how are you?
  John-->>-Alice: Great!
  Note right of John: Rational thoughts
  loop Every minute
    John-)Bob: Ping
  end
  alt is sick
    Bob->>Alice: Not so good
  else is well
    Bob->>Alice: Feeling fresh
  end
  rect rgb(200, 220, 255)
    Alice->>Bob: In a box
  end`,
  class: `classDiagram
  Animal <|-- Duck
  Animal <|-- Fish
  Animal : +int age
  Animal : +String gender
  Animal: +isMammal() bool
  class Duck{
    +String beakColor
    +swim()
  }
  class Fish{
    -int sizeInFeet
    -canEat()
  }
  Duck "1" --> "*" Fish : eats
  <<interface>> Animal`,
  state: `stateDiagram-v2
  [*] --> Still
  Still --> [*]
  Still --> Moving
  Moving --> Still
  Moving --> Crash
  state Crash {
    [*] --> Broken
    Broken --> [*]
  }
  state fork_state <<fork>>
  Crash --> fork_state
  fork_state --> A
  fork_state --> B
  note right of Still : A note`,
  er: `erDiagram
  CUSTOMER ||--o{ ORDER : places
  ORDER ||--|{ LINE-ITEM : contains
  CUSTOMER {
    string name PK
    string email
    int age
  }
  ORDER {
    int id PK
    date placed
  }`,
  gantt: `gantt
  title A Gantt Diagram
  dateFormat YYYY-MM-DD
  section Section
    A task          :a1, 2024-01-01, 30d
    Another task    :after a1, 20d
  section Another
    Task in Another :crit, 2024-01-12, 12d
    another task    :done, 24d
    milestone       :milestone, 2024-02-20, 0d`,
  pie: `pie showData
  title Key elements in Product X
  "Calcium" : 42.96
  "Potassium" : 50.05
  "Magnesium" : 10.01
  "Iron" : 5`,
  quadrant: `quadrantChart
  title Reach and engagement of campaigns
  x-axis Low Reach --> High Reach
  y-axis Low Engagement --> High Engagement
  quadrant-1 We should expand
  quadrant-2 Need to promote
  quadrant-3 Re-evaluate
  quadrant-4 May be improved
  Campaign A: [0.3, 0.6]
  Campaign B: [0.45, 0.23]
  Campaign C: [0.57, 0.69]`,
  xychart: `xychart-beta
  title "Sales Revenue"
  x-axis [jan, feb, mar, apr, may]
  y-axis "Revenue (in $)" 4000 --> 11000
  bar [5000, 6000, 7500, 8200, 9500]
  line [5000, 6000, 7500, 8200, 9500]`,
  timeline: `timeline
  title History of Social Media Platform
  2002 : LinkedIn
  2004 : Facebook
       : Google
  2005 : YouTube
  2006 : Twitter`,
  mindmap: `mindmap
  root((mindmap))
    Origins
      Long history
      Popularisation
    Research
      On effectiveness
    Tools
      Pen and paper
      Mermaid`,
  gitgraph: `gitGraph
  commit
  commit
  branch develop
  checkout develop
  commit
  commit tag: "v1.0"
  checkout main
  merge develop
  commit`,
  journey: `journey
  title My working day
  section Go to work
    Make tea: 5: Me
    Go upstairs: 3: Me
    Do work: 1: Me, Cat`,
  requirement: `requirementDiagram
  requirement test_req {
    id: 1
    text: the test text.
    risk: high
    verifymethod: test
  }
  element test_entity {
    type: simulation
  }
  test_entity - satisfies -> test_req`,
  sankey: `sankey-beta
  Agricultural 'waste',Bio-conversion,124.729
  Bio-conversion,Liquid,0.597
  Bio-conversion,Losses,26.862
  Bio-conversion,Solid,280.322`,
  packet: `packet-beta
  0-15: "Source Port"
  16-31: "Destination Port"
  32-63: "Sequence Number"`,
  block: `block-beta
  columns 3
  a b c
  d["A wide one"]:2 e`,
  kanban: `kanban
  Todo
    id1[Create Documentation]
    id2[Create Blog about the new diagram]
  In progress
    id3[Create renderer]`,
  architecture: `architecture-beta
  group api(cloud)[API]
  service db(database)[Database] in api
  service server(server)[Server] in api
  db:L -- R:server`,
  c4: `C4Context
  title System Context diagram
  Person(customerA, "Banking Customer A", "A customer of the bank.")
  System(SystemAA, "Internet Banking System", "Allows customers to view information.")
  Rel(customerA, SystemAA, "Uses")`,
  radar: `radar-beta
  axis A, B, C, D
  curve c1{1, 2, 3, 4}
  curve c2{4, 3, 2, 1}`,
  treemap: `treemap-beta
"Category A"
    "Item A1": 10
    "Item A2": 20
"Category B"
    "Item B1": 15`,
  // Hostile input: what Mermaid emits for it is what the scope must cope with (ADR 0291).
  hostileFlowchart: `flowchart TD
  A["<img src=x onerror=alert(1)>Label"] --> B["<b>bold</b> <a href='javascript:alert(1)'>x</a>"]
  B --> C
  click A "javascript:alert(1)" "tip"
  click B href "https://example.com/" _blank
  click C call alert(1)
  classDef evil fill:#f00,stroke:#333,font-family:Evil Font
  class C evil
  style B fill:#0f0,stroke-width:4px,color:red`,
  hostileSequence: `sequenceDiagram
  participant A as <img src=x onerror=alert(1)>
  link A: Evil @ javascript:alert(1)
  link A: Web @ https://example.com
  A->>A: <script>alert(1)</script>`,
};

const DIST = resolve(webRoot, 'node_modules/mermaid/dist');
const TYPES: Record<string, string> = { '.mjs': 'text/javascript', '.js': 'text/javascript', '.html': 'text/html' };

const browser = await chromium.launch({ channel: process.env['PLAYWRIGHT_CHANNEL'] ?? 'msedge' });
try {
  const page = await browser.newPage();
  await page.route('https://record.folio.invalid/**', async (route) => {
    const path = new URL(route.request().url()).pathname;
    if (path === '/index.html') {
      await route.fulfill({ contentType: 'text/html', body: '<!doctype html><html><body><div id="work"></div></body></html>' });
      return;
    }

    const file = resolve(DIST, `.${path.replace(/^\/mermaid/, '')}`);
    if (!file.startsWith(DIST)) {
      await route.abort();
      return;
    }

    await route.fulfill({ contentType: TYPES[extname(file)] ?? 'application/octet-stream', body: readFileSync(file) });
  });
  await page.route((url) => !url.href.startsWith('https://record.folio.invalid/'), (route) => route.abort());
  await page.goto('https://record.folio.invalid/index.html');
  mkdirSync(outDir, { recursive: true });
  for (const [name, source] of Object.entries(SAMPLES)) {
    const prepared = config.prepareMermaidSource(source);
    const site = config.mermaidSiteConfig(config.DEFAULT_PALETTES.light, prepared.config);
    const result = await page.evaluate(
      async ({ site, text, id, moduleUrl }) => {
        const mermaid = ((await import(/* @vite-ignore */ moduleUrl)) as { default: { initialize(c: unknown): void; render(id: string, text: string, el: Element): Promise<{ svg: string }> } }).default;
        mermaid.initialize(site);
        const work = document.getElementById('work');
        if (work === null) throw new Error('no work element');
        try {
          return { svg: (await mermaid.render(id, text, work)).svg };
        } catch (e) {
          return { error: e instanceof Error ? e.message : String(e) };
        }
      },
      { site, text: prepared.text, id: RECORDED_ID, moduleUrl: '/mermaid/mermaid.esm.min.mjs' },
    );
    if ('error' in result) {
      console.error(`${name}: ${result.error}`);
      process.exitCode = 1;
      continue;
    }

    writeFileSync(resolve(outDir, `${name}.svg`), result.svg, 'utf8');
    console.log(`${name}: ${String(result.svg.length)} chars`);
  }
} finally {
  await browser.close();
}
