# GeoJSON map fences

## Point and polygon (FeatureCollection)

```geojson
{
  "type": "FeatureCollection",
  "features": [
    {
      "type": "Feature",
      "properties": {"name": "Dallas"},
      "geometry": {"type": "Point", "coordinates": [-96.797, 32.7767]}
    },
    {
      "type": "Feature",
      "properties": {"name": "A rough box"},
      "geometry": {
        "type": "Polygon",
        "coordinates": [[[-97.5, 32.4], [-96.0, 32.4], [-96.0, 33.2], [-97.5, 33.2], [-97.5, 32.4]]]
      }
    },
    {
      "type": "Feature",
      "properties": {"name": "A line"},
      "geometry": {"type": "LineString", "coordinates": [[-97.5, 32.4], [-96.8, 32.8], [-96.0, 33.2]]}
    }
  ]
}
```

## Bare geometry

```geojson
{"type": "Point", "coordinates": [-0.1276, 51.5072]}
```
