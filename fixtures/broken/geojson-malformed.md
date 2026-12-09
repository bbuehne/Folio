# Broken: malformed GeoJSON

Not valid JSON:

```geojson
{"type": "Point", "coordinates": [1, 2
```

Valid JSON but not valid GeoJSON (unknown type, bad coordinates):

```geojson
{"type": "Teleporter", "coordinates": "nowhere"}
```

Polygon ring not closed and coordinates out of range:

```geojson
{"type": "Polygon", "coordinates": [[[0, 0], [500, 0], [500, 500]]]}
```

Broken TopoJSON (arc index out of range):

```topojson
{"type": "Topology", "objects": {"o": {"type": "Polygon", "arcs": [[7]]}}, "arcs": []}
```
