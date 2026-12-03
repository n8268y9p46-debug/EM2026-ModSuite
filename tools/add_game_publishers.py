import io, json, sys
from pathlib import Path
from PIL import Image
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite, try_wiki

ROOT = Path(r".")
TO_PATH = ROOT / "config" / "sponsors_tier_overrides.json"
CS_PATH = ROOT / "config" / "custom_sponsors.json"
OUT_DIR = ROOT / "assets" / "sponsors_png"

# 1. Update vanilla tier overrides: Steam -> S, Epic Games -> A
to = json.loads(TO_PATH.read_text(encoding="utf-8"))
to["Steam"] = "S"
to["Epic Games"] = "A"
TO_PATH.write_text(json.dumps(to, ensure_ascii=False, indent=2), encoding="utf-8")
print("Updated sponsors_tier_overrides.json: Steam=S, Epic Games=A")

# 2. Add EA (S), Activision (A), Blizzard (A) to custom_sponsors.json
NEW_3 = [
    {
        "Id": "custom_sponsor_ea",
        "Name": "EA",
        "Nick": "Electronic Arts",
        "Country": "United States",
        "Tier": "S",
        "Type": "Culture",
        "DescriptionZh": "美国艺电（Electronic Arts），全球最具影响力的电子游戏发行巨头之一，手握 EA Sports FC、Apex 英雄、战地、模拟人生等众多顶级 IP。",
        "DescriptionEn": "Electronic Arts, one of the world's largest video game publishers behind EA Sports FC, Apex Legends, Battlefield, and The Sims.",
    },
    {
        "Id": "custom_sponsor_activision",
        "Name": "Activision",
        "Nick": "动视",
        "Country": "United States",
        "Tier": "A",
        "Type": "Culture",
        "DescriptionZh": "动视（Activision），创立于 1979 年的老牌美国游戏发行商，以《使命召唤》（Call of Duty）系列闻名全球。",
        "DescriptionEn": "Veteran American video game publisher founded in 1979, best known worldwide for the Call of Duty franchise.",
    },
    {
        "Id": "custom_sponsor_blizzard",
        "Name": "Blizzard",
        "Nick": "暴雪娱乐",
        "Country": "United States",
        "Tier": "A",
        "Type": "Culture",
        "DescriptionZh": "暴雪娱乐（Blizzard Entertainment），曾缔造《魔兽世界》《星际争霸》《暗黑破坏神》《守望先锋》等殿堂级游戏系列的美国知名开发商。",
        "DescriptionEn": "Blizzard Entertainment, iconic American game developer behind World of Warcraft, StarCraft, Diablo, and Overwatch.",
    },
]

cs = json.loads(CS_PATH.read_text(encoding="utf-8"))
by_id = {x["Id"]: x for x in cs}
for item in NEW_3:
    if item["Id"] in by_id:
        by_id[item["Id"]].update(item)
    else:
        cs.append(item)
        by_id[item["Id"]] = item
CS_PATH.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Updated custom_sponsors.json: total custom={len(cs)}")

# 3. Fetch official vector SVGs
# EA -> SimpleIcons ea (crisp white/red)
ea_b, _ = fetch_polite("https://cdn.simpleicons.org/ea", timeout=10, retries=0)
ea_ok = ea_b and b"<svg" in ea_b and render_svg_resvg(ea_b.decode("utf-8", errors="ignore"), OUT_DIR / "custom_sponsor_ea.png", fill_hex="#FF4747")
print("EA logo:", ea_ok)

# Activision -> Wikimedia Activision.svg
act_b, _ = fetch_polite("https://commons.wikimedia.org/wiki/Special:FilePath/Activision.svg", timeout=12, retries=1)
act_ok = act_b and b"<svg" in act_b and render_svg_resvg(act_b.decode("utf-8", errors="ignore"), OUT_DIR / "custom_sponsor_activision.png")
if not act_ok:
    act_ok = bool(try_wiki("Activision logo", OUT_DIR / "custom_sponsor_activision.png"))
print("Activision logo:", act_ok)

# Blizzard -> Wikimedia Blizzard_Entertainment_Logo_2015.svg
blz_b, _ = fetch_polite("https://commons.wikimedia.org/wiki/Special:FilePath/Blizzard_Entertainment_Logo_2015.svg", timeout=12, retries=1)
blz_ok = blz_b and b"<svg" in blz_b and render_svg_resvg(blz_b.decode("utf-8", errors="ignore"), OUT_DIR / "custom_sponsor_blizzard.png")
if not blz_ok:
    blz_ok = bool(try_wiki("Blizzard Entertainment logo", OUT_DIR / "custom_sponsor_blizzard.png"))
print("Blizzard logo:", blz_ok)
