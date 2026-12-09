# Mixed valid and broken blocks

Each broken block must show its own inline error box. Every valid block (marked VALID) must still render.

## 1. VALID Mermaid

```mermaid
flowchart LR
    A[Valid before] --> B[Still renders]
```

## 2. BROKEN Mermaid

```mermaid
flowchart LR
    A --> --> B [
```

## 3. VALID math

Inline $x^2 + y^2$ and

$$
\frac{a}{b}
$$

## 4. BROKEN math

$$
\frac{1}{
$$

## 5. VALID Vega-Lite

```vega-lite
{
  "$schema": "https://vega.github.io/schema/vega-lite/v6.json",
  "width": 200, "height": 100,
  "data": {"values": [{"a": "A", "b": 1}, {"a": "B", "b": 3}]},
  "mark": "bar",
  "encoding": {"x": {"field": "a", "type": "ordinal"}, "y": {"field": "b", "type": "quantitative"}}
}
```

## 6. BROKEN Vega-Lite

```vega-lite
{ not json at all
```

## 7. VALID GeoJSON

```geojson
{"type": "Point", "coordinates": [-96.797, 32.7767]}
```

## 8. BROKEN GeoJSON

```geojson
{"type": "Teleporter"}
```

## 9. VALID Mermaid again

```mermaid
pie
    "Last valid block" : 1
    "Still renders" : 2
```

Final paragraph: reached only if the preview survived every broken block.
