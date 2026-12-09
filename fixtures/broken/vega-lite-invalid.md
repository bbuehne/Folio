# Broken: invalid Vega-Lite

Not valid JSON (trailing comma and unquoted key):

```vega-lite
{
  "$schema": "https://vega.github.io/schema/vega-lite/v6.json",
  mark: "bar",
}
```

Valid JSON but invalid Vega-Lite (unknown mark type, missing data field):

```vega-lite
{
  "$schema": "https://vega.github.io/schema/vega-lite/v6.json",
  "data": {"values": [{"a": 1}]},
  "mark": "definitely-not-a-mark",
  "encoding": {"x": {"field": "a", "type": "not-a-type"}}
}
```

Missing relative data file:

```vega-lite
{
  "$schema": "https://vega.github.io/schema/vega-lite/v6.json",
  "data": {"url": "data/no-such-file.csv"},
  "mark": "point",
  "encoding": {"x": {"field": "a", "type": "quantitative"}}
}
```
