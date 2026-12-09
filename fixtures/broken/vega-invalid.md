# Broken: invalid Vega

Not valid JSON:

```vega
{ "width": 200, "height": 100,, }
```

Valid JSON but invalid Vega (scale references a data set that does not exist):

```vega
{
  "$schema": "https://vega.github.io/schema/vega/v6.json",
  "width": 200,
  "height": 100,
  "scales": [{"name": "x", "type": "linear", "domain": {"data": "missing", "field": "v"}, "range": "width"}],
  "marks": [{"type": "rect", "from": {"data": "missing"}}]
}
```
