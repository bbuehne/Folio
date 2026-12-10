/**
 * Stands in for `katex` inside Mermaid's bundle (folio-7aq.7, ADR 0295). Mermaid renders `$$...$$` in labels with
 * KaTeX to MathML or HTML inside `foreignObject`, which the mermaid scope does not allow (ADR 0291); bundling it would
 * also add a second KaTeX (Mermaid wants ^0.18, Folio ships its own). A diagram with math in a label shows this error
 * instead. vite.config.ts maps Mermaid's `import('katex')` here.
 */
const katex = {
  renderToString(): never {
    throw new Error('Math ($$...$$) in Mermaid labels is not supported in Folio.');
  },
};

export default katex;
