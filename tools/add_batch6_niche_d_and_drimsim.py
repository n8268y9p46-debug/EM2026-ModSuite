import io
import json
import os
import re
import subprocess
import urllib.parse
from pathlib import Path
from PIL import Image, ImageDraw
import sys

sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite

ROOT = Path(r".")
CUSTOM_JSON = ROOT / "config" / "custom_sponsors.json"
OUT_DIR = ROOT / "assets" / "sponsors_png"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(EDGE):
    EDGE = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"

NEW_5 = [
    {
        "Id": "custom_sponsor_supay",
        "Name": "Supay",
        "Nick": "Supay",
        "Country": "Hong Kong",
        "Tier": "D",
        "Type": "Finance",
        "DescriptionZh": "主打“免 KYC”噱头的超小众跨境虚拟卡平台，合规透明度极低，常活跃于灰产与极小众跨境支付圈层。",
        "DescriptionEn": "Ultra-niche virtual card platform marketing no-KYC onboarding with highly questionable compliance.",
        "urls": ["https://www.supaycard.com/landingView", "https://www.supaycard.com/"],
        "domain": "supaycard.com",
    },
    {
        "Id": "custom_sponsor_huitongcard",
        "Name": "HuitongCard",
        "Nick": "汇通卡",
        "Country": "Hong Kong",
        "Tier": "D",
        "Type": "Finance",
        "DescriptionZh": "频繁在 YouTube 等海外信息流投放广告的免 KYC 虚拟卡服务商，体量极小、合规性存疑。",
        "DescriptionEn": "Niche no-KYC virtual card service frequently advertised on YouTube with minimal regulatory transparency.",
        "urls": ["https://www.huitongcard.com/login", "https://www.huitongcard.com/"],
        "domain": "huitongcard.com",
    },
    {
        "Id": "custom_sponsor_wovia",
        "Name": "Wovia",
        "Nick": "Wovia",
        "Country": "Singapore",
        "Tier": "D",
        "Type": "Finance",
        "DescriptionZh": "同样标榜免 KYC 的小众跨境虚拟卡与数字支付应用，主打极低门槛开卡与链上充值。",
        "DescriptionEn": "Niche cross-border virtual card and digital payment app advertising no-KYC card issuance.",
        "urls": ["https://app.wovia.global/", "https://wovia.global/"],
        "domain": "wovia.global",
    },
    {
        "Id": "custom_sponsor_merlin_ai",
        "Name": "Merlin AI",
        "Nick": "Merlin",
        "Country": "United States",
        "Tier": "D",
        "Type": "Infrastructure",
        "DescriptionZh": "主打浏览器侧边栏插件的第三方 AI 聚合助手应用，集成多家大模型提供网页总结与写作辅助。",
        "DescriptionEn": "Browser-extension AI assistant aggregating multiple LLMs for web summarization and writing.",
        "urls": ["https://www.getmerlin.in/"],
        "domain": "getmerlin.in",
    },
    {
        "Id": "custom_sponsor_drimsim",
        "Name": "Drimsim",
        "Nick": "Drimsim",
        "Country": "Spain",
        "Tier": "C",
        "Type": "Travel",
        "DescriptionZh": "主打全球按量计费（Pay-as-you-go）的国际漫游实体 SIM 与 eSIM 通信服务商，覆盖近 200 个国家与地区。",
        "DescriptionEn": "Pay-as-you-go international roaming SIM and eSIM provider covering nearly 200 countries worldwide.",
        "urls": ["https://drimsim.com/"],
        "domain": "drimsim.com",
    },
    {
        "Id": "custom_sponsor_huanyin",
        "Name": "幻隐",
        "Nick": "HUADISK",
        "Country": "China",
        "Tier": "C",
        "Type": "Hardware",
        "DescriptionZh": "深圳市幻隐科技（HUADISK）旗下国产存储硬件品牌，以高性价比固态硬盘与 DDR 内存起家，在 DIY 装机圈颇具人气。",
        "DescriptionEn": "Chinese storage hardware brand (HUADISK) that started with high-value SSDs and DDR memory for DIY PC builders.",
        "urls": ["https://www.huadisk.com.cn/"],
        "domain": "huadisk.com.cn",
    },
]


def grab_logo(item: dict, out_png: Path) -> str:
    for url in item["urls"]:
        try:
            dom = subprocess.check_output(
                [EDGE, "--headless=new", "--disable-gpu", "--dump-dom", url],
                stderr=subprocess.DEVNULL,
                timeout=18,
            ).decode("utf-8", errors="ignore")
        except Exception:
            dom = ""
        if dom:
            # Check title for HuitongCard brand name hint
            tm = re.search(r"<title[^>]*>(.*?)</title>", dom, re.I | re.S)
            if tm:
                print(f"  [{item['Name']}] title={tm.group(1).strip()[:60]}")
            chunk = dom[:60000]
            # 1. Try <img> with logo or brand or first header img
            imgs = []
            for m in re.finditer(r'<img\b[^>]*>', chunk, re.I):
                tag = m.group(0)
                sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
                if not sm:
                    continue
                u = sm.group(1).strip()
                if u.startswith("data:image/svg+xml"):
                    continue
                if u.startswith("data:image/"):
                    imgs.append(u)
                    continue
                full = urllib.parse.urljoin(url, u)
                if "logo" in (tag + full).lower() or item["Name"].lower().split()[0] in full.lower():
                    imgs.insert(0, full)
                else:
                    imgs.append(full)
            for c in list(dict.fromkeys(imgs))[:6]:
                if c.startswith("data:image/"):
                    import base64
                    try:
                        raw = base64.b64decode(c.split(",", 1)[1])
                        im = Image.open(io.BytesIO(raw))
                        if im.size[0] >= 48 and finalize_rgba(im, out_png):
                            return "dom-data-img"
                    except Exception:
                        pass
                    continue
                fb, ct = fetch_polite(c, timeout=10, retries=0)
                if not fb or len(fb) < 200:
                    continue
                if fb.lstrip().startswith(b"<svg") or "svg" in ct.lower() or c.lower().split("?")[0].endswith(".svg"):
                    if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_png):
                        return f"dom-svg-url:{c[:60]}"
                else:
                    try:
                        im = Image.open(io.BytesIO(fb))
                        if im.size[0] >= 48 and im.size[1] >= 24 and finalize_rgba(im, out_png):
                            return f"dom-img:{c[:60]}"
                    except Exception:
                        pass

            # 2. Try inline SVG in header/nav or top of page
            for m in re.finditer(r"<svg\b[^>]*>.*?</svg>", chunk, re.I | re.S):
                s = m.group(0)
                if 200 < len(s) < 60000:
                    if render_svg_resvg(s, out_png):
                        return "dom-inline-svg"

            # 3. Try <link rel="icon" ...>
            for m in re.finditer(r'<link\b[^>]*rel=["\'][^"\']*icon[^"\']*["\'][^>]*>', dom[:20000], re.I):
                hm = re.search(r'href=["\']([^"\']+)["\']', m.group(0), re.I)
                if hm:
                    fu = urllib.parse.urljoin(url, hm.group(1))
                    fb, ct = fetch_polite(fu, timeout=10, retries=0)
                    if fb and len(fb) > 200:
                        if fb.lstrip().startswith(b"<svg") or fu.lower().endswith(".svg"):
                            if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_png):
                                return f"link-svg:{fu[:60]}"
                        else:
                            try:
                                im = Image.open(io.BytesIO(fb))
                                if im.size[0] >= 48 and finalize_rgba(im, out_png):
                                    return f"link-icon:{fu[:60]}"
                            except Exception:
                                pass

    # Fallback: Google high-res favicon 256px
    fb, _ = fetch_polite(f"https://www.google.com/s2/favicons?domain={item['domain']}&sz=256", timeout=10, retries=0)
    if fb:
        try:
            im = Image.open(io.BytesIO(fb))
            if finalize_rgba(im, out_png):
                return f"gfavicon:{item['domain']}"
        except Exception:
            pass
    return "FAILED"


def main():
    cs = json.loads(CUSTOM_JSON.read_text(encoding="utf-8"))

    # 1. Remove overqualified D-tier Starling Bank (replaced by Supay / HuitongCard / Wovia!)
    cs = [x for x in cs if x.get("Id") != "custom_sponsor_starling"]
    starling_png = OUT_DIR / "custom_sponsor_starling.png"
    if starling_png.exists():
        starling_png.unlink()

    # 2. Upgrade Proton C -> B and Colorful C -> B
    for x in cs:
        if x.get("Id") == "custom_sponsor_proton" or x.get("Name") == "Proton":
            x["Tier"] = "B"
            print("Upgraded Proton: C -> B")
        if x.get("Id") == "custom_sponsor_colorful" or x.get("Name") == "Colorful":
            x["Tier"] = "B"
            print("Upgraded Colorful: C -> B")

    # 3. Add/update NEW_5
    by_id = {x["Id"]: x for x in cs}
    for item in NEW_5:
        rec = {k: v for k, v in item.items() if k not in ("urls", "domain")}
        if rec["Id"] in by_id:
            by_id[rec["Id"]].update(rec)
        else:
            cs.append(rec)
            by_id[rec["Id"]] = rec

    CUSTOM_JSON.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Updated custom_sponsors.json: total custom={len(cs)}")

    # 4. Fetch logos + build preview strip
    sheet = Image.new("RGB", (len(NEW_5) * 200, 220), (20, 26, 40))
    draw = ImageDraw.Draw(sheet)
    for i, item in enumerate(NEW_5):
        out_png = OUT_DIR / f"{item['Id']}.png"
        res = grab_logo(item, out_png)
        print(f"  {item['Name']:14s} ({item['Tier']}) => {res}")
        x0 = i * 200
        draw.rectangle([x0 + 4, 4, x0 + 196, 216], outline=(55, 68, 92), width=1)
        if out_png.exists():
            im = Image.open(out_png).convert("RGBA").resize((140, 140), Image.Resampling.LANCZOS)
            sheet.paste(im, (x0 + 30, 18), im)
        draw.text((x0 + 14, 186), f"{item['Name']} [{item['Tier']}]", fill=(230, 238, 250))

    prev = ROOT / "assets" / "batch6_niche_preview.png"
    sheet.save(prev, "PNG")
    print(f"Saved preview: {prev}")


if __name__ == "__main__":
    main()
