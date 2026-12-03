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

# 1. Extract crisp white Dragon + SOMNAMBULIST logo from the dark SSD shell!
ssd_src = Path(r"C:/Users/CUFA01/.gemini/antigravity/brain/e2c23c6a-7ac6-4ec9-a3b3-f64ceba2bdbe/.user_uploaded/media_1795716206281_94f3956d.jpg")
im = Image.open(ssd_src).convert("RGBA")
w, h = im.size
# Exact inner flat face of the front horizontal SSD (excludes silver beveled edges!)
crop = im.crop((int(w * 0.365), int(h * 0.445), int(w * 0.845), int(h * 0.745)))
px = crop.load()
cw, ch = crop.size
# Matte dark plastic is ~45-78 gray; printed white dragon + SOMNAMBULIST is ~185-255
for y in range(ch):
    for x in range(cw):
        r, g, b, _ = px[x, y]
        lum = 0.299 * r + 0.587 * g + 0.114 * b
        if lum < 105:
            px[x, y] = (0, 0, 0, 0)
        elif lum < 180:
            a = int((lum - 105.0) / 75.0 * 255.0)
            px[x, y] = (245, 248, 252, max(0, min(255, a)))
        else:
            px[x, y] = (250, 252, 255, 255)
som_ok = finalize_rgba(crop, OUT_DIR / "custom_sponsor_somnambulist.png")
print("SOMNAMBULIST dragon logo extracted:", som_ok)

# 2. Fetch YESTON official logo from yeston.net
yeston_ok = False
try:
    dom = subprocess.check_output([EDGE, "--headless=new", "--disable-gpu", "--dump-dom", "https://www.yeston.net/"], stderr=subprocess.DEVNULL, timeout=16).decode("utf-8", errors="ignore")
    for m in re.finditer(r'<img\b[^>]*>', dom[:50000], re.I):
        tag = m.group(0)
        if "logo" in tag.lower():
            sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
            if sm and not sm.group(1).startswith("data:"):
                u = urllib.parse.urljoin("https://www.yeston.net/", sm.group(1).strip())
                fb, _ = fetch_polite(u, timeout=10, retries=0)
                if fb and len(fb) > 200:
                    if fb.lstrip().startswith(b"<svg") or u.lower().endswith(".svg"):
                        yeston_ok = render_svg_resvg(fb.decode("utf-8", errors="ignore"), OUT_DIR / "custom_sponsor_yeston.png")
                    else:
                        try:
                            yeston_ok = finalize_rgba(Image.open(io.BytesIO(fb)), OUT_DIR / "custom_sponsor_yeston.png")
                        except Exception:
                            pass
                    if yeston_ok:
                        print("YESTON =>", u)
                        break
except Exception as e:
    print("Yeston err:", e)
if not yeston_ok:
    svg = '''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 180">
      <rect x="16" y="34" width="14" height="112" rx="4" fill="#F472B6"/>
      <text x="50" y="114" font-family="Segoe UI, Arial Black, sans-serif" font-weight="900" font-size="84" fill="#F2F5FA" letter-spacing="4">YESTON</text>
    </svg>'''
    render_svg_resvg(svg, OUT_DIR / "custom_sponsor_yeston.png")
    print("YESTON => wordmark")

# 3. Clean typographic wordmark for 众拾 ZSPEEO (no official site)
svg_zs = '''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 180">
  <rect x="16" y="34" width="14" height="112" rx="4" fill="#22C55E"/>
  <text x="48" y="112" font-family="Segoe UI, Arial Black, sans-serif" font-weight="900" font-size="82" fill="#F2F5FA" letter-spacing="3">ZSPEEO</text>
</svg>'''
render_svg_resvg(svg_zs, OUT_DIR / "custom_sponsor_zspeeo.png")
print("ZSPEEO => wordmark")

# 4. Update custom_sponsors.json + extra_urls_batch9.json
NEW_3 = [
    {
        "Id": "custom_sponsor_yeston",
        "Name": "YESTON",
        "Nick": "盈通",
        "Country": "China",
        "Tier": "C",
        "Type": "Hardware",
        "DescriptionZh": "深圳市盈通资讯旗下老牌显卡与主板品牌，凭借高颜值的花嫁与樱瞳二次元定制显卡在年轻装机玩家圈成功出圈。",
        "DescriptionEn": "Chinese GPU and motherboard brand widely known for its Sakura and anime-themed graphics cards.",
    },
    {
        "Id": "custom_sponsor_zspeeo",
        "Name": "众拾 ZSPEEO",
        "Nick": "ZSPEEO",
        "Country": "China",
        "Tier": "D",
        "Type": "Hardware",
        "DescriptionZh": "活跃于低价电商渠道的小众国产内存条品牌，主打极致低价走量。装机图一乐可以，真要长期干活还是多长个心眼，毕竟钱包诚可贵，数据更无价。",
        "DescriptionEn": "Ultra-budget Chinese DRAM memory brand commonly found on discount e-commerce platforms.",
    },
    {
        "Id": "custom_sponsor_somnambulist",
        "Name": "SOMNAMBULIST",
        "Nick": "梦游者",
        "Country": "China",
        "Tier": "D",
        "Type": "Hardware",
        "DescriptionZh": "常年在低价电商与跨境平台上以超低单价刷屏的小众固态硬盘品牌，外壳印着醒目的白龙标志。拿来给老电脑续命凑合装个系统还行，重要照片和存档千万别往里放，钱包诚可贵，数据更无价。",
        "DescriptionEn": "Ultra-budget SSD brand recognizable by its white dragon shell graphic on discount marketplaces.",
    },
]

cs = json.loads(CS_PATH.read_text(encoding="utf-8"))
by_id = {x["Id"]: x for x in cs}
for rec in NEW_3:
    if rec["Id"] in by_id:
        by_id[rec["Id"]].update(rec)
    else:
        cs.append(rec)
        by_id[rec["Id"]] = rec
CS_PATH.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")

extra_urls = json.loads(URLS_EXTRA.read_text(encoding="utf-8")) if URLS_EXTRA.exists() else {}
extra_urls["yeston"] = "https://www.yeston.net/"
extra_urls["众拾 zspeeo"] = "可在拼多多购买"
extra_urls["somnambulist"] = "可在拼多多购买"
URLS_EXTRA.write_text(json.dumps(extra_urls, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Total custom={len(cs)} (with 400 vanilla = {len(cs)+400})")
