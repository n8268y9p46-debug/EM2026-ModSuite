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
        "Id": "custom_sponsor_netease",
        "Name": "网易",
        "Nick": "NetEase",
        "Country": "China",
        "Tier": "A",
        "Type": "Culture",
        "DescriptionZh": "中国老牌互联网与游戏巨头，旗下拥有梦幻西游、永劫无间、蛋仔派对等国民级自研游戏，并运营云音乐、有道等多元业务。",
        "DescriptionEn": "Major Chinese internet and gaming giant behind Fantasy Westward Journey, Naraka: Bladepoint, Eggy Party, and NetEase Cloud Music.",
        "wiki": ["NetEase logo", "NetEase Games logo"],
        "url": "https://game.163.com/",
        "domain": "163.com",
    },
    {
        "Id": "custom_sponsor_migu",
        "Name": "咪咕互娱",
        "Nick": "Migu",
        "Country": "China",
        "Tier": "A",
        "Type": "Media",
        "DescriptionZh": "中国移动旗下数字内容与体育娱乐平台，手握英超、NBA、UFC、中超等海量顶级体育赛事版权与云游戏业务。",
        "DescriptionEn": "China Mobile's digital entertainment and sports media arm holding major rights across Premier League, NBA, UFC, and cloud gaming.",
        "wiki": ["Migu logo", "China Mobile Migu"],
        "url": "https://www.migu.cn/",
        "domain": "migu.cn",
    },
    {
        "Id": "custom_sponsor_nuverse",
        "Name": "朝夕光年",
        "Nick": "Nuverse",
        "Country": "China",
        "Tier": "B",
        "Type": "Culture",
        "DescriptionZh": "字节跳动旗下的游戏研发与发行品牌，曾推出《晶核》《星球：重启》《航海王热血航线》等作品，现聚焦精品化收缩运营。",
        "DescriptionEn": "ByteDance's game development and publishing brand behind Crystal of Atlan and Earth: Revival.",
        "wiki": ["Nuverse logo"],
        "url": "https://www.nvsgames.cn/",
        "domain": "nvsgames.cn",
    },
    {
        "Id": "custom_sponsor_lingxi",
        "Name": "灵犀互娱",
        "Nick": "Lingxi Games",
        "Country": "China",
        "Tier": "C",
        "Type": "Culture",
        "DescriptionZh": "主攻策略 SLG 与二次元赛道的中国游戏厂商，以长青爆款《三国志·战略版》和《代号鸢》闻名业内。",
        "DescriptionEn": "Chinese game publisher focused on strategy SLG and mobile titles, best known for Three Kingdoms Tactics.",
        "wiki": ["Lingxi Games logo"],
        "url": "https://www.lingxigames.com/",
        "domain": "lingxigames.com",
    },
]

cs = json.loads(CS_PATH.read_text(encoding="utf-8"))
by_id = {x["Id"]: x for x in cs}
for item in NEW_4:
    rec = {k: v for k, v in item.items() if k not in ("wiki", "url", "domain")}
    if rec["Id"] in by_id:
        by_id[rec["Id"]].update(rec)
    else:
        cs.append(rec)
        by_id[rec["Id"]] = rec
CS_PATH.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Updated custom_sponsors.json: total custom={len(cs)}")


def grab_site(url: str, out_png: Path) -> str | None:
    try:
        dom = subprocess.check_output(
            [EDGE, "--headless=new", "--disable-gpu", "--dump-dom", url],
            stderr=subprocess.DEVNULL,
            timeout=16,
        ).decode("utf-8", errors="ignore")
    except Exception:
        return None
    chunk = dom[:50000]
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


sheet = Image.new("RGB", (4 * 200, 220), (20, 26, 40))
draw = ImageDraw.Draw(sheet)
for i, item in enumerate(NEW_4):
    out_p = OUT_DIR / f"{item['Id']}.png"
    res = None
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
    print(f"  {item['Name']:8s} ({item['Tier']}) => {res or 'FAILED'}")
    x0 = i * 200
    draw.rectangle([x0 + 4, 4, x0 + 196, 216], outline=(55, 68, 92), width=1)
    if out_p.exists():
        im = Image.open(out_p).convert("RGBA").resize((140, 140), Image.Resampling.LANCZOS)
        sheet.paste(im, (x0 + 30, 18), im)
    draw.text((x0 + 14, 186), f"{item['Nick']} [{item['Tier']}]", fill=(230, 238, 250))

prev = ROOT / "assets" / "batch7_cn_games_preview.png"
sheet.save(prev, "PNG")
print("Saved preview:", prev)
