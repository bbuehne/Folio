# Vega charts

Full Vega specs (Vega 6; checked against vega 6.x docs).

## Inline data

```vega
{
  "$schema": "https://vega.github.io/schema/vega/v6.json",
  "description": "A basic bar chart with inline data.",
  "width": 300,
  "height": 200,
  "padding": 5,
  "data": [
    {
      "name": "table",
      "values": [
        {"category": "A", "amount": 28},
        {"category": "B", "amount": 55},
        {"category": "C", "amount": 43},
        {"category": "D", "amount": 91}
      ]
    }
  ],
  "scales": [
    {"name": "xscale", "type": "band", "domain": {"data": "table", "field": "category"}, "range": "width", "padding": 0.05},
    {"name": "yscale", "type": "linear", "domain": {"data": "table", "field": "amount"}, "nice": true, "range": "height"}
  ],
  "axes": [
    {"orient": "bottom", "scale": "xscale"},
    {"orient": "left", "scale": "yscale"}
  ],
  "marks": [
    {
      "type": "rect",
      "from": {"data": "table"},
      "encode": {
        "enter": {
          "x": {"scale": "xscale", "field": "category"},
          "width": {"scale": "xscale", "band": 1},
          "y": {"scale": "yscale", "field": "amount"},
          "y2": {"scale": "yscale", "value": 0},
          "fill": {"value": "steelblue"}
        }
      }
    }
  ]
}
```

## Relative data file (data/cars.csv)

```vega
{
  "$schema": "https://vega.github.io/schema/vega/v6.json",
  "description": "Scatter plot of data/cars.csv, resolved relative to this document.",
  "width": 300,
  "height": 250,
  "padding": 5,
  "data": [
    {"name": "cars", "url": "data/cars.csv", "format": {"type": "csv", "parse": {"Horsepower": "number", "Miles_per_Gallon": "number"}}}
  ],
  "scales": [
    {"name": "x", "type": "linear", "domain": {"data": "cars", "field": "Horsepower"}, "range": "width", "nice": true},
    {"name": "y", "type": "linear", "domain": {"data": "cars", "field": "Miles_per_Gallon"}, "range": "height", "nice": true}
  ],
  "axes": [
    {"orient": "bottom", "scale": "x", "title": "Horsepower"},
    {"orient": "left", "scale": "y", "title": "MPG"}
  ],
  "marks": [
    {
      "type": "symbol",
      "from": {"data": "cars"},
      "encode": {
        "enter": {
          "x": {"scale": "x", "field": "Horsepower"},
          "y": {"scale": "y", "field": "Miles_per_Gallon"},
          "size": {"value": 50},
          "fill": {"value": "#4c78a8"}
        }
      }
    }
  ]
}
```
