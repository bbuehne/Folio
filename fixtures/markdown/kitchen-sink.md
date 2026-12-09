---
title: Kitchen sink
description: Exercises every item in SPEC 4.1 in one file
tags: [fixture, kitchen-sink]
---

# Kitchen sink

Every item of SPEC section 4.1 appears below.

## CommonMark basics

*Emphasis*, **strong**, ***both***, `inline code`, ~~strikethrough~~, a [link](https://example.com "with title"), and an autolink: https://example.com and <https://example.org>.

> A blockquote
>
> with two paragraphs.

1. Ordered one
2. Ordered two
   - Nested bullet
   - Another

Hard break at end of line  
next line. A thematic break follows.

---

## GFM table with alignment

| Left | Center | Right |
|:-----|:------:|------:|
| a    |   b    |     1 |
| c    |   d    |    22 |

## Task list

- [ ] Open task
- [x] Done task

## Footnote

Text with a footnote.[^k]

[^k]: Footnote body.

## Alerts

> [!NOTE]
> Note.

> [!TIP]
> Tip.

> [!IMPORTANT]
> Important.

> [!WARNING]
> Warning.

> [!CAUTION]
> Caution.

## Math

Inline $a^2 + b^2 = c^2$ and block:

$$
\int_0^1 x^2\,dx = \frac{1}{3}
$$

```math
E = mc^2
```

## Mermaid

```mermaid
flowchart TD
    A[Start] --> B{Ok?}
    B -->|yes| C[Done]
    B -->|no| A
```

```mermaid
sequenceDiagram
    Alice->>Bob: Hello
    Bob-->>Alice: Hi
```

```mermaid
pie
    "A" : 40
    "B" : 60
```

## Vega-Lite (inline)

```vega-lite
{
  "$schema": "https://vega.github.io/schema/vega-lite/v6.json",
  "width": 200, "height": 120,
  "data": {"values": [{"a": "A", "b": 3}, {"a": "B", "b": 7}, {"a": "C", "b": 5}]},
  "mark": "bar",
  "encoding": {"x": {"field": "a", "type": "ordinal"}, "y": {"field": "b", "type": "quantitative"}}
}
```

## Vega-Lite (relative data file)

```vega-lite
{
  "$schema": "https://vega.github.io/schema/vega-lite/v6.json",
  "width": 200, "height": 150,
  "data": {"url": "data/cars.csv"},
  "mark": "point",
  "encoding": {"x": {"field": "Horsepower", "type": "quantitative"}, "y": {"field": "Miles_per_Gallon", "type": "quantitative"}}
}
```

## Vega

```vega
{
  "$schema": "https://vega.github.io/schema/vega/v6.json",
  "width": 200, "height": 120, "padding": 5,
  "data": [{"name": "t", "values": [{"k": "x", "v": 4}, {"k": "y", "v": 9}, {"k": "z", "v": 6}]}],
  "scales": [
    {"name": "xs", "type": "band", "domain": {"data": "t", "field": "k"}, "range": "width", "padding": 0.1},
    {"name": "ys", "type": "linear", "domain": {"data": "t", "field": "v"}, "nice": true, "range": "height"}
  ],
  "axes": [{"orient": "bottom", "scale": "xs"}, {"orient": "left", "scale": "ys"}],
  "marks": [{"type": "rect", "from": {"data": "t"}, "encode": {"enter": {
    "x": {"scale": "xs", "field": "k"}, "width": {"scale": "xs", "band": 1},
    "y": {"scale": "ys", "field": "v"}, "y2": {"scale": "ys", "value": 0}, "fill": {"value": "tomato"}}}}]
}
```

## GeoJSON

```geojson
{"type": "Feature", "properties": {"name": "Box"}, "geometry": {"type": "Polygon", "coordinates": [[[-97.5, 32.4], [-96.0, 32.4], [-96.0, 33.2], [-97.5, 33.2], [-97.5, 32.4]]]}}
```

## TopoJSON

```topojson
{
  "type": "Topology",
  "objects": {"sq": {"type": "Polygon", "arcs": [[0]]}},
  "arcs": [[[0, 0], [0, 10], [10, 10], [10, 0], [0, 0]]]
}
```

## Syntax-highlighted code

```csharp
public static int Add(int a, int b) => a + b;
```

```python
print("hello")
```

```typescript
const x: number = 1;
```

## Heading anchors and outline

### Anchor target level 3

#### Anchor target level 4

Link to an anchor: [jump to math](#math).

## Emoji, definition list, sub/superscript, highlight, abbreviation

:rocket: :tada: :smile:

Term
: Definition

H~2~O and x^2^, ==highlighted==, and HTML spec.

*[HTML]: Hyper Text Markup Language

## Raw inline HTML

<span style="color: crimson">Crimson via span style</span> and <mark>mark element</mark>.

Should NOT execute (must be sanitized):

<script>alert('kitchen-sink script - bug if you see this')</script>
<img src="images/sample.png" onerror="alert('kitchen-sink onerror - bug')" alt="img with onerror stripped">
<iframe src="https://example.com/" title="remote iframe should be removed"></iframe>

## Relative image and link

![Local](images/sample.png)

[Sibling doc](math.md)

## Remote image (blocked by default)

![Remote](https://example.com/remote.png)

## Broken block (inline error box expected, rest still renders)

```mermaid
flowchart LR
    A --> --> B [
```

After the broken block, this paragraph must still render.
