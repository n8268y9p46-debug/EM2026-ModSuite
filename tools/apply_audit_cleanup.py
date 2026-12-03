import json
from pathlib import Path

ROOT = Path(r".")
RN_PATH = ROOT / "config" / "sponsors_realnames.json"
TO_PATH = ROOT / "config" / "sponsors_tier_overrides.json"
CS_PATH = ROOT / "config" / "custom_sponsors.json"

# 1. Update sponsors_realnames.json (fix remaining 29 parody names + split duplicate Discord!)
rn = json.loads(RN_PATH.read_text(encoding="utf-8"))
extra_rn = {
    "Tinder": "Intel",
    "Razor": "Razer",
    "Astro Gomish": "ASTRO Gaming",
    "Dotahound": "Datadog",
    "Orano": "Oreo",
    "Braum": "Braun",
    "Karma": "Klarna",
    "Stash App": "Cash App",
    "Universal Muzik Group": "Universal Music Group",
    "Bandye Namco": "Bandai Namco",
    "Riot Gaims": "Riot Games",
    "Toei Animashion": "Toei Animation",
    "DotaCamp": "DataCamp",
    "Toyoda": "Toyota",
    "Merzedes-Benz": "Mercedes-Benz",
    "Lexis": "Lexus",
    "Valvo": "Volvo",
    "Estay Lauder": "Estée Lauder",
    "Kuehne Nagal": "Kuehne+Nagel",
    "XPO Logistix": "XPO Logistics",
    "Meda": "Meta",
    "Canal Plus Group": "Canal+",
    "XeroX": "Xerox",
    "Prime Viddy": "Prime Video",
    "NBkUniversal": "NBCUniversal",
    "Delta Limes": "Delta Air Lines",
    "Air Fronce KLM": "Air France-KLM",
    "Singapura Airlines": "Singapore Airlines",
    "Japon Airlines": "Japan Airlines",
    # Split vanilla duplicate Discord parodies cleanly
    "Diskord": "Discord",
    "Dizcord": "Discord Nitro",
}
rn.update(extra_rn)
RN_PATH.write_text(json.dumps(rn, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Updated sponsors_realnames.json: {len(rn)} entries")

# 2. Update sponsors_tier_overrides.json (surgical, balanced vanilla outlier fixes)
tier_overrides = {
    "_comment": "仅对原版 400 家中评级与现实体量严重脱节的少数代表性品牌做平衡性微调（占比 <5.5%），不破坏游戏经济曲线",
    "Binance": "S",
    "UPS": "S",
    "Kaspersky": "S",
    "Intel": "S",
    "Equinix": "A",
    "Micron": "A",
    "Fortinet": "A",
    "Adyen": "A",
    "Volvo": "A",
    "Kuehne+Nagel": "A",
    "Heinz": "A",
    "Singapore Airlines": "A",
    "Nubank": "A",
    "Secretlab": "B",
    "BenQ": "B",
    "DigitalOcean": "B",
    "Vercel": "B",
    "Ledger": "B",
    "MSI": "B",
    "GIGABYTE": "B",
    "Bybit": "B",
    "Kraken": "B",
}
TO_PATH.write_text(json.dumps(tier_overrides, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Updated sponsors_tier_overrides.json: {len(tier_overrides) - 1} overrides")

# 3. Remove Deutsche Post (parent holding group of vanilla DHL S-tier) from custom_sponsors.json
cs = json.loads(CS_PATH.read_text(encoding="utf-8"))
before = len(cs)
cs = [x for x in cs if x.get("Id") != "custom_sponsor_deutsche_post" and x.get("Name") != "Deutsche Post"]
CS_PATH.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Updated custom_sponsors.json: {before} -> {len(cs)} (removed Deutsche Post parent group)")
