import io, json, os, re, subprocess, urllib.parse, sys
from pathlib import Path
from PIL import Image, ImageDraw
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite

ROOT = Path(r".")
CS_PATH = ROOT / "config" / "custom_sponsors.json"
OUT_DIR = ROOT / "assets" / "sponsors_png"
URLS_EXTRA = ROOT / "tools" / "extra_urls_batch9.json"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(EDGE):
    EDGE = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"

# 1. Remove Patriot (bad wiki match) and add KANOE, PELADN, JIESHUO (D-tier GPUs!)
GPU_TRIO = [
    {
        "Id": "custom_sponsor_kanoe",
        "Name": "卡诺基",
        "Nick": "KANOE",
        "Country": "China",
        "Tier": "D",
        "Type": "Hardware",
        "DescriptionZh": "矿潮退去后在电商平台极具代表性的低价显卡品牌，以极具争议的翻新芯片与超低价位在装机圈话题不断。友情提醒：价格看着确实香，图吧老哥买来折腾图一乐可以，主力机入手前务必掂量好售后与寿命。",
        "DescriptionEn": "Budget Chinese GPU brand infamous after the crypto mining crash for ultra-low pricing.",
        "url": "https://www.kanoe.cn/",
        "domain": "kanoe.cn",
    },
    {
        "Id": "custom_sponsor_peladn",
        "Name": "磐镭",
        "Nick": "PELADN",
        "Country": "China",
        "Tier": "D",
        "Type": "Hardware",
        "DescriptionZh": "产品线覆盖显卡与迷你主机的国产低价硬件品牌，矿潮期间靠大批量出货 1050 / 1050Ti 等入门卡迅速起量。友情提醒：迷你主机和入门卡主打便宜大碗，但高端卡选购时建议多看实测与质保口碑。",
        "DescriptionEn": "Chinese budget GPU and mini-PC brand that grew rapidly selling entry-level graphics cards.",
        "url": "https://www.peladn.com/",
        "domain": "peladn.com",
    },
    {
        "Id": "custom_sponsor_jieshuo",
        "Name": "捷硕",
        "Nick": "JIESHUO",
        "Country": "China",
        "Tier": "D",
        "Type": "Hardware",
        "DescriptionZh": "以廉价旧架构显卡出货闻名的跨境与电商渠道硬件品牌，在海外速卖通与国内低价卡市场频频现身。友情提醒：卡是真便宜，但老旧翻新核心隐患不少，游戏里当个起步赞助挺乐，现实里装机慎冲。",
        "DescriptionEn": "Budget hardware brand widely known on e-commerce platforms for inexpensive older-generation GPUs.",
        "url": "https://www.jieshuo.com/",
        "domain": "jieshuo.com",
    },
]

cs = json.loads(CS_PATH.read_text(encoding="utf-8"))
cs = [x for x in cs if x.get("Id") != "custom_sponsor_patriot"]
pat_p = OUT_DIR / "custom_sponsor_patriot.png"
if pat_p.exists():
    pat_p.unlink()

by_id = {x["Id"]: x for x in cs}
for item in GPU_TRIO:
    rec = {k: v for k, v in item.items() if k not in ("url", "domain")}
    if rec["Id"] in by_id:
        by_id[rec["Id"]].update(rec)
    else:
        cs.append(rec)
        by_id[rec["Id"]] = rec

CS_PATH.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")
extra_urls = json.loads(URLS_EXTRA.read_text(encoding="utf-8")) if URLS_EXTRA.exists() else {}
for item in GPU_TRIO:
    extra_urls[item["Name"].lower()] = item["url"]
URLS_EXTRA.write_text(json.dumps(extra_urls, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Updated custom_sponsors.json: total custom={len(cs)} (total with 400 vanilla = {len(cs)+400})")


def grab_dom_logo(url: str, out_p: Path, kw: str = "") -> str | None:
    try:
        dom = subprocess.check_output(
            [EDGE, "--headless=new", "--disable-gpu", "--dump-dom", url],
            stderr=subprocess.DEVNULL,
            timeout=16,
        ).decode("utf-8", errors="ignore")
    except Exception:
        return None
    chunk = dom[:55000]
    for m in re.finditer(r'<img\b[^>]*>', chunk, re.I):
        tag = m.group(0)
        if "logo" in tag.lower() or (kw and kw in tag.lower()):
            sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
            if sm and not sm.group(1).startswith("data:"):
                u = urllib.parse.urljoin(url, sm.group(1).strip())
                fb, ct = fetch_polite(u, timeout=10, retries=0)
                if not fb or len(fb) < 200:
                    continue
                if fb.lstrip().startswith(b"<svg") or u.lower().split("?")[0].endswith(".svg"):
                    if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_p):
                        return f"dom-svg:{u[:60]}"
                else:
                    try:
                        im = Image.open(io.BytesIO(fb))
                        if im.size[0] >= 48 and finalize_rgba(im, out_p):
                            return f"dom-img:{u[:60]}"
                    except Exception:
                        pass
    return None


def make_clean_wordmark(text: str, accent: str, out_p: Path):
    """Crisp typographic brand wordmark for ultra-niche CN GPU brands with no public SVG/site."""
    svg = f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 180">
      <rect x="16" y="34" width="14" height="112" rx="4" fill="{accent}"/>
      <text x="50" y="114" font-family="Segoe UI, Arial Black, Microsoft YaHei, sans-serif" font-weight="900" font-size="82" fill="#F2F5FA" letter-spacing="3">{text}</text>
    </svg>'''
    render_svg_resvg(svg, out_p)


# 2. Fix the 4 bad/missing hardware logos from batch9
FIXES = [
    ("custom_sponsor_gainward", "Gainward", "https://www.gainward.com/main/index.php?lang=en", "gainward", "#E61E2A"),
    ("custom_sponsor_biostar", "BIOSTAR", "https://www.biostar.com.tw/app/en/", "biostar", "#E67E22"),
    ("custom_sponsor_silverstone", "SilverStone", "https://www.silverstonetek.com/en/", "silverstone", "#38BDF8"),
    ("custom_sponsor_arctic", "ARCTIC", "https://www.arctic.de/en/", "arctic", "#0088CE"),
]
for sid, name, url, kw, accent in FIXES:
    out_p = OUT_DIR / f"{sid}.png"
    res = grab_dom_logo(url, out_p, kw)
    if not res:
        # Try Wikimedia exact filenames
        for fn in [f"{name}_logo.svg", f"{name}_Technology_logo.svg", f"{name}_GmbH_logo.svg"]:
            b, _ = fetch_polite(f"https://commons.wikimedia.org/wiki/Special:FilePath/{urllib.parse.quote(fn)}", timeout=10, retries=0)
            if b and b"<svg" in b and render_svg_resvg(b.decode("utf-8", errors="ignore"), out_p):
                res = f"wiki:{fn}"
                break
    if not res:
        make_clean_wordmark(name.upper(), accent, out_p)
        res = "wordmark"
    print(f"  FIX {name:12s} => {res}")

# 3. Brighten "be" in be quiet! so it reads clearly on dark UI
bq_p = OUT_DIR / "custom_sponsor_bequiet.png"
if bq_p.exists():
    im = Image.open(bq_p).convert("RGBA")
    px = im.load()
    for y in range(im.height):
        for x in range(im.width):
            r, g, b, a = px[x, y]
            if a > 10 and max(r, g, b) < 85 and (max(r, g, b) - min(r, g, b)) < 25:
                px[x, y] = (242, 245, 250, a)
    im.save(bq_p, "PNG")
    print("  FIX be quiet!    => brightened 'be'")

# 4. Fetch logos for KANOE, PELADN, JIESHUO
TRIO_LOGOS = [
    ("custom_sponsor_kanoe", "KANOE", "https://www.kanoe.cn/", "#3B82F6"),
    ("custom_sponsor_peladn", "PELADN", "https://www.peladn.com/", "#F97316"),
    ("custom_sponsor_jieshuo", "JIESHUO", "https://www.jieshuo.com/", "#EF4444"),
]
for sid, label, url, accent in TRIO_LOGOS:
    out_p = OUT_DIR / f"{sid}.png"
    res = grab_dom_logo(url, out_p, label.lower())
    if not res:
        make_clean_wordmark(label, accent, out_p)
        res = "wordmark"
    print(f"  NEW {label:12s} => {res}")
