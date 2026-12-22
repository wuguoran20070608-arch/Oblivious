"""Build the offline hit-test database from local Geofabrik OSM extracts.
Python 3.12, osmium 4.2.0, shapely 2.1.2. No network, no runtime dependencies.
Run once per province (PBF, JSON output, one or more administrative code prefixes).
"""
import os
os.environ.setdefault("OSMIUM_POOL_THREADS", "2")
import csv
import json
import pathlib
import sys

import osmium as osm
from shapely import Point, Polygon, make_valid
from shapely.ops import polylabel, unary_union

source, target, *prefixes = sys.argv[1:]
if not prefixes:
    raise SystemExit("extract.py PROVINCE.osm.pbf OUTPUT.json PREFIX [PREFIX ...]")

places = pathlib.Path(__file__).resolve().parents[2] / "src/Assets/Places/places.tsv"
with places.open(encoding="utf-8-sig") as stream:
    index = {r["district"]: r["code"] for r in csv.DictReader(stream, delimiter="\t")
             if r["district"] and r["code"].startswith(tuple(prefixes))}
relations, ways, centers = {}, set(), set()
for r in osm.FileProcessor(source, osm.osm.RELATION).with_filter(
        osm.filter.TagFilter(("boundary", "administrative"))):
    code = r.tags.get("division_code", r.tags.get("ref:admin:CN", r.tags.get("ref:zh:gbcode", "")))
    name = r.tags.get("name:zh-Hans", r.tags.get("name", ""))
    if name == "武汉经济技术开发区（汉南区）":
        name = "汉南区"
    # The relation geometries are current but some OSM objects still bear codes
    # retired by county-to-district changes. Match only these reviewed relation IDs.
    corrected = {3221184:"330113", 2791692:"510118", 3581605:"510117", 3202703:"430121",
                 2693396:"500120", 2693403:"500151", 2194821:"500152", 2693402:"500153"}
    code = corrected.get(r.id,code)
    if r.id == 3218563:  # Xuzhou's Gulou, not Nanjing's
        continue
    if name not in index or (code and code != index[name]):
        continue
    code = index[name]
    if r.tags.get("admin_level") not in ("5", "6"):
        continue
    members = {m.role: m.ref for m in r.members if m.type == "n" and m.role in ("admin_centre", "label")}
    centers.update(members.values())
    ways.update(m.ref for m in r.members if m.type == "w" and m.role in ("outer", "inner", ""))
    relations[r.id] = (code, name, members)
print("relations", len(relations), "ways", len(ways), flush=True)
# Geofabrik clips provinces. Some detached parts of existing county relations appear
# in neighboring extracts, e.g. part of Beijing's Xicheng relation is inside Tianjin.
adjacent = {"beijing": ["tianjin"], "tianjin": ["hebei"],
            "chongqing": ["sichuan"], "shanghai": ["jiangsu", "anhui"]}
base = pathlib.Path(source)
extras = adjacent.get(base.name.split(".")[0], [])
sources = [base] + [base.with_name(name + ".osm.pbf") for name in extras]
locations, segments = {}, {}
for current in sources:
    needed = ways - segments.keys()
    if not needed:
        break
    if not current.exists():
        continue
    nodes = set(centers) if current == base else set()
    for way in osm.FileProcessor(str(current), osm.osm.WAY).with_filter(osm.filter.IdFilter(needed)):
        segments[way.id] = [n.ref for n in way.nodes]
        nodes.update(segments[way.id])
    if not nodes:
        continue
    for n in osm.FileProcessor(str(current), osm.osm.NODE).with_filter(osm.filter.IdFilter(nodes)):
        locations[n.id] = (n.location.lon, n.location.lat)
    print(current.name, "missing segments", len(ways) - len(segments))
if ways - segments.keys():
    raise ValueError(f"Missing boundary segments {ways - segments.keys()}")

out = pathlib.Path(target)
subset = out.with_suffix(".selection.osm.pbf")
with osm.SimpleWriter(str(subset), overwrite=True) as writer:
    for node_id in sorted(locations):
        writer.add_node(osm.osm.mutable.Node(id=node_id, location=locations[node_id]))
    for way_id in sorted(segments):
        writer.add_way(osm.osm.mutable.Way(id=way_id, nodes=segments[way_id]))
    for item in osm.FileProcessor(source, osm.osm.RELATION).with_filter(osm.filter.IdFilter(set(relations))):
        members = [(m.type, m.ref, m.role) for m in item.members if m.type == "w"
                   and m.role in ("outer", "inner", "")]
        writer.add_relation(item.replace(members=members))
rows = {}
for area in osm.FileProcessor(str(subset)).with_areas():
    if not area.is_area() or area.from_way() or area.orig_id() not in relations:
        continue
    code, name, centers = relations[area.orig_id()]
    def points(ring):
        return [(n.lon, n.lat) for n in ring]
    polys = [Polygon(points(ring), [points(hole) for hole in area.inner_rings(ring)])
             for ring in area.outer_rings()]
    shape = make_valid(unary_union(polys)).simplify(0.00009, preserve_topology=True)
    polygons = [shape] if isinstance(shape, Polygon) else list(shape.geoms)
    main = max(polygons, key=lambda p: p.area)
    center = None
    for role in ("admin_centre", "label"):
        pos = locations.get(centers.get(role))
        if pos and shape.contains(Point(pos)) and Point(pos).distance(shape.boundary) > .0015:
            center = Point(pos)
            break
    if center is None:
        role = "interior"
        center = polylabel(main, tolerance=.00025)
    if code in rows:
        raise ValueError("Duplicate OSM code " + code)
    rings = []
    for poly in polygons:
        if not isinstance(poly, Polygon):
            continue
        for ring in [poly.exterior, *poly.interiors]:
            rings.append([round(v * 100000) for pair in list(ring.coords)[:-1] for v in pair])
    rows[code] = dict(code=code, name=name, relation=area.orig_id(), role=role,
                      lon=round(center.x, 5), lat=round(center.y, 5), rings=rings)
print("missing", [r for r in relations.values() if r[0] not in rows])
print("unmatched names", [name for name, code in index.items() if code not in rows])
if set(index.values()) != set(rows):
    raise ValueError("District set mismatch")
out.write_text(json.dumps(sorted(rows.values(), key=lambda r: r["code"]), ensure_ascii=False,
                          separators=(",", ":")), encoding="utf8")
for r in sorted(rows.values(), key=lambda r: r["code"]):
    print(r["code"], r["name"], r["lat"], r["lon"], r["role"], len(r["rings"]))
