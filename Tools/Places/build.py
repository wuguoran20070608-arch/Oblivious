"""Rebuild the local, simplified ODbL data file from Geofabrik regional PBF files.

Pass the directory containing named *.osm.pbf extracts and a NEW destination file.
No downloads and no application changes. See the project notice for attribution.
"""
from pathlib import Path
import csv
import json
import subprocess
import sys
from tempfile import TemporaryDirectory

if len(sys.argv) != 3:
    raise SystemExit("build.py SOURCE_DIRECTORY NEW_OUTPUT_JSON")

input_dir = Path(sys.argv[1]).resolve()
output = Path(sys.argv[2]).resolve()
if output.exists():
    raise SystemExit("Choose a new output path")

units = {"hubei": "4201", "beijing": "1101", "shanghai": "3101",
         "guangdong": "4401 4403", "zhejiang": "3301", "sichuan": "5101",
         "chongqing": "5001 5002", "jiangsu": "3201", "shaanxi": "6101",
         "hunan": "4301", "tianjin": "1201"}
root = Path(__file__).resolve().parents[2]
with (root/"src/Assets/Places/places.tsv").open(encoding="utf8") as stream:
    expected = {r["code"]:r["district"] for r in csv.DictReader(stream, delimiter="\t") if r["district"]}
records = []
with TemporaryDirectory(dir=output.parent) as temp:
    for province, prefixes in units.items():
        target = Path(temp) / (province+".json")
        subprocess.run([sys.executable, str(Path(__file__).with_name("extract.py")),
                        str(input_dir/(province+".osm.pbf")), str(target), *prefixes.split()], check=True)
        records.extend(json.loads(target.read_text(encoding="utf8")))
if len(records)!=len(expected) or {r["code"]:r["name"] for r in records}!=expected:
    raise ValueError("Unmatched areas")
with output.open("x", encoding="utf8", newline="\n") as f:
    f.write("[\n"+",\n".join(json.dumps(r, ensure_ascii=False, separators=(",",":")) for r in records)+"\n]\n")
print(f"Verified {len(records)} areas")
