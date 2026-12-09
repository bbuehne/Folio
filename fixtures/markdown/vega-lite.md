# Vega-Lite charts

Specs target Vega-Lite 6 (`$schema` v6; checked against vega-lite 6.5.0 docs).

## Inline data

```vega-lite
{
  "$schema": "https://vega.github.io/schema/vega-lite/v6.json",
  "description": "A simple bar chart with embedded data.",
  "width": 300,
  "height": 200,
  "data": {
    "values": [
      {"a": "A", "b": 28}, {"a": "B", "b": 55}, {"a": "C", "b": 43},
      {"a": "D", "b": 91}, {"a": "E", "b": 81}, {"a": "F", "b": 53}
    ]
  },
  "mark": "bar",
  "encoding": {
    "x": {"field": "a", "type": "ordinal"},
    "y": {"field": "b", "type": "quantitative"}
  }
}
```

## Relative data file (data/cars.csv, next to this document)

```vega-lite
{
  "$schema": "https://vega.github.io/schema/vega-lite/v6.json",
  "description": "Scatter plot loading data/cars.csv relative to this document.",
  "width": 300,
  "height": 250,
  "data": {"url": "data/cars.csv"},
  "mark": "point",
  "encoding": {
    "x": {"field": "Horsepower", "type": "quantitative"},
    "y": {"field": "Miles_per_Gallon", "type": "quantitative"},
    "color": {"field": "Origin", "type": "nominal"}
  }
}
```

## Relative JSON data file

```vega-lite
{
  "$schema": "https://vega.github.io/schema/vega-lite/v6.json",
  "width": 300,
  "height": 150,
  "data": {"url": "data/cars.json"},
  "mark": "bar",
  "encoding": {
    "y": {"field": "Name", "type": "nominal"},
    "x": {"field": "Horsepower", "type": "quantitative"}
  }
}
```
