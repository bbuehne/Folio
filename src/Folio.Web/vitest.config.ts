import { defineConfig } from 'vitest/config';

// ARCHITECTURE 1.2 item 4: the markdown module is DOM-free, so its tests run in the plain
// `node` environment. If that module ever touches the DOM, those tests fail. The same holds for the
// live preview's worker code (`*.node.test.ts` under tests/unit/render, folio-7aq.14).
const nodeTests = [
  'tests/unit/markdown/**/*.test.ts',
  'src/markdown/**/*.test.ts',
  'tests/unit/tooling/**/*.test.ts',
  'tests/unit/render/**/*.node.test.ts',
  'tests/unit/csv/**/*.node.test.ts', // the CSV parser, sorter and table builder run in the table worker (folio-7aq.17)
  'tests/unit/log/**/*.node.test.ts', // the log view's levels, JSON lines, index, filter and layout are DOM-free (folio-d64.8, ADR 0874)
  'tests/unit/notebook/**/*.node.test.ts', // reading a notebook and drawing its cells happen in the render worker (folio-d64.9, ADR 0875)
  'tests/unit/find/**/*.node.test.ts', // the find bar's matching and command routing are DOM-free (folio-6ov, ADR 0824)
  'tests/unit/pdfview/**/*.node.test.ts', // the PDF view's channel validation and position logic are DOM-free (folio-7kw.4, ADR 0203)
];

export default defineConfig({
  test: {
    projects: [
      {
        extends: false,
        test: {
          name: { label: 'node', color: 'green' },
          environment: 'node',
          include: nodeTests,
        },
      },
      {
        extends: false,
        test: {
          name: { label: 'dom', color: 'blue' },
          environment: 'happy-dom',
          include: ['tests/unit/**/*.test.ts', 'src/**/*.test.ts'],
          exclude: [...nodeTests, '**/node_modules/**'],
        },
      },
    ],
  },
});
