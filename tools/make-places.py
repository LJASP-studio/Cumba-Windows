#!/usr/bin/env python3
"""Make src/Cumba/Assets/Places.tsv.gz from GeoNames' cities15000.zip.

The Weather widget names "Use My Location" after the nearest place in this list, found on
the PC. Source: https://download.geonames.org/export/dump/cities15000.zip (places of more
than 15,000 people), by GeoNames, under CC BY 4.0. Keeps the number, position, population and
name of each town or city; leaves out parts of towns and places that no longer exist.

    python3 -I tools/make-places.py <path to cities15000.zip>
"""
import csv
import gzip
import io
import sys
import zipfile
from pathlib import Path

OUT = Path(__file__).resolve().parent.parent / "src" / "Cumba" / "Assets" / "Places.tsv.gz"

# Sections of a town, and historical, abandoned or destroyed places.
SKIP = {"PPLX", "PPLH", "PPLQ", "PPLW", "PPLCH"}


def main(source: str) -> None:
    rows = []
    with zipfile.ZipFile(source) as archive:
        with archive.open("cities15000.txt") as raw:
            text = io.TextIOWrapper(raw, encoding="utf-8")
            for fields in csv.reader(text, delimiter="\t", quoting=csv.QUOTE_NONE):
                if len(fields) < 19 or fields[6] != "P" or fields[7] in SKIP:
                    continue
                number, name, latitude, longitude, population = fields[0], fields[1].strip(), fields[4], fields[5], fields[14]
                if not number.isdigit() or not name or "\t" in name:
                    continue
                if not population.isdigit():
                    continue
                rows.append((float(latitude), float(longitude), int(number), int(population), name))
    # Sorted, with fixed precision and no timestamp, so the same source gives the same file.
    rows.sort()
    lines = "".join(f"{n}\t{la:.4f}\t{lo:.4f}\t{pop}\t{name}\n" for la, lo, n, pop, name in rows)
    with open(OUT, "wb") as out:
        with gzip.GzipFile(filename="", mode="wb", fileobj=out, compresslevel=9, mtime=0) as packed:
            packed.write(lines.encode("utf-8"))
    print(f"{len(rows)} places, {OUT.stat().st_size} bytes -> {OUT}")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    main(sys.argv[1])
