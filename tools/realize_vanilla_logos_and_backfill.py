import concurrent.futures
import io
import json
import os
import re
import urllib.parse
import urllib.request
from collections import deque
from pathlib import Path
from PIL import Image
import resvg_py

ROOT = Path(r".")
CUSTOM_JSON = ROOT / "config" / "custom_sponsors.json"
OUT_DIR = ROOT / "assets" / "sponsors_png"
OUT_DIR.mkdir(parents=True, exist_ok=True)
ATLAS_DATA = ROOT / "tools" / "atlas_data.json"

HEADERS = {
    "User-Agent": "EM2026ModSuite/1.0 (https://github.com/em2026; contact@local)",
    "Accept": "*/*",
}

# 18 exact 1-to-1 C/D backfill sponsors matching every category we upgraded out of C and D
BACKFILL_18 = [
    # 6 D-tier backfills
    {"Id": "custom_sponsor_starling", "Name": "Starling Bank", "Nick": "Starling", "Country": "United Kingdom", "Tier": "D", "Type": "Finance",
     "DescriptionZh": "英国本土新兴数字银行，以移动优先的个人与中小企业账户服务在英国市场广受好评。",
     "DescriptionEn": "UK digital challenger bank known for mobile-first personal and small business banking."},
    {"Id": "custom_sponsor_tangem", "Name": "Tangem", "Nick": "Tangem", "Country": "Switzerland", "Tier": "D", "Type": "Finance",
     "DescriptionZh": "瑞士卡片式 NFC 加密货币硬件冷钱包品牌，以无助记词便捷安全体验受到加密用户关注。",
     "DescriptionEn": "Swiss NFC card-style hardware crypto wallet brand offering seedless cold storage."},
    {"Id": "custom_sponsor_andaseat", "Name": "AndaSeat", "Nick": "AndaSeat", "Country": "China", "Tier": "D", "Type": "Lifestyle",
     "DescriptionZh": "专注人体工学电竞椅的国际外设家居品牌，长期赞助多支欧洲与亚洲电竞战队。",
     "DescriptionEn": "Ergonomic gaming chair manufacturer partnering with esports teams across Europe and Asia."},
    {"Id": "custom_sponsor_ktc", "Name": "KTC", "Nick": "KTC", "Country": "China", "Tier": "D", "Type": "Peripherals",
     "DescriptionZh": "康冠科技旗下高性价比电竞显示器品牌，以高刷新率 MiniLED 与 Fast IPS 电竞屏闻名。",
     "DescriptionEn": "High-value gaming monitor brand known for high-refresh Fast IPS and MiniLED esports displays."},
    {"Id": "custom_sponsor_flyio", "Name": "Fly.io", "Nick": "Fly.io", "Country": "United States", "Tier": "D", "Type": "Infrastructure",
     "DescriptionZh": "面向开发者的全球边缘应用部署与微虚拟机托管平台，适合低延迟联机服务部署。",
     "DescriptionEn": "Developer-focused global edge application hosting platform running microVMs close to users."},
    {"Id": "custom_sponsor_render", "Name": "Render", "Nick": "Render", "Country": "United States", "Tier": "D", "Type": "Infrastructure",
     "DescriptionZh": "现代化开发者云应用托管平台，以极简自动化部署体验成为中小型科技团队的热门选择。",
     "DescriptionEn": "Modern cloud platform for developers offering automated web service and database hosting."},
    # 12 C-tier backfills
    {"Id": "custom_sponsor_colorful", "Name": "Colorful", "Nick": "七彩虹", "Country": "China", "Tier": "C", "Type": "Hardware",
     "DescriptionZh": "中国知名显卡、主板与 iGame 系列电竞硬件制造商，在国内 DIY 装机与电竞圈拥有深厚基础。",
     "DescriptionEn": "Major Chinese graphics card and motherboard maker behind the iGame esports hardware lineup."},
    {"Id": "custom_sponsor_sapphire", "Name": "Sapphire", "Nick": "蓝宝石", "Country": "Hong Kong", "Tier": "C", "Type": "Hardware",
     "DescriptionZh": "全球领先的 AMD 显卡核心合作伙伴，以超白金系列显卡与稳定散热设计闻名硬件玩家圈。",
     "DescriptionEn": "Leading global AMD graphics card partner renowned for its NITRO+ and PULSE GPU series."},
    {"Id": "custom_sponsor_teamgroup", "Name": "TeamGroup", "Nick": "十铨科技", "Country": "Taiwan", "Tier": "C", "Type": "Hardware",
     "DescriptionZh": "中国台湾知名内存与固态硬盘厂商，旗下 T-FORCE 电竞存储系列广受装机与超频玩家喜爱。",
     "DescriptionEn": "Taiwanese memory and SSD manufacturer best known for its T-FORCE gaming memory lineup."},
    {"Id": "custom_sponsor_coreweave", "Name": "CoreWeave", "Nick": "CoreWeave", "Country": "United States", "Tier": "C", "Type": "Infrastructure",
     "DescriptionZh": "专注大规模 GPU 算力集群的美国新兴专用云基础设施服务商。",
     "DescriptionEn": "Specialized US GPU cloud infrastructure provider built for high-performance compute workloads."},
    {"Id": "custom_sponsor_emsisoft", "Name": "Emsisoft", "Nick": "Emsisoft", "Country": "New Zealand", "Tier": "C", "Type": "Security",
     "DescriptionZh": "起源于奥地利、总部位于新西兰的反恶意软件与勒索软件防护安全厂商，以轻量高检出著称。",
     "DescriptionEn": "Independent anti-malware and ransomware protection vendor known for lightweight, high-accuracy defense."},
    {"Id": "custom_sponsor_vipre", "Name": "VIPRE", "Nick": "VIPRE", "Country": "United States", "Tier": "C", "Type": "Security",
     "DescriptionZh": "美国老牌消费者及企业级终端安全、邮件防护与反病毒软件品牌。",
     "DescriptionEn": "Established US endpoint security, email protection, and antivirus software brand."},
    {"Id": "custom_sponsor_mollie", "Name": "Mollie", "Nick": "Mollie", "Country": "Netherlands", "Tier": "C", "Type": "Finance",
     "DescriptionZh": "荷兰领先的欧洲线上支付服务商，为超过二十万家欧洲电商与数字平台提供收单与结算。",
     "DescriptionEn": "Leading Dutch European payment service provider powering checkout for 200,000+ businesses."},
    {"Id": "custom_sponsor_bitstamp", "Name": "Bitstamp", "Nick": "Bitstamp", "Country": "Luxembourg", "Tier": "C", "Type": "Finance",
     "DescriptionZh": "创立于 2011 年的欧洲最老牌合规加密货币交易所之一，以稳健风控与机构合规闻名。",
     "DescriptionEn": "One of the world's longest-running regulated European cryptocurrency exchanges, founded in 2011."},
    {"Id": "custom_sponsor_bingx", "Name": "BingX", "Nick": "BingX", "Country": "Singapore", "Tier": "C", "Type": "Finance",
     "DescriptionZh": "新加坡全球化加密货币交易所与社交跟单平台，近年来积极赞助切尔西等顶级体育俱乐部。",
     "DescriptionEn": "Singapore-based global crypto exchange and copy-trading platform active in top-tier sports sponsorships."},
    {"Id": "custom_sponsor_seat", "Name": "SEAT", "Nick": "西雅特", "Country": "Spain", "Tier": "C", "Type": "Automotive",
     "DescriptionZh": "西班牙代表性汽车制造商，主打年轻运动化欧洲家用车与都市出行市场。",
     "DescriptionEn": "Iconic Spanish automaker focused on youthful, sporty European passenger cars and urban mobility."},
    {"Id": "custom_sponsor_gls", "Name": "GLS", "Nick": "GLS", "Country": "Netherlands", "Tier": "C", "Type": "Logistics",
     "DescriptionZh": "欧洲主流跨境包裹快递与物流网络（General Logistics Systems），覆盖 40 多个国家。",
     "DescriptionEn": "Major European cross-border parcel delivery and logistics network operating across 40+ countries."},
    {"Id": "custom_sponsor_drpepper", "Name": "Dr Pepper", "Nick": "Dr Pepper", "Country": "United States", "Tier": "C", "Type": "Consumables",
     "DescriptionZh": "美国经典碳酸软饮品牌，拥有独特的 23 种风味配方，长期活跃于北美体育与青年文化赞助。",
     "DescriptionEn": "Classic American carbonated soft drink brand with 23 signature flavors and strong sports sponsorship heritage."},
]

# Explicit SimpleIcons slug overrides for tricky brand names
SI_OVERRIDES = {
    "nvidia": "nvidia",
    "amd": "amd",
    "intel": "intel",
    "apple": "apple",
    "samsung": "samsung",
    "dell": "dell",
    "alienware": "alienware",
    "hp omen": "hp",
    "lenovo legion": "lenovo",
    "asus rog": "asus",
    "msi": "msi",
    "acer predator": "acer",
    "gigabyte": "gigabyte",
    "razer": "razer",
    "razer edge": "razer",
    "asrock": "asrock",
    "western digital": "westerndigital",
    "seagate": "seagate",
    "kingston": "kingstontechnology",
    "kingston fury": "kingstontechnology",
    "qualcomm": "qualcomm",
    "arm": "arm",
    "cooler master": "coolermaster",
    "nzxt": "nzxt",
    "logitech g": "logitechg",
    "steelseries": "steelseries",
    "corsair": "corsair",
    "benq": "benq",
    "elgato": "elgato",
    "roccat": "roccat",
    "sennheiser": "sennheiser",
    "jbl": "jbl",
    "microsoft": "microsoft",
    "amazon": "amazon",
    "google cloud": "googlecloud",
    "cisco": "cisco",
    "oracle": "oracle",
    "cloudflare": "cloudflare",
    "broadcom": "broadcom",
    "ibm": "ibm",
    "akamai": "akamai",
    "kaspersky": "kaspersky",
    "palo alto networks": "paloaltonetworks",
    "vmware": "vmware",
    "sap": "sap",
    "salesforce": "salesforce",
    "digitalocean": "digitalocean",
    "fastly": "fastly",
    "equinix": "equinixmetal",
    "mongodb": "mongodb",
    "datadog": "datadog",
    "snowflake": "snowflake",
    "splunk": "splunk",
    "fortinet": "fortinet",
    "juniper networks": "junipernetworks",
    "netapp": "netapp",
    "hashicorp": "hashicorp",
    "vercel": "vercel",
    "crowdstrike": "crowdstrike",
    "nike": "nike",
    "adidas": "adidas",
    "puma": "puma",
    "under armour": "underarmour",
    "new balance": "newbalance",
    "reebok": "reebok",
    "fila": "fila",
    "the north face": "thenorthface",
    "uniqlo": "uniqlo",
    "zara": "zara",
    "h&m": "handm",
    "coca-cola": "cocacola",
    "pepsico": "pepsi",
    "red bull": "redbull",
    "monster energy": "monster",
    "pringles": "pringles",
    "visa": "visa",
    "mastercard": "mastercard",
    "paypal": "paypal",
    "coinbase": "coinbase",
    "ledger": "ledger",
    "stripe": "stripe",
    "revolut": "revolut",
    "wise": "wise",
    "binance": "binance",
    "american express": "americanexpress",
    "klarna": "klarna",
    "cash app": "cashapp",
    "nubank": "nubank",
    "monzo": "monzo",
    "adyen": "adyen",
    "zelle": "zelle",
    "kraken": "kraken",
    "netflix": "netflix",
    "nintendo": "nintendo",
    "bandai namco": "bandainamco",
    "epic games": "epicgames",
    "roblox": "roblox",
    "riot games": "riotgames",
    "playstation": "playstation",
    "xbox": "xbox",
    "ea": "ea",
    "ubisoft": "ubisoft",
    "activision": "activision",
    "steam": "steam",
    "duolingo": "duolingo",
    "coursera": "coursera",
    "udemy": "udemy",
    "khan academy": "khanacademy",
    "codecademy": "codecademy",
    "pluralsight": "pluralsight",
    "datacamp": "datacamp",
    "linkedin": "linkedin",
    "notion": "notion",
    "miro": "miro",
    "trello": "trello",
    "slack": "slack",
    "discord": "discord",
    "discord nitro": "discord",
    "upwork": "upwork",
    "fiverr": "fiverr",
    "todoist": "todoist",
    "obsidian": "obsidian",
    "toyota": "toyota",
    "volkswagen": "volkswagen",
    "mercedes-benz": "mercedes",
    "bmw": "bmw",
    "tesla": "tesla",
    "honda": "honda",
    "hyundai": "hyundai",
    "ford": "ford",
    "audi": "audi",
    "porsche": "porsche",
    "nissan": "nissan",
    "volvo": "volvo",
    "kia": "kia",
    "chevrolet": "chevrolet",
    "peugeot": "peugeot",
    "ferrari": "ferrari",
    "lamborghini": "lamborghini",
    "bentley": "bentley",
    "renault": "renault",
    "fiat": "fiat",
    "škoda": "skoda",
    "seat": "seat",
    "ups": "ups",
    "fedex": "fedex",
    "dhl": "dhl",
    "maersk": "maersk",
    "uber": "uber",
    "doordash": "doordash",
    "deliveroo": "deliveroo",
    "glovo": "glovo",
    "wolt": "wolt",
    "youtube": "youtube",
    "meta": "meta",
    "twitch": "twitch",
    "sony interactive": "sony",
    "tencent": "tencentqq",
    "spotify": "spotify",
    "tiktok": "tiktok",
    "x": "x",
    "instagram": "instagram",
    "reddit": "reddit",
    "snapchat": "snapchat",
    "pinterest": "pinterest",
    "kick": "kick",
    "prime video": "primevideo",
    "crunchyroll": "crunchyroll",
    "bbc": "bbc",
    "bytedance": "bytedance",
    "emirates": "emirates",
    "qatar airways": "qatarairways",
    "lufthansa": "lufthansa",
    "delta air lines": "delta",
    "united airlines": "unitedairlines",
    "american airlines": "americanairlines",
    "turkish airlines": "turkishairlines",
    "ryanair": "ryanair",
    "wizz air": "wizzair",
    "booking.com": "bookingdotcom",
    "expedia": "expedia",
    "airbnb": "airbnb",
    "tripadvisor": "tripadvisor",
    "marriott": "marriott",
    "hilton": "hilton",
    "fly.io": "flydotio",
    "render": "render",
    "starling bank": "starlingbank",
    "bitstamp": "bitstamp",
    "mollie": "mollie",
    "coreweave": "coreweave",
    "garmin": "garmin",
    "fitbit": "fitbit",
    "sonos": "sonos",
    "casio": "casio",
    "anker": "anker",
    "philips hue": "philipshue",
    "ikea": "ikea",
    "lego": "lego",
    "sony": "sony",
    "canon": "canon",
    "nikon": "nikon",
    "gopro": "gopro",
    "dji": "dji",
    "bose": "bose",
    "yamaha": "yamaha",
    "panasonic": "panasonic",
    "lg": "lg",
    "philips": "philips",
    "bosch": "bosch",
    "siemens": "siemens",
    "hp": "hp",
    "xerox": "xerox",
    "byd": "byd",
    "lexus": "lexus",
    "jaguar": "jaguar",
    "jeep": "jeep",
    "mini": "mini",
    "subaru": "subaru",
    "mazda": "mazda",
    "suzuki": "suzuki",
    "opel": "opel",
    "citroën": "citroen",
    "alfa romeo": "alfaromeo",
    "maserati": "maserati",
    "bugatti": "bugatti",
    "mclaren": "mclaren",
    "rolls-royce": "rollsroyce",
    "aston martin": "astonmartin",
}


def fetch_bytes(url: str, timeout: int = 12):
    try:
        req = urllib.request.Request(url, headers=HEADERS)
        with urllib.request.urlopen(req, timeout=timeout) as r:
            return r.read(), r.headers.get("Content-Type", "")
    except Exception:
        return None, ""


def lift_hex_for_dark_bg(hex_str: str) -> str:
    h = hex_str.lstrip("#")
    if len(h) != 6:
        return "#E8EEF8"
    r, g, b = int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)
    lum = 0.299 * r + 0.587 * g + 0.114 * b
    if lum < 68:
        # Very dark brand color (like black Apple/Nike/Uber) -> crisp white on dark game UI
        mx, mn = max(r, g, b), min(r, g, b)
        if mx - mn < 30:
            return "#F0F4FA"
        # Dark saturated color (navy/maroon) -> brighten proportionally
        factor = 115.0 / max(lum, 18.0)
        r = min(255, int(r * factor))
        g = min(255, int(g * factor))
        b = min(255, int(b * factor))
        return f"#{r:02X}{g:02X}{b:02X}"
    return f"#{h.upper()}"


def finalize_rgba(img: Image.Image, out_png: Path) -> bool:
    img = img.convert("RGBA")
    w, h = img.size
    if w < 32 or h < 20:
        return False
    px = img.load()
    corners = [px[0, 0], px[w - 1, 0], px[0, h - 1], px[w - 1, h - 1]]
    if all(c[3] > 235 for c in corners):
        c0 = corners[0]
        if all(sum(abs(c[i] - c0[i]) for i in range(3)) < 45 for c in corners):
            visited = [[False] * w for _ in range(h)]
            q = deque()
            for x in range(w):
                q.append((x, 0))
                q.append((x, h - 1))
            for y in range(h):
                q.append((0, y))
                q.append((w - 1, y))
            bg = c0[:3]
            while q:
                x, y = q.popleft()
                if x < 0 or x >= w or y < 0 or y >= h or visited[y][x]:
                    continue
                visited[y][x] = True
                r, g, b, a = px[x, y]
                if abs(r - bg[0]) + abs(g - bg[1]) + abs(b - bg[2]) < 55:
                    px[x, y] = (r, g, b, 0)
                    q.append((x + 1, y)); q.append((x - 1, y))
                    q.append((x, y + 1)); q.append((x, y - 1))

    bbox = img.getbbox()
    if not bbox:
        return False
    cropped = img.crop(bbox)
    cw, ch = cropped.size
    if cw < 16 or ch < 16:
        return False

    # Brighten near-black logos so they are visible on dark UI
    cpx = cropped.load()
    opaque, lum_sum = 0, 0.0
    for y in range(0, ch, max(1, ch // 64)):
        for x in range(0, cw, max(1, cw // 64)):
            r, g, b, a = cpx[x, y]
            if a > 80:
                opaque += 1
                lum_sum += 0.299 * r + 0.587 * g + 0.114 * b
    if opaque > 0 and (lum_sum / opaque) < 52:
        for y in range(ch):
            for x in range(cw):
                r, g, b, a = cpx[x, y]
                if a > 10:
                    mx, mn = max(r, g, b), min(r, g, b)
                    if mx < 95 and (mx - mn) < 35:
                        cpx[x, y] = (242, 245, 250, a)

    scale = min(430.0 / cw, 430.0 / ch)
    nw, nh = max(1, int(round(cw * scale))), max(1, int(round(ch * scale)))
    resized = cropped.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    canvas.paste(resized, ((512 - nw) // 2, (512 - nh) // 2), resized)
    canvas.save(out_png, "PNG")
    return True


def render_svg_resvg(svg_str: str, out_png: Path, fill_hex: str | None = None) -> bool:
    try:
        if fill_hex and 'fill="' not in svg_str[:300]:
            svg_str = svg_str.replace("<svg ", f'<svg fill="{fill_hex}" ', 1)
        png_bytes = resvg_py.svg_to_bytes(svg_string=svg_str, width=512)
        im = Image.open(io.BytesIO(png_bytes))
        return finalize_rgba(im, out_png)
    except Exception:
        return False


def main():
    # 1. Add 18 backfill sponsors into custom_sponsors.json
    cs = json.loads(CUSTOM_JSON.read_text(encoding="utf-8"))
    by_id = {x["Id"]: x for x in cs}
    added = 0
    for item in BACKFILL_18:
        if item["Id"] in by_id:
            by_id[item["Id"]].update(item)
        else:
            cs.append(item)
            by_id[item["Id"]] = item
            added += 1
    CUSTOM_JSON.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Backfill added: +{added} (total custom={len(cs)})")

    # 2. Download SimpleIcons metadata index (3,300+ official brands with hex!)
    si_index = {}  # norm_title -> (slug, hex)
    si_by_slug = {}  # slug -> hex
    b, _ = fetch_bytes("https://raw.githubusercontent.com/simple-icons/simple-icons/develop/data/simple-icons.json", timeout=15)
    if b:
        si_data = json.loads(b.decode("utf-8"))
        for entry in si_data:
            title = entry.get("title", "")
            hex_c = entry.get("hex", "FFFFFF")
            slug = entry.get("slug") or re.sub(r"[^a-z0-9]", "", title.lower().replace("+", "plus").replace(".", "dot").replace("&", "and"))
            si_index[title.lower()] = (slug, hex_c)
            si_index[re.sub(r"[^a-z0-9]", "", title.lower())] = (slug, hex_c)
            si_by_slug[slug] = hex_c
        print(f"Loaded SimpleIcons index: {len(si_by_slug)} brands")

    # 3. Build job list: 400 vanilla sponsors + 18 backfill sponsors
    rn_raw = json.loads((ROOT / "config" / "sponsors_realnames.json").read_text(encoding="utf-8"))
    realnames = {k.strip().lower(): v.strip() for k, v in rn_raw.items() if not k.startswith("_")}
    atlas = json.loads(ATLAS_DATA.read_text(encoding="utf-8"))
    jobs = []
    for v in atlas["vanilla"]:
        sid = str(v["id"])
        real_name = realnames.get(v["parodyName"].lower(), v["name"])
        jobs.append((sid, real_name, OUT_DIR / f"{sid}.png"))
    for b_item in BACKFILL_18:
        jobs.append((b_item["Id"], b_item["Name"], OUT_DIR / f"{b_item['Id']}.png"))

    print(f"Fetching real official logos for {len(jobs)} brands (400 vanilla + 18 backfill)...")

    def process_one(job):
        sid, name, out_png = job
        if out_png.exists() and out_png.stat().st_size > 1500:
            return sid, name, "cached"

        low = name.lower().strip()
        norm = re.sub(r"[^a-z0-9]", "", low)

        # Tier 1: SimpleIcons
        slug, hex_c = None, None
        if low in SI_OVERRIDES:
            slug = SI_OVERRIDES[low]
            hex_c = si_by_slug.get(slug, "FFFFFF")
        elif low in si_index:
            slug, hex_c = si_index[low]
        elif norm in si_index:
            slug, hex_c = si_index[norm]

        if slug:
            sb, _ = fetch_bytes(f"https://cdn.simpleicons.org/{slug}", timeout=10)
            if sb and b"<svg" in sb:
                fill = lift_hex_for_dark_bg(hex_c)
                if render_svg_resvg(sb.decode("utf-8", errors="ignore"), out_png, fill_hex=fill):
                    return sid, name, f"si:{slug}"

        # Tier 2: Wikimedia Commons search for official SVG/PNG logo
        q = urllib.parse.quote(f"{name} logo")
        wb, _ = fetch_bytes(f"https://commons.wikimedia.org/w/api.php?action=query&list=search&srsearch={q}&srnamespace=6&format=json&srlimit=5", timeout=10)
        if wb:
            try:
                j = json.loads(wb.decode("utf-8", errors="ignore"))
                titles = [it["title"] for it in j.get("query", {}).get("search", [])]
                # Prefer SVG first, then PNG
                titles.sort(key=lambda t: (0 if t.lower().endswith(".svg") else 1 if t.lower().endswith(".png") else 2))
                for t in titles[:4]:
                    if not t.lower().endswith((".svg", ".png")):
                        continue
                    # Basic relevance check: at least first word of brand appears in filename
                    first_tok = re.sub(r"[^a-z0-9]", "", low.split()[0])
                    if len(first_tok) >= 3 and first_tok not in re.sub(r"[^a-z0-9]", "", t.lower()):
                        continue
                    fn = t.replace("File:", "").replace(" ", "_")
                    fu = f"https://commons.wikimedia.org/wiki/Special:FilePath/{urllib.parse.quote(fn)}"
                    fb, ct = fetch_bytes(fu, timeout=12)
                    if not fb or len(fb) < 200:
                        continue
                    if t.lower().endswith(".svg") or fb.lstrip().startswith(b"<svg"):
                        if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_png):
                            return sid, name, f"wiki-svg:{fn[:30]}"
                    else:
                        try:
                            im = Image.open(io.BytesIO(fb))
                            if im.size[0] >= 80 and finalize_rgba(im, out_png):
                                return sid, name, f"wiki-png:{fn[:30]}"
                        except Exception:
                            pass
            except Exception:
                pass

        return sid, name, "MISS"

    stats = {"si": 0, "wiki": 0, "cached": 0, "miss": 0}
    misses = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=14) as ex:
        for sid, name, res in ex.map(process_one, jobs):
            if res.startswith("si:"):
                stats["si"] += 1
            elif res.startswith("wiki"):
                stats["wiki"] += 1
            elif res == "cached":
                stats["cached"] += 1
            else:
                stats["miss"] += 1
                misses.append((sid, name))

    print(f"DONE! stats={stats}")
    print(f"Misses ({len(misses)}):", misses[:40])
    (ROOT / "tools" / "vanilla_logo_misses.json").write_text(json.dumps(misses, ensure_ascii=False, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
