import json, re
from pathlib import Path

ROOT = Path(r".")
cs = json.loads((ROOT / "config" / "custom_sponsors.json").read_text(encoding="utf-8"))

bad_pat = re.compile(r"同样|同上|类似|前者|后者|上面|老二|老大|如前|上述|提示词|另外一家")
hits = []
for sp in cs:
    d = sp.get("DescriptionZh", "")
    if bad_pat.search(d):
        hits.append((sp["Id"], sp["Name"], d))

print(f"Total custom={len(cs)}, dangling/context-leak hits={len(hits)}:")
for sid, name, d in hits:
    print(f"  [{name}] {d}")

print("\n=== Sample 25 custom descriptions ===")
for sp in cs[:25]:
    print(f"  [{sp['Name']}] {sp.get('DescriptionZh','')}")
