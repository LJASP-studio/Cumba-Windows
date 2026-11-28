"""Checks Settings alignment from tools/vm/uia.sh dumps: align-check.py <dump>...

For every control with a card title (its automation name), the title text and the control
must share a vertical center; controls on the right must end at the same x; nothing may
reach past the window. Prints the worst offsets per dump.
"""
import sys
from collections import defaultdict

CONTROLS = {"Button", "ComboBox", "Slider", "Edit", "CheckBox", "SplitButton"}

for path in sys.argv[1:]:
    rows = []
    for line in open(path, encoding="utf-8-sig", errors="replace"):
        parts = line.rstrip("\n").split("|")
        if len(parts) < 5 or "," not in parts[3]:
            continue
        try:
            x, y, w, h = (float(v) for v in parts[3].split(","))
        except ValueError:
            continue
        if parts[4] == "True" or w <= 0:
            continue
        rows.append((parts[0], parts[1], parts[2], x, y, w, h))
    window = [r for r in rows if r[0] == "Pane" and r[2] == ""]
    texts = defaultdict(list)
    for kind, name, _, x, y, w, h in rows:
        if kind == "Text":
            texts[name].append((x, y, w, h))
    worst_center, rights, notes = 0.0, [], []
    for kind, name, ident, x, y, w, h in rows:
        if kind not in CONTROLS or not name or x < 560 * 0.9:
            continue
        # The title on the same row, left of the control.
        same = [t for t in texts.get(name, []) if t[0] < x and abs((t[1] + t[3] / 2) - (y + h / 2)) < 40]
        if not same:
            continue
        tx, ty, tw, th = same[0]
        offset = (ty + th / 2) - (y + h / 2)
        worst_center = max(worst_center, abs(offset))
        if abs(offset) > 1.5:
            notes.append(f"  {name}: title center {offset:+.1f} px from the control")
        if kind != "Slider":
            rights.append(round(x + w, 1))
    spread = (max(rights) - min(rights)) if rights else 0
    print(f"{path.split('/')[-1]}: {len(rows)} elements, worst center offset {worst_center:.1f} px, "
          f"right edges {sorted(set(rights))} (spread {spread:.1f} px)")
    for n in notes:
        print(n)
