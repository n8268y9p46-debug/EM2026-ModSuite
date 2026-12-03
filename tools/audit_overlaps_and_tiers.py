import json
from pathlib import Path

ROOT = Path(r".")
atlas = json.loads((ROOT / "tools" / "atlas_data.json").read_text(encoding="utf-8"))
vanilla = atlas["vanilla"]
mod = atlas["mod"]

v_names = {x["name"].lower(): x for x in vanilla}
m_names = {x["name"].lower(): x for x in mod}

print("=== EXACT DUPLICATES BETWEEN VANILLA & MOD ===")
for k in sorted(set(v_names) & set(m_names)):
    v, m = v_names[k], m_names[k]
    print(f"  DUP: {v['name']} | Vanilla(id={v['id']}, tier={v['tier']}, parody={v['parodyName']}) vs Mod(id={m['id']}, tier={m['tier']})")

print("\n=== SUBSTRING / CLOSE MATCHES ===")
for mk, m in sorted(m_names.items()):
    for vk, v in v_names.items():
        if mk != vk and (mk in vk or vk in mk) and min(len(mk), len(vk)) >= 4:
            print(f"  CLOSE: Mod={m['name']}({m['tier']}) <-> Vanilla={v['name']}({v['tier']})")

print("\n=== VANILLA D-TIER & C-TIER SAMPLE (ALL 158) ===")
for tier in ["D", "C"]:
    items = [f"{x['name']}[{x['id']}]" for x in vanilla if x["origTier"] == tier]
    print(f"\nVanilla orig {tier} ({len(items)}):")
    print(", ".join(items))

print("\n=== VANILLA S-TIER (ALL 80) ===")
items_s = [f"{x['name']}[{x['id']}]" for x in vanilla if x["origTier"] == "S"]
print(", ".join(items_s))
