import json
import os
import re
from collections import Counter
from pathlib import Path
import msgpack
import UnityPy

ROOT = Path(r".")
GD = Path(r"D:\SteamLibrary\steamapps\common\Esports Manager 2026\EsportsManager_Data")
OUT_VANILLA_PNG = ROOT / "assets" / "vanilla_sponsors_png"
OUT_VANILLA_PNG.mkdir(parents=True, exist_ok=True)
ATLAS_DATA = ROOT / "tools" / "atlas_data.json"

# 1. Load globalgamemanagers + resources.assets to get ResourceManager container paths!
print("Loading ResourceManager from EsportsManager_Data ...")
env = UnityPy.load(str(GD / "globalgamemanagers"), str(GD / "resources.assets"))
rm_paths = {}
for obj in env.objects:
    if obj.type.name == "ResourceManager":
        rm = obj.read()
        for path, pptr in rm.m_Container:
            low = path.lower()
            if "sponsor" in low:
                rm_paths[path] = pptr
print(f"Found {len(rm_paths)} ResourceManager sponsor paths")

extracted = 0
for path, pptr in rm_paths.items():
    stem = Path(path).stem
    if not stem.isdigit():
        continue
    out_p = OUT_VANILLA_PNG / f"{stem}.png"
    if out_p.exists() and out_p.stat().st_size > 100:
        extracted += 1
        continue
    try:
        asset = pptr.read()
        if asset.type.name not in ("Texture2D", "Sprite"):
            continue
        img = asset.image.convert("RGBA")
        img.thumbnail((200, 200))
        img.save(out_p, "PNG", optimize=True)
        extracted += 1
    except Exception as e:
        print("  err:", path, e)

print(f"Extracted/verified {extracted} vanilla sponsor PNGs!")

# 2. Load Chinese descriptions from live_dumps/i18n_ers.json (utf-8-sig)
zh_descs = {}
ers_p = ROOT / "tools" / "live_dumps" / "i18n_ers.json"
if ers_p.exists():
    raw_i18n = json.loads(ers_p.read_text(encoding="utf-8-sig"))
    if isinstance(raw_i18n, str):
        raw_i18n = json.loads(raw_i18n)
    desc_tbl = raw_i18n.get("tables", {}).get("Descriptions", {})
    for k, v in desc_tbl.items():
        if k.startswith("sponsor/"):
            sid = k.split("/", 1)[1]
            zh_descs[sid] = v.get("zh", "") if isinstance(v, dict) else str(v)
print(f"Loaded {len(zh_descs)} ZH vanilla descriptions from i18n_ers.json")

# 3. Build complete 568-sponsor dataset
TIER_MAP = {0: "D", 1: "C", 2: "B", 3: "A", 4: "S"}
TYPE_ZH = {
    0: "硬件设备", 1: "外设装备", 2: "基础设施", 3: "服饰鞋履", 4: "食品饮料",
    5: "生活方式", 6: "金融服务", 7: "出行交通", 8: "旅游酒店", 9: "电竞与游戏",
    10: "教育培训", 11: "健康医疗", 12: "零售电商", 13: "媒体社交", 14: "博彩竞猜",
    15: "网络安全", 16: "电信通信", 17: "域名与主机",
}
VANILLA_SECURITY_NAMES = {"Kaspersky", "Kaspersec", "Palo Alto Networks", "Palo-Alt Net", "Fortinet", "Fortnett", "CrowdStrike", "MobStrike"}

save_p = Path(os.path.expanduser("~")) / "AppData/LocalLow/NeuronaGames/EsportsManager/Save/24610/SlotData.mpack"
slot_obj = msgpack.unpackb(save_p.read_bytes(), raw=False, strict_map_key=False)
raw_vanilla = slot_obj[16]

rn_raw = json.loads((ROOT / "config" / "sponsors_realnames.json").read_text(encoding="utf-8"))
realnames = {k.strip().lower(): v.strip() for k, v in rn_raw.items() if not k.startswith("_")}
rn_rules = [(re.compile(r"(?<![A-Za-z0-9])" + re.escape(k.strip()) + r"(?![A-Za-z0-9])"), v.strip())
            for k, v in sorted(rn_raw.items(), key=lambda x: -len(x[0])) if not k.startswith("_")]
tier_overrides = {k.strip().lower(): v.strip().upper()
                  for k, v in json.loads((ROOT / "config" / "sponsors_tier_overrides.json").read_text(encoding="utf-8")).items()
                  if not k.startswith("_")}

def clean_desc(text: str) -> str:
    if not text:
        return ""
    s = text
    for rx, rep in rn_rules:
        if rx.search(s):
            s = rx.sub(rep, s)
    return s

vanilla_records = []
for row in raw_vanilla:
    sid = str(row[0])
    parody_name = str(row[1]).strip()
    en_desc = str(row[2]).strip()
    country = str(row[4]).strip()
    orig_tier = TIER_MAP.get(int(row[5]), "D")
    orig_type_id = int(row[6])
    real_name = realnames.get(parody_name.lower(), parody_name)
    final_tier = tier_overrides.get(real_name.lower(), orig_tier)
    eff_type_id = 15 if (real_name in VANILLA_SECURITY_NAMES or parody_name in VANILLA_SECURITY_NAMES) else orig_type_id
    zh_d = clean_desc(zh_descs.get(sid, "")) or clean_desc(en_desc)
    vanilla_records.append({
        "id": sid,
        "name": real_name,
        "parodyName": parody_name,
        "country": country,
        "tier": final_tier,
        "origTier": orig_tier,
        "tierOverridden": (final_tier != orig_tier),
        "category": TYPE_ZH.get(eff_type_id, "其他"),
        "source": "vanilla",
        "descZh": zh_d,
        "png": str(OUT_VANILLA_PNG / f"{sid}.png"),
    })
vanilla_records.sort(key=lambda x: int(x["id"]))

CUSTOM_TYPE_ZH = {
    "Hardware": "硬件设备", "Peripherals": "外设装备", "Infrastructure": "基础设施 / AI",
    "Apparel": "服饰鞋履", "FoodAndDrink": "食品饮料", "Lifestyle": "生活方式",
    "Finance": "金融与支付", "Mobility": "出行与物流", "Travel": "旅游与通信",
    "Gaming": "电竞与游戏", "Education": "教育培训", "Health": "健康医疗",
    "Retail": "零售电商", "Media": "媒体社交", "Betting": "博彩竞猜",
    "Security": "网络安全", "Telecom": "电信通信", "Hosting": "域名与主机",
}

custom_raw = json.loads((ROOT / "config" / "custom_sponsors.json").read_text(encoding="utf-8"))
custom_records = []
for sp in custom_raw:
    sid = sp["Id"]
    custom_records.append({
        "id": sid,
        "name": sp["Name"],
        "parodyName": "",
        "country": sp.get("Country", ""),
        "tier": sp.get("Tier", "C").upper(),
        "origTier": sp.get("Tier", "C").upper(),
        "tierOverridden": False,
        "category": CUSTOM_TYPE_ZH.get(sp.get("Type", ""), sp.get("Type", "")),
        "source": "mod",
        "descZh": sp.get("DescriptionZh") or sp.get("DescriptionEn") or "",
        "png": str(ROOT / "assets" / "sponsors_png" / f"{sid}.png"),
    })

ATLAS_DATA.write_text(json.dumps({"vanilla": vanilla_records, "mod": custom_records}, ensure_ascii=False, indent=2), encoding="utf-8")

print("\n=== MOD SPONSORS BY TIER (AUDIT) ===")
for tier in ["S", "A", "B", "C", "D"]:
    items = [f"{x['name']}({x['category']})" for x in custom_records if x["tier"] == tier]
    print(f"  [{tier}] ({len(items)}): " + ", ".join(items))

print("\nVanilla PNGs ready:", sum(1 for x in vanilla_records if Path(x["png"]).exists()), "/ 400")
print("Mod PNGs ready:    ", sum(1 for x in custom_records if Path(x["png"]).exists()), "/", len(custom_records))
