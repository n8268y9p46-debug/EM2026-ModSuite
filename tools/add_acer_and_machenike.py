import io, json, os, re, subprocess, urllib.parse, sys
from pathlib import Path
from PIL import Image, ImageDraw
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite

ROOT = Path(r".")
CS_PATH = ROOT / "config" / "custom_sponsors.json"
OUT = ROOT / "assets" / "sponsors_png"
URLS_EXTRA = ROOT / "tools" / "extra_urls_batch9.json"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(EDGE):
    EDGE = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"

# 1. Acer main brand SVG (#83B81A)
acer_b, _ = fetch_polite("https://cdn.simpleicons.org/acer", timeout=10, retries=0)
acer_ok = acer_b and b"<svg" in acer_b and render_svg_resvg(acer_b.decode("utf-8", errors="ignore"), OUT / "custom_sponsor_acer.png", fill_hex="#83B81A")
print("Acer main logo:", acer_ok)

# 2. Upgrade vanilla 12.png (Acer Predator) to its own distinct Acer Predator logo!
pred_b, _ = fetch_polite("https://commons.wikimedia.org/wiki/Special:FilePath/Acer_Predator.png", timeout=12, retries=1)
pred_ok = False
if pred_b and len(pred_b) > 200:
    try:
        pred_ok = finalize_rgba(Image.open(io.BytesIO(pred_b)), OUT / "12.png")
    except Exception:
        pass
print("Acer Predator (12.png) upgraded:", pred_ok)

# 3. Fetch MACHENIKE (机械师) official logo from machenike.com
mach_ok = False
for site in ["https://global.machenike.com/", "https://www.machenike.com/"]:
    try:
        dom = subprocess.check_output([EDGE, "--headless=new", "--disable-gpu", "--dump-dom", site], stderr=subprocess.DEVNULL, timeout=16).decode("utf-8", errors="ignore")
    except Exception:
        dom = ""
    if not dom:
        continue
    for m in re.finditer(r'<img\b[^>]*>', dom[:70000], re.I):
        tag = m.group(0)
        if "logo" in tag.lower() or "machenike" in tag.lower():
            sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
            if sm and not sm.group(1).startswith("data:"):
                u = sm.group(1).strip()
                u = ("https:" + u) if u.startswith("//") else urllib.parse.urljoin(site, u)
                fb, ct = fetch_polite(u, timeout=10, retries=0)
                if not fb or len(fb) < 200:
                    continue
                if fb.lstrip().startswith(b"<svg") or u.lower().split("?")[0].endswith(".svg"):
                    if render_svg_resvg(fb.decode("utf-8", errors="ignore"), OUT / "custom_sponsor_machenike.png"):
                        print("MACHENIKE =>", u)
                        mach_ok = True
                        break
                else:
                    try:
                        im = Image.open(io.BytesIO(fb))
                        if im.size[0] >= 64 and finalize_rgba(im, OUT / "custom_sponsor_machenike.png"):
                            print("MACHENIKE img =>", u)
                            mach_ok = True
                            break
                    except Exception:
                        pass
    if mach_ok:
        break
print("MACHENIKE final:", mach_ok)

# 4. Update custom_sponsors.json + extra_urls_batch9.json (keeping all existing B-tier hardware!)
NEW_2 = [
    {
        "Id": "custom_sponsor_acer",
        "Name": "Acer",
        "Nick": "宏碁",
        "Country": "Taiwan",
        "Tier": "B",
        "Type": "Hardware",
        "DescriptionZh": "创立于 1976 年的中国台湾老牌全球 PC 与显示器制造商，产品线横跨轻薄本、暗影骑士游戏本、台式机与商用显示设备。",
        "DescriptionEn": "Global Taiwanese PC and display manufacturer founded in 1976, spanning laptops, desktops, and monitors.",
    },
    {
        "Id": "custom_sponsor_machenike",
        "Name": "机械师",
        "Nick": "MACHENIKE",
        "Country": "China",
        "Tier": "C",
        "Type": "Hardware",
        "DescriptionZh": "海尔孵化的中国本土高性能电竞硬件品牌，以游戏本、笔记本内存/存储配件以及电竞键鼠外设切入年轻玩家市场。",
        "DescriptionEn": "Chinese gaming hardware brand incubated by Haier, specializing in gaming laptops, laptop memory/accessories, and esports peripherals.",
    },
]

cs = json.loads(CS_PATH.read_text(encoding="utf-8"))
by_id = {x["Id"]: x for x in cs}
for rec in NEW_2:
    if rec["Id"] in by_id:
        by_id[rec["Id"]].update(rec)
    else:
        cs.append(rec)
        by_id[rec["Id"]] = rec
CS_PATH.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")

eu = json.loads(URLS_EXTRA.read_text(encoding="utf-8")) if URLS_EXTRA.exists() else {}
eu["acer"] = "https://www.acer.com/"
eu["机械师"] = "https://www.machenike.com/"
URLS_EXTRA.write_text(json.dumps(eu, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Total custom={len(cs)} (with 400 vanilla = {len(cs)+400})")
