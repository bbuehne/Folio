# TopoJSON map fences

## Two adjoining squares sharing an arc

Arc 1 is shared; the East polygon traverses it reversed (`-2`).

```topojson
{
  "type": "Topology",
  "objects": {
    "squares": {
      "type": "GeometryCollection",
      "geometries": [
        {"type": "Polygon", "properties": {"name": "West"}, "arcs": [[0, 1]]},
        {"type": "Polygon", "properties": {"name": "East"}, "arcs": [[2, -2]]}
      ]
    }
  },
  "arcs": [
    [[10, 10], [0, 10], [0, 0], [10, 0]],
    [[10, 0], [10, 10]],
    [[10, 0], [20, 0], [20, 10], [10, 10]]
  ]
}
```
