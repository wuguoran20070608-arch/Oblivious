"""Independently recalculate monthly values from the portable ERA5 data.
Python 3.10+ standard library. From source, run python -I -B Tools/CheckWeather34.py
Optionally pass the Assets/History directory from a different build as the sole argument.
"""
from collections import Counter
from datetime import date, timedelta
from decimal import Decimal, ROUND_HALF_UP
from pathlib import Path
import gzip
import json
import sys

folder = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[1] / "src/Assets/History"


def require(ok, message):
    if not ok:
        raise ValueError(message)


def read(grid, name):
    with gzip.open(folder / f"ERA5-{grid}-{name}.json.gz") as stream:
        return json.load(stream, parse_float=Decimal)


def check_period(values, first, last):
    length = (last - first).days + 1
    require(len(values) == length, "Unexpected day count")
    require(all(d == (first + timedelta(i)).isoformat() for i, d in enumerate(values)),
            "Missing or duplicated date")


def climate(dates, label):
    dates = [d for d in dates if "1991-01-01" <= d <= "2020-12-31"]
    check_period(dates, date(1991, 1, 1), date(2020, 12, 31))
    count = Counter(x[5:] for x in dates)
    require(len(count) == 366 and all(v == (8 if k == "02-29" else 30) for k, v in count.items()),
            "Climate sample count")
    print(f"{label} 1991-2020: {len(dates)} rows, {len(count)} calendar days, Feb 29 n={count['02-29']}")


wuhan = "30.50-114.25"
daily = read(wuhan, "archive")
extras = read(wuhan, "extras")
calendar = [x["date"] for x in daily]
check_period(calendar, date(1991, 1, 1), date(2026, 12, 15))
require([x["date"] for x in extras] == calendar, "Wind, snow and rain join key")
require({x["md"] for x in read(wuhan, "modes")} == {d[5:] for d in calendar}, "Weather code dates")
climate(calendar, "Wuhan")
for grid, name in (("31.25-121.50", "Shanghai"), ("40.00-116.50", "Beijing")):
    dates = []
    for start in (1991, 2006):
        data = read(grid, start)["daily"]
        require(all(len(c) == len(data["time"]) for c in data.values()), "Column size mismatch")
        dates.extend(data["time"])
    climate(dates, name)

june = [r for r in daily if r["date"].startswith("2026-06-")]
require(len(june) == 30, "June length")
print("Wuhan 2026-06     max     mean      min   first maximum    first minimum")
for key in ("hi", "lo", "mm", "wind"):
    valid = [r for r in june if r[key] is not None]
    require(len(valid) == len(june), "June coverage for " + key)
    high = max(valid, key=lambda r: r[key])
    low = min(valid, key=lambda r: r[key])
    total = sum(r[key] for r in valid)
    avg = (Decimal(total) / len(valid)).quantize(Decimal("0.01"), rounding=ROUND_HALF_UP)
    print(f"{key:12}{high[key]:8} {avg:8} {low[key]:8}    {high['date']}       {low['date']}")
    if key == "hi":
        require(high["date"] == "2026-06-27", "Hottest day mismatch")
    if key == "mm":
        require((total, high[key], avg) == (Decimal("165.7"), Decimal("37.9"), Decimal("5.52")),
                "Daily precipitation mismatch")
        print(f"June total precipitation {total} mm")
snow = [x["snow"] for x in extras if x["date"].startswith("2024-02-")]
require(len(snow) == 29 and sum(snow) == Decimal("11.97"), "Leap month mismatch")
print(f"2024-02 snowfall {sum(snow)} cm, {len(snow)} days")
print("PASS independent Python calculations")
