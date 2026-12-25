# 0294. Mermaid labels are SVG text: `htmlLabels: false`, no `foreignObject`

- **Status:** Accepted (revisit)
- **Amended by:** ADR 0883 (Mermaid 13)
- **Date:** 2026-12-10
- **Task:** folio-7aq.7

## Context

By default Mermaid draws flowchart, class, state and mindmap labels as HTML inside `foreignObject`
(`htmlLabels: true`), which allows Markdown-ish formatting and line wrapping, and math (`$$...$$`) through KaTeX.
That HTML is produced from document text and sanitized only by Mermaid's DOMPurify call, and inside
`foreignObject` it is a full HTML context (`img`, `iframe`, forms, event handlers if anything slips through).
Allowing it in the scope would put most of the general HTML allowlist inside every diagram.

## Decision

- `htmlLabels: false` at the top level, fixed after the document's configuration, and removed from every
  per-diagram section (ADR 0292). Labels are `text`/`tspan`: real text, selectable, exposed to UI Automation
  (a FlaUI test reads a flowchart label).
- `foreignObject` is not in the mermaid scope (ADR 0291): whatever Mermaid still draws in one (journey diagram
  icons) is dropped with its content.
- Math in labels is not supported: Mermaid's KaTeX import is stubbed (ADR 0295), and such a diagram shows the
  error box "Math ($$...$$) in Mermaid labels is not supported in Folio."

## Consequences

- Labels lose HTML formatting (`<b>`, `<br>` show as text or Mermaid's own line breaks). `markdownAutoWrap` still
  applies to SVG labels. Documents written for GitHub with HTML labels render as plain text labels.
- Revisit only together with a way to sanitize label HTML with the general allowlist inside a contained context.
