import io, json, os, re, subprocess, urllib.parse, sys
from pathlib import Path
from PIL import Image, ImageDraw
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite, try_wiki

ROOT = Path(r".")
CS_PATH = ROOT / "config" / "custom_sponsors.json"
OUT_DIR = ROOT / "assets" / "sponsors_png"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(EDGE):
    EDGE = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"

NEW_4 = [
    {
        "Id": "custom_sponsor_zhuanzhuan",
        "Name": "转转",
        "Nick": "Zhuanzhuan",
        "Country": "China",
        "Tier": "A",
        "Type": "Lifestyle",
        "DescriptionZh": "国内头部的二手数码与闲置交易平台，以官方验机质检和线下循环门店在年轻数码玩家群体中知名度极高。",
        "DescriptionEn": "Leading Chinese pre-owned electronics and recommerce platform known for certified device inspection.",
        "wiki": [],
        "url": "https://www.zhuanzhuan.com/",
        "domain": "zhuanzhuan.com",
    },
    {
        "Id": "custom_sponsor_meizu",
        "Name": "魅族",
        "Nick": "Meizu",
        "Country": "China",
        "Tier": "B",
        "Type": "Hardware",
        "DescriptionZh": "发迹于珠海的中国老牌消费电子品牌，以精致工业设计、Flyme 系统和智能座舱生态在数码爱好者圈层拥有深厚口碑。",
        "DescriptionEn": "Veteran Chinese consumer electronics brand renowned for refined industrial design, Flyme OS, and smart mobility.",
        "wiki": ["Meizu logo", "Meizu"],
        "url": "https://www.meizu.com/",
        "domain": "meizu.com",
    },
    {
        "Id": "custom_sponsor_lining",
        "Name": "李宁",
        "Nick": "Li-Ning",
        "Country": "China",
        "Tier": "A",
        "Type": "Apparel",
        "DescriptionZh": "中国标志性运动服饰与鞋履品牌，深耕专业体育装备与国潮设计，并长期布局顶级电竞俱乐部与赛事赞助。",
        "DescriptionEn": "Iconic Chinese sportswear and footwear brand with deep roots in professional sports and top-tier esports sponsorships.",
        "wiki": ["Li-Ning logo"],
        "url": "https://www.lining.com/",
        "domain": "lining.com",
    },
    {
        "Id": "custom_sponsor_jiaoyimao",
        "Name": "交易猫",
        "Nick": "Jiaoyimao",
        "Country": "China",
        "Tier": "C",
        "Type": "Culture",
        "DescriptionZh": "国内知名的游戏账号、道具与代练担保交易平台，覆盖多款主流手游与端游的垂直交易场景。",
        "DescriptionEn": "Well-known Chinese escrow marketplace for gaming accounts, in-game items, and digital gaming services.",
        "wiki": [],
        "url": "https://www.jiaoyimao.com/",
        "domain": "jiaoyimao.com",
    },
]

cs = json.loads(CS_PATH.read_text(encoding="utf-8"))
# Remove 1 minor backfill (VIPRE) so Mod = exact 200, Total = exact 600!
cs = [x for x in cs if x.get("Id") != "custom_sponsor_vipre"]
vipre_p = OUT_DIR / "custom_sponsor_vipre.png"
if vipre_p.exists():
    vipre_p.unlink()

by_id = {x["Id"]: x for x in cs}
for item in NEW_4:
    rec = {k: v for k, v in item.items() if k not in ("wiki", "url", "domain")}
    if rec["Id"] in by_id:
        by_id[rec["Id"]].update(rec)
    else:
        cs.append(rec)
        by_id[rec["Id"]] = rec

CS_PATH.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Updated custom_sponsors.json: total custom={len(cs)} (with 400 vanilla = {len(cs)+400})")


def grab_site(url: str, out_png: Path) -> str | None:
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
        if "logo" in tag.lower():
            sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
            if sm and not sm.group(1).startswith("data:"):
                u = urllib.parse.urljoin(url, sm.group(1).strip())
                fb, ct = fetch_polite(u, timeout=10, retries=0)
                if not fb or len(fb) < 200:
                    continue
                if fb.lstrip().startswith(b"<svg") or u.lower().split("?")[0].endswith(".svg"):
                    if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_png):
                        return f"site-svg:{u[:60]}"
                else:
                    try:
                        im = Image.open(io.BytesIO(fb))
                        if im.size[0] >= 48 and finalize_rgba(im, out_png):
                            return f"site-img:{u[:60]}"
                    except Exception:
                        pass
    return None


EXACT_WIKI = {
    "custom_sponsor_meizu": [
        "https://commons.wikimedia.org/wiki/Special:FilePath/Meizu_logo.svg",
        "https://zh.wikipedia.org/wiki/Special:FilePath/Meizu_logo.svg",
    ],
    "custom_sponsor_lining": [
        "https://commons.wikimedia.org/wiki/Special:FilePath/Li-Ning_logo.svg",
        "https://commons.wikimedia.org/wiki/Special:FilePath/Li_Ning_Logo.svg",
    ],
}

sheet = Image.new("RGB", (4 * 200, 220), (20, 26, 40))
draw = ImageDraw.Draw(sheet)
for i, item in enumerate(NEW_4):
    sid = item["Id"]
    out_p = OUT_DIR / f"{sid}.png"
    res = None
    for wu in EXACT_WIKI.get(sid, []):
        b, _ = fetch_polite(wu, timeout=12, retries=1)
        if b and b"<svg" in b and render_svg_resvg(b.decode("utf-8", errors="ignore"), out_p):
            res = f"exact-wiki:{wu.split('/')[-1]}"
            break
    if not res:
        for wq in item["wiki"]:
            r = try_wiki(wq, out_p)
            if r:
                res = r
                break
    if not res:
        res = grab_site(item["url"], out_p)
    if not res:
        fb, _ = fetch_polite(f"https://www.google.com/s2/favicons?domain={item['domain']}&sz=256", timeout=10, retries=0)
        if fb:
            try:
                if finalize_rgba(Image.open(io.BytesIO(fb)), out_p):
                    res = f"gfavicon:{item['domain']}"
            except Exception:
                pass
    print(f"  {item['Name']:6s} ({item['Tier']}) => {res or 'FAILED'}")
    x0 = i * 200
    draw.rectangle([x0 + 4, 4, x0 + 196, 216], outline=(55, 68, 92), width=1)
    if out_p.exists():
        im = Image.open(out_p).convert("RGBA").resize((140, 140), Image.Resampling.LANCZOS)
        sheet.paste(im, (x0 + 30, 18), im)
    draw.text((x0 + 14, 186), f"{item['Nick']} [{item['Tier']}]", fill=(230, 238, 250))

prev = ROOT / "assets" / "batch8_final600_preview.png"
sheet.save(prev, "PNG")
print("Saved preview:", prev)
