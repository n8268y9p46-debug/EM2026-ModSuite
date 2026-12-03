import json
from collections import Counter
from pathlib import Path

atlas = json.loads(Path(r".\tools\atlas_data.json").read_text(encoding="utf-8"))
all_sp = atlas["vanilla"] + atlas["mod"]
c = Counter(x["name"].lower() for x in all_sp)
print("=== DUPLICATE NAMES ACROSS ALL 568 ===")
for name, cnt in sorted(c.items()):
    if cnt > 1:
        hits = [x for x in all_sp if x["name"].lower() == name]
        for h in hits:
            print(f"  {h['name']} | src={h['source']} id={h['id']} tier={h['tier']} cat={h['category']} parody={h['parodyName']}")

print("\n=== VANILLA ITEMS WHERE NAME == PARODY (POTENTIAL UN-RENAMED) ===")
same = [x for x in atlas["vanilla"] if x["name"].lower() == x["parodyName"].lower()]
print(f"Count={len(same)}")
for x in same:
    print(f"  [{x['id']:>3s}] {x['name']} ({x['origTier']})")
