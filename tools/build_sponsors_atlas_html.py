import base64
from html import escape
import io
import json
import os
import re
from collections import Counter
from pathlib import Path
from PIL import Image
import msgpack
import UnityPy
import sys
sys.path.insert(0, r".\tools")
from sponsor_urls import get_official_url

ROOT = Path(r".")
GD = Path(r"D:\SteamLibrary\steamapps\common\Esports Manager 2026\EsportsManager_Data")
OUT_VANILLA_PNG = ROOT / "assets" / "vanilla_sponsors_png"
OUT_VANILLA_PNG.mkdir(parents=True, exist_ok=True)
CUSTOM_JSON = ROOT / "config" / "custom_sponsors.json"
HTML_OUT = ROOT / "EM2026_Sponsors_Atlas.html"
LOADING_CREDITS = (ROOT / "assets" / "loading_credits" / "credits.txt").read_text(encoding="utf-8-sig").strip()

# 0. Apply final tier audit tweak in custom_sponsors.json (DouYu A -> B for 2026 realism)
custom_raw = json.loads(CUSTOM_JSON.read_text(encoding="utf-8"))
for sp in custom_raw:
    if sp.get("Id") == "custom_sponsor_douyu" or sp.get("Name") == "DouYu":
        sp["Tier"] = "B"
CUSTOM_JSON.write_text(json.dumps(custom_raw, ensure_ascii=False, indent=2), encoding="utf-8")

# 1. Extract all 400 vanilla sponsor PNGs from resources.assets via ResourceManager
print("Extracting 400 vanilla sponsor PNGs from EsportsManager_Data ...")
env = UnityPy.load(str(GD / "globalgamemanagers"), str(GD / "resources.assets"))
extracted = 0
for obj in env.objects:
    if obj.type.name == "ResourceManager":
        rm = obj.read()
        for path, pptr in rm.m_Container:
            low = path.lower()
            if not low.startswith("sponsors/"):
                continue
            stem = Path(path).stem
            if not stem.isdigit():
                continue
            out_p = OUT_VANILLA_PNG / f"{stem}.png"
            if out_p.exists() and out_p.stat().st_size > 100:
                extracted += 1
                continue
            try:
                asset = pptr.read()
                if not hasattr(asset, "image"):
                    continue
                img = asset.image.convert("RGBA")
                img.thumbnail((160, 160), Image.Resampling.LANCZOS)
                img.save(out_p, "PNG", optimize=True)
                extracted += 1
            except Exception as e:
                print("  err:", path, e)

print(f"Vanilla PNGs ready: {len(list(OUT_VANILLA_PNG.glob('*.png')))} (loop={extracted})")

# 2. Load Chinese descriptions from live_dumps/i18n_ers.json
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

# 3. Build complete 568-sponsor records
TIER_MAP = {0: "D", 1: "C", 2: "B", 3: "A", 4: "S"}
TYPE_ZH = {
    0: "硬件设备", 1: "外设装备", 2: "基础设施", 3: "服饰鞋履", 4: "食品饮料",
    5: "生活方式", 6: "金融与支付", 7: "博彩竞猜", 8: "文化娱乐", 9: "教育与效率",
    10: "汽车出行", 11: "个护健康", 12: "物流快递", 13: "媒体社交", 14: "旅游酒店",
    15: "网络安全", 16: "电信通信", 17: "域名与主机", 18: "大型机械", 19: "公益", 20: "人工智能",
}
CUSTOM_TYPE_ZH = {
    "Hardware": "硬件设备", "Peripherals": "外设装备", "Infrastructure": "基础设施",
    "Apparel": "服饰鞋履", "FoodAndDrink": "食品饮料", "Consumables": "食品饮料",
    "Lifestyle": "生活方式", "Finance": "金融与支付", "Mobility": "汽车出行",
    "Automotive": "汽车出行", "Logistics": "物流快递", "Travel": "旅游酒店",
    "Gaming": "文化娱乐", "Culture": "文化娱乐", "Onboarding": "教育与效率",
    "Education": "教育与效率", "Health": "个护健康", "Hygiene": "个护健康",
    "Retail": "生活方式", "Media": "媒体社交", "Betting": "博彩竞猜",
    "Security": "网络安全", "Telecom": "电信通信", "Hosting": "域名与主机",
    "HeavyMachinery": "大型机械", "Charity": "公益", "AI": "人工智能",
}
CATEGORY_BRIEF = {
    "硬件设备": "核心硬件 / 消费电子与计算设备制造商",
    "外设装备": "电竞外设、键鼠、显示器与专业硬件装备",
    "基础设施": "云计算、半导体、数据中心与底层技术基建",
    "基础设施 / AI": "人工智能大模型、AI 应用、开发者工具、大数据采集与云计算基建",
    "服饰鞋履": "运动潮牌、奢品鞋履服饰与战队联名周边",
    "食品饮料": "快餐连锁、咖啡茶饮、零食与能量饮料",
    "生活方式": "瑞士腕表、潮流消费、家居影音与日常生活品牌",
    "金融与支付": "跨国银行、国际支付、跨境财富与身份咨询、数字银行与加密金融",
    "汽车出行": "汽车制造商、新能源车企与出行品牌",
    "物流快递": "国际快递、国家邮政、海空货运与供应链物流",
    "旅游酒店": "航空公司、全球酒店集团、旅游出入境与跨境 eSIM 通信",
    "文化娱乐": "游戏开发发行、数字游戏交易、影视动漫与电竞赛事盛会",
    "教育与效率": "在线教育、协作办公、语音社区与效率工具",
    "个护健康": "个人护理、运动营养与健康科技品牌",
    "媒体社交": "视频流媒体、直播平台、体育资讯社区、电竞工具与社交媒体",
    "博彩竞猜": "合规电竞与体育竞猜娱乐平台",
    "网络安全": "终端反病毒、企业网络安全、VPN 与密码管理",
    "电信通信": "全球基础电信运营商（MNO）及虚拟运营商（MVNO）",
    "域名与主机": "全球域名注册商、网站托管、VPS 与独立服务器",
    "大型机械": "工程机械、重工制造、大型客机制造与超级基建集团",
    "公益": "国际公益组织、联合国人道机构与电竞慈善伙伴（独立计数，游戏内仅象征性月赞助 $50–$200）",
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
real_countries_p = ROOT / "config" / "sponsors_countries.json"
real_countries = ({k.strip().lower(): v.strip()
                   for k, v in json.loads(real_countries_p.read_text(encoding="utf-8")).items()
                   if not k.startswith("_")} if real_countries_p.exists() else {})
briefs_p = ROOT / "config" / "sponsor_briefs.json"
brand_briefs = (json.loads(briefs_p.read_text(encoding="utf-8")) if briefs_p.exists() else {})

def clean_desc(text: str) -> str:
    if not text:
        return ""
    s = text
    for rx, rep in rn_rules:
        if rx.search(s):
            s = rx.sub(rep, s)
    return s

def img_to_webp_b64(path: Path, max_dim: int = 128) -> str:
    if not path.exists():
        return ""
    im = Image.open(path).convert("RGBA")
    im.thumbnail((max_dim, max_dim), Image.Resampling.LANCZOS)
    buf = io.BytesIO()
    im.save(buf, format="WEBP", quality=82, method=4)
    return "data:image/webp;base64," + base64.b64encode(buf.getvalue()).decode("ascii")

items = []

# Vanilla 400
for row in raw_vanilla:
    sid = str(row[0])
    parody_name = str(row[1]).strip()
    en_desc = str(row[2]).strip()
    country = str(row[4]).strip()
    orig_tier = TIER_MAP.get(int(row[5]), "D")
    orig_type_id = int(row[6])
    real_name = "Razer Blade" if sid == "14" else realnames.get(parody_name.lower(), parody_name)
    country = real_countries.get(real_name.lower(), country)
    final_tier = tier_overrides.get(real_name.lower(), orig_tier)
    eff_type_id = (
        15 if (real_name in VANILLA_SECURITY_NAMES or parody_name in VANILLA_SECURITY_NAMES)
        else (13 if real_name in ("Discord", "Discord Nitro") else orig_type_id)
    )
    cat = TYPE_ZH.get(eff_type_id, "其他")
    zh_d = clean_desc(zh_descs.get(sid, "")) or clean_desc(en_desc)
    # Prefer real official replacement logo in assets/sponsors_png/{sid}.png over vanilla fake parody icon!
    real_png = ROOT / "assets" / "sponsors_png" / f"{sid}.png"
    png_p = real_png if real_png.exists() else (OUT_VANILLA_PNG / f"{sid}.png")
    items.append({
        "id": f"v_{sid}",
        "name": real_name,
        "parody": parody_name if parody_name.lower() != real_name.lower() else "",
        "country": country,
        "tier": final_tier,
        "origTier": orig_tier,
        "tierAdjusted": (final_tier != orig_tier),
        "cat": cat,
        "brief": brand_briefs.get(f"v_{sid}", CATEGORY_BRIEF.get(cat, cat)),
        "desc": zh_d,
        "url": get_official_url(real_name),
        "src": "vanilla",
        "img": img_to_webp_b64(png_p, 128),
    })

# Mod commercial + independent Charity partners
for sp in custom_raw:
    sid = sp["Id"]
    is_charity = sp.get("Type", "").strip().lower() == "charity"
    cat = CUSTOM_TYPE_ZH.get(sp.get("Type", ""), sp.get("Type", ""))
    png_p = ROOT / "assets" / "sponsors_png" / f"{sid}.png"
    items.append({
        "id": sid,
        "name": sp["Name"],
        "parody": "",
        "country": sp.get("Country", ""),
        "tier": sp.get("Tier", "C").upper(),
        "origTier": sp.get("Tier", "C").upper(),
        "tierAdjusted": False,
        "cat": cat,
        "brief": brand_briefs.get(sid, CATEGORY_BRIEF.get(cat, cat)),
        "desc": sp.get("DescriptionZh") or sp.get("DescriptionEn") or "",
        "atlasNote": sp.get("AtlasNote", ""),
        "url": get_official_url(sp["Name"]),
        "src": "charity" if is_charity else "mod",
        "img": img_to_webp_b64(png_p, 128),
    })

tier_rank = {"S": 0, "A": 1, "B": 2, "C": 3, "D": 4}
items.sort(key=lambda x: (1 if x["src"] == "charity" else 0, tier_rank.get(x["tier"], 9), 0 if x["src"] == "mod" else 1, x["name"].lower()))

cats = sorted(set(x["cat"] for x in items))
data_json = json.dumps(items, ensure_ascii=False)
cats_json = json.dumps(cats, ensure_ascii=False)

v_cnt = sum(1 for x in items if x["src"] == "vanilla")
m_cnt = sum(1 for x in items if x["src"] == "mod")
charity_cnt = sum(1 for x in items if x["src"] == "charity")
total_cnt = v_cnt + m_cnt  # Commercial total = 700 (Charity counted separately!)
adj_items = [x for x in items if x["src"] == "vanilla" and x["tierAdjusted"]]
adj_cnt = len(adj_items)
adj_up_cnt = sum(1 for x in adj_items if tier_rank[x["tier"]] < tier_rank[x["origTier"]])
adj_down_cnt = sum(1 for x in adj_items if tier_rank[x["tier"]] > tier_rank[x["origTier"]])
tc = Counter(x["tier"] for x in items if x["src"] != "charity")

HTML_TEMPLATE = f"""<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<title>EM2026 真实赞助商全图鉴 ({total_cnt} 家商业 + {charity_cnt} 家公益)</title>
<style>
  :root {{
    --bg: #0c1220;
    --bg2: #121b2e;
    --card: #17223a;
    --card-hover: #1e2d4d;
    --border: #253455;
    --text: #e8eef8;
    --muted: #8ea0c0;
    --tier-s: #f59e0b;
    --tier-a: #a855f7;
    --tier-b: #3b82f6;
    --tier-c: #10b981;
    --tier-d: #64748b;
  }}
  * {{ box-sizing: border-box; }}
  body {{
    margin: 0;
    background: var(--bg);
    color: var(--text);
    font-family: "Segoe UI", "PingFang SC", "Microsoft YaHei", system-ui, sans-serif;
    line-height: 1.5;
  }}
  header {{
    position: sticky;
    top: 0;
    z-index: 30;
    background: rgba(12, 18, 32, 0.92);
    backdrop-filter: blur(12px);
    border-bottom: 1px solid var(--border);
    padding: 16px 24px;
  }}
  .header-inner {{
    max-width: 1560px;
    margin: 0 auto;
    display: flex;
    flex-direction: column;
    gap: 12px;
  }}
  .title-row {{
    display: flex;
    flex-wrap: wrap;
    align-items: baseline;
    justify-content: space-between;
    gap: 10px;
  }}
  h1 {{
    margin: 0;
    font-size: 22px;
    font-weight: 700;
    letter-spacing: 0.3px;
  }}
  .stats {{
    color: var(--muted);
    font-size: 13px;
  }}
  .controls {{
    display: flex;
    flex-wrap: wrap;
    gap: 10px;
    align-items: center;
  }}
  .search-box {{
    flex: 1 1 240px;
    max-width: 340px;
    background: var(--bg2);
    border: 1px solid var(--border);
    color: var(--text);
    border-radius: 8px;
    padding: 8px 12px;
    font-size: 14px;
    outline: none;
  }}
  .search-box:focus {{ border-color: #60a5fa; }}
  .pill-group {{
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }}
  .pill {{
    background: var(--bg2);
    border: 1px solid var(--border);
    color: var(--muted);
    border-radius: 7px;
    padding: 6px 11px;
    font-size: 13px;
    cursor: pointer;
    transition: all 0.15s ease;
    user-select: none;
  }}
  .pill:hover {{ border-color: #4b6594; color: var(--text); }}
  .pill.active {{
    background: #2563eb;
    border-color: #3b82f6;
    color: #fff;
    font-weight: 600;
  }}
  .pill.tier-S.active {{ background: var(--tier-s); border-color: var(--tier-s); color: #111; }}
  .pill.tier-A.active {{ background: var(--tier-a); border-color: var(--tier-a); color: #fff; }}
  .pill.tier-B.active {{ background: var(--tier-b); border-color: var(--tier-b); color: #fff; }}
  .pill.tier-C.active {{ background: var(--tier-c); border-color: var(--tier-c); color: #052e16; }}
  .pill.tier-D.active {{ background: var(--tier-d); border-color: var(--tier-d); color: #fff; }}
  select.cat-select {{
    background: var(--bg2);
    border: 1px solid var(--border);
    color: var(--text);
    border-radius: 8px;
    padding: 7px 12px;
    font-size: 13px;
    outline: none;
    cursor: pointer;
  }}
  main {{
    max-width: 1560px;
    margin: 20px auto 40px;
    padding: 0 24px;
  }}
  .grid {{
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(156px, 1fr));
    gap: 12px;
  }}
  .card {{
    position: relative;
    background: var(--card);
    border: 1px solid var(--border);
    border-radius: 12px;
    padding: 14px 10px 10px;
    display: flex;
    flex-direction: column;
    align-items: center;
    cursor: pointer;
    transition: transform 0.14s ease, border-color 0.14s ease, background 0.14s ease;
  }}
  .card:hover {{
    transform: translateY(-2px);
    border-color: #4f74b8;
    background: var(--card-hover);
  }}
  .badge-tier {{
    position: absolute;
    top: 8px;
    left: 8px;
    width: 22px;
    height: 22px;
    border-radius: 6px;
    font-size: 12px;
    font-weight: 800;
    display: flex;
    align-items: center;
    justify-content: center;
  }}
  .t-S {{ background: var(--tier-s); color: #111; }}
  .t-A {{ background: var(--tier-a); color: #fff; }}
  .t-B {{ background: var(--tier-b); color: #fff; }}
  .t-C {{ background: var(--tier-c); color: #052e16; }}
  .t-D {{ background: var(--tier-d); color: #fff; }}
  .badge-src {{
    position: absolute;
    top: 8px;
    right: 8px;
    font-size: 10px;
    padding: 2px 6px;
    border-radius: 5px;
    font-weight: 600;
  }}
  .src-mod {{ background: rgba(56, 189, 248, 0.18); color: #7dd3fc; border: 1px solid rgba(56, 189, 248, 0.35); }}
  .src-vanilla {{ background: rgba(148, 163, 184, 0.14); color: #94a3b8; border: 1px solid rgba(148, 163, 184, 0.25); }}
  .logo-wrap {{
    width: 108px;
    height: 76px;
    margin: 18px 0 10px;
    display: flex;
    align-items: center;
    justify-content: center;
  }}
  .logo-wrap img {{
    max-width: 100%;
    max-height: 100%;
    object-fit: contain;
    filter: drop-shadow(0 2px 6px rgba(0, 0, 0, 0.35));
  }}
  .card-name {{
    font-size: 13px;
    font-weight: 600;
    text-align: center;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
    width: 100%;
  }}
  .card-meta {{
    font-size: 11px;
    color: var(--muted);
    margin-top: 2px;
    text-align: center;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
    width: 100%;
  }}
  /* Modal */
  .modal-backdrop {{
    position: fixed;
    inset: 0;
    background: rgba(5, 9, 18, 0.78);
    backdrop-filter: blur(6px);
    display: none;
    align-items: center;
    justify-content: center;
    z-index: 100;
    padding: 20px;
  }}
  .modal-backdrop.open {{ display: flex; }}
  .modal {{
    background: #141e33;
    border: 1px solid #30456f;
    border-radius: 16px;
    max-width: 560px;
    width: 100%;
    padding: 24px;
    position: relative;
    box-shadow: 0 24px 60px rgba(0, 0, 0, 0.6);
  }}
  .modal-close {{
    position: absolute;
    top: 14px;
    right: 16px;
    background: transparent;
    border: none;
    color: var(--muted);
    font-size: 24px;
    cursor: pointer;
    line-height: 1;
  }}
  .modal-close:hover {{ color: #fff; }}
  .modal-top {{
    display: flex;
    gap: 18px;
    align-items: center;
    margin-bottom: 18px;
  }}
  .modal-logo {{
    width: 112px;
    height: 112px;
    flex-shrink: 0;
    background: #0d1424;
    border: 1px solid var(--border);
    border-radius: 14px;
    display: flex;
    align-items: center;
    justify-content: center;
    padding: 12px;
  }}
  .modal-logo img {{ max-width: 100%; max-height: 100%; object-fit: contain; }}
  .modal-title {{ margin: 0 0 6px; font-size: 22px; }}
  .modal-tags {{ display: flex; flex-wrap: wrap; gap: 6px; }}
  .tag {{
    font-size: 12px;
    padding: 3px 8px;
    border-radius: 6px;
    background: #1e2c4a;
    color: #cbd5e1;
    border: 1px solid #30456f;
  }}
  .modal-section {{
    margin-top: 14px;
    padding-top: 12px;
    border-top: 1px solid #223152;
  }}
  .modal-label {{
    font-size: 12px;
    color: #7dd3fc;
    font-weight: 700;
    margin-bottom: 4px;
    letter-spacing: 0.5px;
  }}
  .modal-text {{
    margin: 0;
    font-size: 14px;
    color: #dce5f5;
  }}
  /* Footer Rating Logic & Disclaimer */
  footer {{
    max-width: 1560px;
    margin: 48px auto 60px;
    padding: 0 24px;
  }}
  .doc-panel {{
    background: var(--bg2);
    border: 1px solid var(--border);
    border-radius: 14px;
    padding: 24px 28px;
  }}
  .doc-panel h2 {{
    margin: 0 0 12px;
    font-size: 18px;
    color: #f8fafc;
  }}
  .doc-panel h3 {{
    margin: 18px 0 8px;
    font-size: 15px;
    color: #93c5fd;
  }}
  .rubric-grid {{
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
    gap: 10px;
    margin-top: 10px;
  }}
  .rubric-card {{
    background: var(--card);
    border: 1px solid var(--border);
    border-radius: 10px;
    padding: 12px 14px;
    font-size: 13px;
  }}
  .roast-box {{
    margin-top: 14px;
    padding: 16px 18px;
    background: rgba(168, 85, 247, 0.08);
    border: 1px solid rgba(168, 85, 247, 0.32);
    border-radius: 10px;
    font-size: 13px;
    color: #e2e8f0;
    line-height: 1.7;
  }}
  .roast-box ul {{
    margin: 8px 0 0;
    padding-left: 18px;
  }}
  .roast-box li {{
    margin-bottom: 6px;
  }}
  .disclaimer {{
    margin-top: 18px;
    padding: 14px 16px;
    background: rgba(245, 158, 11, 0.08);
    border: 1px solid rgba(245, 158, 11, 0.3);
    border-radius: 10px;
    font-size: 13px;
    color: #fde68a;
  }}
</style>
</head>
<body>
<header>
  <div class="header-inner">
    <div class="title-row">
      <h1>EM2026 真实赞助商全图鉴（{total_cnt} 家商业 + {charity_cnt} 家公益）</h1>
      <div class="stats" id="statsLine">商业赞助 {total_cnt} 家（原版 {v_cnt} · Mod {m_cnt} · S:{tc['S']}/A:{tc['A']}/B:{tc['B']}/C:{tc['C']}/D:{tc['D']}）· 公益伙伴 {charity_cnt} 家（单独计数）</div>
    </div>
    <div class="controls">
      <input type="text" class="search-box" id="searchInput" placeholder="搜索品牌名、原版假名、行业、国家或简介..." />
      <div class="pill-group" id="srcFilter">
        <button class="pill active" data-src="all">全部 ({total_cnt}+{charity_cnt})</button>
        <button class="pill" data-src="mod">Mod 商业 ({m_cnt})</button>
        <button class="pill" data-src="vanilla">原版 ({v_cnt})</button>
        <button class="pill" data-src="charity" style="border-color:#e11d48;color:#fda4af;">公益伙伴 ({charity_cnt})</button>
      </div>
      <div class="pill-group" id="tierFilter">
        <button class="pill active" data-tier="all">全级别</button>
        <button class="pill tier-S" data-tier="S">S</button>
        <button class="pill tier-A" data-tier="A">A</button>
        <button class="pill tier-B" data-tier="B">B</button>
        <button class="pill tier-C" data-tier="C">C</button>
        <button class="pill tier-D" data-tier="D">D</button>
      </div>
      <select class="cat-select" id="catSelect"><option value="all">全部分类</option></select>
    </div>
  </div>
</header>

<main>
  <div class="grid" id="grid"></div>
</main>

<footer>
  <div class="doc-panel">
    <h2>评级逻辑说明与来源声明</h2>
    <h3>一、Mod 新增品牌自主评级逻辑（S / A / B / C / D）</h3>
    <div class="rubric-grid">
      <div class="rubric-card"><strong style="color:#f59e0b">S 级（全球超级巨头 / 行业绝对霸主）</strong><br>跨国万亿/千亿级企业、全球国民级品牌、国家主权级运营商或大型顶级赛事主赞助商（如麦当劳、沙特阿美、小米、支付宝、AT&amp;T、沃达丰、中国邮政、USPS、GoDaddy、Bitdefender、ESET 等）。</div>
      <div class="rubric-card"><strong style="color:#c084fc">A 级（全球一线头部 / 区域绝对龙头）</strong><br>国际一线品牌、细分领域公认前排或大型区域龙头（如华为、ChatGPT、Claude、DeepSeek、哔哩哔哩、FACEIT、完美/5E、OKX、肯德基、汉堡王、诺顿、迈克菲、Hostinger、Namecheap、OVHcloud、英国皇家邮政等）。</div>
      <div class="rubric-card"><strong style="color:#60a5fa">B 级（知名垂直品牌 / 细分领域强手）</strong><br>在全球或重要区域拥有高口碑的垂直品牌、独角兽或中坚力量（如 Mistral AI、Kimi、智谱、Gate.io、Bitget、Proton、Spaceship、Porkbun、Vultr、DreamHost、VAXEE、Pulsar、Airalo、火绒安全、斗鱼等）。</div>
      <div class="rubric-card"><strong style="color:#34d399">C 级（垂类口碑品牌 / 区域与进阶玩家）</strong><br>受众集中于特定圈层、国家或细分品类的优质品牌与主流虚拟运营商（如 Saily、Eskimo、KOOK、HTX、Artisan、Lamzu、giffgaff、Lebara、Lyca Mobile、Dynadot、NameSilo、netcup、Gabia 等）。</div>
      <div class="rubric-card"><strong style="color:#94a3b8">D 级（小众新锐 / 本土与轻量化服务商）</strong><br>体量较小、高度本土化或垂直细分的新兴服务商（如 Jimmy AI、Nova AI、DPT、YPT、MPChat、eSTK.me、HostNowNow、TFHost 以及各类英国轻量化 MVNO）。</div>
    </div>

    <h3>二、原版分级奇观大赏（建议没收策划的骰子）</h3>
    <div class="roast-box">
      在全量翻完游戏本体自带的 400 家赞助商评级后，我们由衷怀疑原版数值策划是攥着一把 D20 骰子闭眼抓阄分级的——原版 S / A / B / C / D 五档居然工工整整凑成了 <strong>79 / 80 / 82 / 81 / 78</strong>，堪称工业化平均主义的典范。其中诞生了诸多令人拍案叫绝的平行宇宙名场面：
      <ul>
        <li><strong>在《电竞经理》里，电竞圈被集体流放</strong>：做《英雄联盟》和《无畏契约》的拳头游戏（Riot Games）只配拿 A 级，被玩具厂孩之宝（Hasbro，原版 S）和企业聊天软件 Slack（原版 S）按在地上摩擦；职业哥人手一把的磁轴鼻祖 Wooting、主播标配采集卡 Elgato、机械轴体祖师爷 Cherry，以及常年给 Major 撒钱的头号金主 GG.BET，原版大手一挥全发配到 D 级搬砖。</li>
        <li><strong>倒反天罡的亲子与同行排序</strong>：全球最大上市博彩集团 Flutter Entertainment（原版 B）居然比自己亲儿子 FanDuel（原版 A）矮一头；希尔顿和订房中介 Booking.com 高居 S 级喝香槟，全球酒店规模第一的万豪（原版 B）却只能和廉航 Ryanair 挤一桌；英伟达在 S 级，苏妈的 AMD 却被发配去 A 级陪游戏本子线坐一桌；微软和旗下招聘站 LinkedIn、华纳和旗下流媒体 Max 各自占着两个 S 级坑位，Discord 甚至连它的会员订阅包 Discord Nitro 都单独混了个 A 级。</li>
        <li><strong>穿越回上个世纪的商业认知</strong>：日薄西山的老牌复印机厂施乐（Xerox），不仅被原版硬塞进“媒体社交”分类，还高居 A 级俯视众生；一只天天催人背单词的绿色猫头鹰（Duolingo）同样稳坐 A 级，把全球海运霸主马士基（原版 B）、亚洲物流龙头顺丰（原版 B）、方便面发明者日清（原版 D）、花 6 亿美元冠名超级碗球场的 SoFi（原版 D），以及佳明、卡西欧、三丽鸥、东映动画（原版 C）统统踩在脚下。顺带一提，原版顺手还把英伟达划给了立陶宛、把腾讯划给了伊拉克、把 Stake 划给了朝鲜——看得出策划不仅没收了商业常识，连世界地图也一并烧了（好在本 Mod 现已把这 400 家的归属国全部改回了真实总部所在国）。</li>
      </ul>
    </div>

    <h3>三、评级复核与微调说明</h3>
    <p style="font-size:13px;color:#cbd5e1;margin:4px 0;">
      • <strong>原版离谱分级矫正（共 {adj_cnt} 项：上调 {adj_up_cnt} 项 / 下调 {adj_down_cnt} 项）</strong>：为防止上述原版平行宇宙分级破坏沉浸感，本 Mod 对原版 400 家中体量与现实严重倒挂的品牌进行了双向校准——既有把 AMD、Riot Games、Maersk、Marriott、Dell、Lenovo、Qualcomm、Emirates、Qatar Airways、IKEA、Nissin、GG.BET、1xBet、Betway、Wooting、Elgato、Garmin、Casio、Sanrio、Toei Animation 等“被按在地下摩擦的巨头与电竞顶流”请回合理档位，也将 Slack、Hasbro、Xerox、Duolingo、Airbnb、Booking.com、Discord Nitro、Venmo、Cash App 等“德不配位的虚高项”温和降温，兼顾现实体量与游戏经济曲线平衡。<br>
      • <strong>去重与母公司规则</strong>：拆分原版自带的双 Discord 假名（Diskord → Discord，Dizcord → Discord Nitro）以及双 Razer 假名（Razer / Razer Blade）；移除母集团 <strong>Deutsche Post</strong>（保留其对外主赞助品牌、原版 S 级的 <strong>DHL</strong>），遵循“母集团幕后、面向消费者/赛事的品牌台前”原则。
    </p>

    <div class="disclaimer">
      <strong>重要声明（评级归属）：</strong>本图鉴收录的全部 {total_cnt} 家赞助商中，有 <strong>{v_cnt} 家（标注“原版”徽章）的基础评级来源于《Esports Manager 2026》游戏本体数据库</strong>（Mod 对其谐音假名与假标做了真实还原，并对其中 {adj_cnt} 家分级过于离谱的品牌做了双向平衡校准，其余 {v_cnt - adj_cnt} 家直接沿用游戏本体原始评级）。标注 <strong>“Mod 新增”</strong> 的 {m_cnt} 家赞助商采用本页所述的自主评级体系。
    </div>
  </div>
</footer>
<div hidden>{escape(LOADING_CREDITS)}</div>

<div class="modal-backdrop" id="modalBackdrop">
  <div class="modal" role="dialog" aria-modal="true">
    <button class="modal-close" id="modalClose">&times;</button>
    <div class="modal-top">
      <div class="modal-logo"><img id="mImg" src="" alt="" /></div>
      <div>
        <h2 class="modal-title" id="mName"></h2>
        <div class="modal-tags" id="mTags"></div>
      </div>
    </div>
    <div class="modal-section">
      <div class="modal-label">主营业务</div>
      <p class="modal-text" id="mBrief"></p>
    </div>
    <div class="modal-section">
      <div class="modal-label">品牌介绍</div>
      <p class="modal-text" id="mDesc"></p>
    </div>
    <div class="modal-section">
      <div class="modal-label">官方网站</div>
      <p class="modal-text"><a id="mUrl" href="#" target="_blank" rel="noopener noreferrer" style="color:#60a5fa;text-decoration:none;word-break:break-all;"></a></p>
    </div>
    <div class="modal-section" id="mExtraSec" style="display:none;">
      <div class="modal-label">来源与备注</div>
      <p class="modal-text" id="mExtra"></p>
    </div>
  </div>
</div>

<script>
const SPONSORS = {data_json};
const CATEGORIES = {cats_json};

let state = {{ q: "", src: "all", tier: "all", cat: "all" }};
const grid = document.getElementById("grid");
const catSelect = document.getElementById("catSelect");
const statsLine = document.getElementById("statsLine");

CATEGORIES.forEach(c => {{
  const opt = document.createElement("option");
  opt.value = c;
  opt.textContent = c;
  catSelect.appendChild(opt);
}});

function render() {{
  const q = state.q.trim().toLowerCase();
  const list = SPONSORS.filter(s => {{
    if (state.src !== "all" && s.src !== state.src) return false;
    if (state.tier !== "all" && s.tier !== state.tier) return false;
    if (state.cat !== "all" && s.cat !== state.cat) return false;
    if (q) {{
      const hay = (s.name + " " + s.parody + " " + s.cat + " " + s.country + " " + s.desc).toLowerCase();
      if (!hay.includes(q)) return false;
    }}
    return true;
  }});

  const commShown = list.filter(x => x.src !== "charity").length;
  const charShown = list.filter(x => x.src === "charity").length;
  statsLine.textContent = `当前显示 商业 ${{commShown}} / {total_cnt} 家 · 公益 ${{charShown}} / {charity_cnt} 家（原版 {v_cnt} · Mod商业 {m_cnt} · 公益单独计数）`;
  const frag = document.createDocumentFragment();
  for (const s of list) {{
    const card = document.createElement("div");
    card.className = "card";
    const srcBadge = s.src === 'charity'
      ? `<span class="badge-src" style="background:rgba(225,29,72,0.22);color:#fda4af;border:1px solid rgba(244,63,94,0.45);">公益</span>`
      : `<span class="badge-src ${{s.src === 'mod' ? 'src-mod' : 'src-vanilla'}}">${{s.src === 'mod' ? 'Mod' : '原版'}}</span>`;
    card.innerHTML = `
      <span class="badge-tier t-${{s.tier}}">${{s.tier}}</span>
      ${{srcBadge}}
      <div class="logo-wrap"><img loading="lazy" src="${{s.img}}" alt="${{s.name}}" /></div>
      <div class="card-name" title="${{s.name}}">${{s.name}}</div>
      <div class="card-meta">[${{s.tier}}] ${{s.cat}}</div>
    `;
    card.addEventListener("click", () => openModal(s));
    frag.appendChild(card);
  }}
  grid.innerHTML = "";
  grid.appendChild(frag);
}}

const backdrop = document.getElementById("modalBackdrop");
function openModal(s) {{
  document.getElementById("mImg").src = s.img;
  document.getElementById("mName").textContent = s.name;
  const srcLabel = s.src === 'charity'
    ? '独立公益伙伴（不计入 700 商业赞助 · 月赞助 $50–$200）'
    : (s.src === 'mod' ? 'Mod 新增商业品牌' : '游戏原版（已真名化）');
  const tags = [
    `<span class="tag t-${{s.tier}}" style="font-weight:700;border:none;">${{s.tier}} 级</span>`,
    `<span class="tag">${{s.cat}}</span>`,
    s.country ? `<span class="tag">${{s.country}}</span>` : "",
    `<span class="tag">${{srcLabel}}</span>`,
  ].filter(Boolean).join("");
  document.getElementById("mTags").innerHTML = tags;
  document.getElementById("mBrief").textContent = s.brief;
  document.getElementById("mDesc").textContent = s.desc || "暂无详细介绍。";
  const urlEl = document.getElementById("mUrl");
  if (s.url && /^https?:\\/\\//i.test(s.url)) {{
    urlEl.href = s.url;
    urlEl.style.pointerEvents = "auto";
    urlEl.style.color = "#60a5fa";
    urlEl.textContent = s.url.replace(/^https?:\\/\\//, "").replace(/\\/$/, "") + " ↗";
  }} else {{
    urlEl.removeAttribute("href");
    urlEl.style.pointerEvents = "none";
    urlEl.style.color = "#94a3b8";
    urlEl.textContent = s.url || "暂无";
  }}

  const extraSec = document.getElementById("mExtraSec");
  const extraParts = [];
  if (s.src === "vanilla") {{
    if (s.parody) extraParts.push(`游戏原版假名：${{s.parody}}`);
    if (s.tierAdjusted) extraParts.push(`原版分级矫正：原版 ${{s.origTier}} 级 → 现 ${{s.tier}} 级`);
    else extraParts.push(`评级来源：直接沿用游戏本体原始评级（${{s.origTier}} 级）`);
  }} else {{
    extraParts.push("评级来源：Mod 自主评级体系（见页面底部说明）");
    if (s.atlasNote) extraParts.push(s.atlasNote);
  }}
  document.getElementById("mExtra").textContent = extraParts.join(" ｜ ");
  extraSec.style.display = "block";
  backdrop.classList.add("open");
}}

document.getElementById("modalClose").onclick = () => backdrop.classList.remove("open");
backdrop.onclick = (e) => {{ if (e.target === backdrop) backdrop.classList.remove("open"); }};
document.addEventListener("keydown", (e) => {{ if (e.key === "Escape") backdrop.classList.remove("open"); }});

document.getElementById("searchInput").addEventListener("input", (e) => {{ state.q = e.target.value; render(); }});
document.querySelectorAll("#srcFilter .pill").forEach(btn => {{
  btn.onclick = () => {{
    document.querySelectorAll("#srcFilter .pill").forEach(b => b.classList.remove("active"));
    btn.classList.add("active");
    state.src = btn.dataset.src;
    render();
  }};
}});
document.querySelectorAll("#tierFilter .pill").forEach(btn => {{
  btn.onclick = () => {{
    document.querySelectorAll("#tierFilter .pill").forEach(b => b.classList.remove("active"));
    btn.classList.add("active");
    state.tier = btn.dataset.tier;
    render();
  }};
}});
catSelect.addEventListener("change", (e) => {{ state.cat = e.target.value; render(); }});

render();
</script>
</body>
</html>
"""

HTML_OUT.write_text(HTML_TEMPLATE, encoding="utf-8")
print(f"Generated standalone HTML Atlas: {HTML_OUT} ({HTML_OUT.stat().st_size / 1024 / 1024:.2f} MB)")
print(f"Total={total_cnt} (Vanilla={v_cnt}, Mod={m_cnt}), Missing imgs={sum(1 for x in items if not x['img'])}")
