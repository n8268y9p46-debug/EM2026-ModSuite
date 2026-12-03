import json, os, re
from collections import Counter, defaultdict
from pathlib import Path
import msgpack

ROOT = Path(r".")
rn = {k.strip().lower(): v.strip() for k, v in json.loads((ROOT / "config" / "sponsors_realnames.json").read_text(encoding="utf-8")).items() if not k.startswith("_")}
cs = json.loads((ROOT / "config" / "custom_sponsors.json").read_text(encoding="utf-8"))

save_p = Path(os.path.expanduser("~")) / "AppData/LocalLow/NeuronaGames/EsportsManager/Save/24610/SlotData.mpack"
raw_vanilla = msgpack.unpackb(save_p.read_bytes(), raw=False, strict_map_key=False)[16]

all_items = []
for row in raw_vanilla:
    sid, parody, desc = str(row[0]), str(row[1]).strip(), str(row[2]).strip()
    real = rn.get(parody.lower(), parody)
    all_items.append(("vanilla", sid, real, parody, int(row[6]), desc[:60]))
for sp in cs:
    all_items.append(("mod", sp["Id"], sp["Name"], "", sp.get("Type", ""), sp.get("DescriptionZh", "")[:60]))

# 1. Exact duplicates
by_name = defaultdict(list)
for it in all_items:
    by_name[it[2].lower()].append(it)

print("=== EXACT DUPLICATE NAMES ===")
for k, v in sorted(by_name.items()):
    if len(v) > 1:
        for x in v:
            print(" ", x)

# 2. Same first-word brand families (vanilla + mod)
by_first = defaultdict(list)
for it in all_items:
    w = re.sub(r"[^a-z0-9]", "", it[2].lower().split()[0])
    if len(w) >= 3:
        by_first[w].append(it)

print("\n=== SAME FIRST-WORD BRAND FAMILIES ===")
for k, v in sorted(by_first.items()):
    if len(v) > 1:
        names = [f"{x[2]}({x[0]}:{x[1]})" for x in v]
        print(f"  {k}: " + " | ".join(names))
