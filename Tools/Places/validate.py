"""Validate the final, quantized geometry. No downloads or changes to the data."""
import csv
import json
from pathlib import Path
import sys
from shapely import Point, Polygon
from shapely.ops import unary_union

folder = Path(__file__).resolve().parents[2]/"src/Assets/Places"
with (folder/"places.tsv").open(encoding="utf-8-sig") as f:
    entries = list(csv.DictReader(f, delimiter="\t"))
path = Path(sys.argv[1]) if len(sys.argv) > 1 else folder/"districts.json"
records = json.loads(path.read_text(encoding="utf-8-sig"))
index = {row["code"]:row for row in entries if row["district"]}
if len(entries) != len({row["code"] for row in entries}):
    raise ValueError("Duplicate place IDs")
if len(records)!=len(index) or {row["code"] for row in records}!=index.keys():
    raise ValueError("Invalid set of district codes")

shapes = {}
ring_count = 0
for row in records:
    code = row["code"]
    if row["name"] != index[code]["district"]:
        raise ValueError(f"Name mismatch: {code}")
    polygon = Polygon()
    for vertices in row["rings"]:
        if len(vertices) < 6 or len(vertices) % 2 or not all(isinstance(v, int) for v in vertices):
            raise ValueError(f"Bad coordinates: {code}")
        ring = Polygon([(x/1e5, y/1e5) for x,y in zip(vertices[::2], vertices[1::2])])
        if ring.is_empty or not ring.is_valid:
            raise ValueError(f"Invalid ring: {code}")
        polygon = polygon.symmetric_difference(ring)
        ring_count += 1
    if polygon.is_empty or not polygon.is_valid:
        raise ValueError(f"Invalid polygon: {code}")
    center = Point(row["lon"],row["lat"])
    if not polygon.contains(center) or polygon.boundary.distance(center) <= .0013:
        raise ValueError(f"Invalid or ambiguous sample: {code}")
    shapes[code] = polygon

# Allow small seams from independent simplification within the ambiguity margin.
# A lens wide enough for a point 80 m inside two districts would cause bad matches.
for code, polygon in shapes.items():
    for other, neighbour in shapes.items():
        if code >= other or not polygon.intersects(neighbour):
            continue
        overlap = polygon.intersection(neighbour)
        if not overlap.buffer(-.0007).is_empty:
            raise ValueError(f"Wide overlap between {code} and {other}")
for city in dict.fromkeys(row["city"] for row in entries):
    districts = [shapes[code] for code, row in index.items() if row["city"] == city]
    if not districts or not unary_union(districts).is_valid:
        raise ValueError(f"Invalid combined geometry: {city}")
print(f"PASS {len(index)} districts, {ring_count} rings, one interior point per district")
