import json
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent
HTML_PATH = BASE_DIR / "EM2026_Sponsors_Atlas.html"

html = HTML_PATH.read_text(encoding="utf-8")

marker = "const SPONSORS = "
start = html.index(marker) + len(marker)
sponsors, _ = json.JSONDecoder().raw_decode(html, start)

def export_tiers(tiers, out_name):
    items = [
        {k: v for k, v in s.items() if k != "img"}
        for s in sponsors
        if s.get("src") == "mod" and s.get("tier") in tiers
    ]
    out_path = BASE_DIR / out_name
    out_path.write_text(json.dumps(items, ensure_ascii=False, indent=2), encoding="utf-8")
    counts = "，".join(f"Mod {t}：{sum(1 for x in items if x['tier'] == t)} 家" for t in tiers)
    print(f"提取完成：共 {len(items)} 家（{counts}）-> {out_path}")

def export_all(out_name):
    items = [{k: v for k, v in s.items() if k != "img"} for s in sponsors]
    out_path = BASE_DIR / out_name
    out_path.write_text(json.dumps(items, ensure_ascii=False, indent=2), encoding="utf-8")
    v_cnt = sum(1 for x in items if x.get("src") == "vanilla")
    m_cnt = sum(1 for x in items if x.get("src") == "mod")
    c_cnt = sum(1 for x in items if x.get("src") == "charity")
    print(f"全收录提取完成：共 {len(items)} 家（原版 {v_cnt} 家，Mod 商业 {m_cnt} 家，独立公益 {c_cnt} 家）-> {out_path}")

def export_charity(out_name):
    items = [
        {k: v for k, v in s.items() if k != "img"}
        for s in sponsors
        if s.get("src") == "charity"
    ]
    out_path = BASE_DIR / out_name
    out_path.write_text(json.dumps(items, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"公益机构提取完成：共 {len(items)} 家 -> {out_path}")

export_all("EM2026_All_Sponsors.json")
export_tiers(("S",), "EM2026_Mod_S.json")
export_tiers(("A", "B"), "EM2026_Mod_AB.json")
export_tiers(("C", "D"), "EM2026_Mod_CD.json")
export_charity("EM2026_Humanitarian_Agency.json")
